using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Notifications;
using MSMS.Api.Common.Rules;
using MSMS.Api.Common.Time;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;

namespace MSMS.Api.Modules.Grd.Services;

/// <summary>Một học sinh trong thông báo kết quả: tên (để phụ huynh biết con nào) và câu kết quả.</summary>
public sealed record PupilNews(int StudentId, string FullName, string Text);

/// <summary>Một lớp × môn có em phải kiểm tra lại, để báo giáo viên đã dạy môn đó.</summary>
public sealed record RetestNeed(int ClassId, string ClassName, int SubjectId, string SubjectName);

/// <summary>
/// Thông báo của luồng điểm (BR-26, BR-31, BR-33, BR-35). Ba loại gắn với bước duyệt của Hiệu trưởng (kết quả năm, cần nhập điểm kiểm tra lại,
/// kết quả xét hè) chỉ thêm vào context để lưu cùng transaction với bước duyệt. Hai loại theo lịch (sắp hết hạn nhập điểm, đã có kết quả học kỳ)
/// do <see cref="GradeNotificationJob"/> gọi <see cref="SweepAsync"/>; mỗi người chỉ nhận một lần cho mỗi học kỳ.
/// </summary>
public sealed class GradeNotifier(MsmsDbContext db, NotificationSender sender, IClock clock, GradeData data)
{
    /// <summary>Số ngày trước hạn nhập điểm thì nhắc giáo viên.</summary>
    public const int RemindDays = 3;
    /// <summary>Chỉ báo "đã có kết quả học kỳ" trong ngần này ngày sau hạn, để lần chạy đầu không báo lại các học kỳ cũ.</summary>
    public const int AnnounceWithinDays = 14;

    public static string OutcomeText(string? outcome, bool retest, bool summer, IReadOnlyCollection<string> retestSubjects, string? title)
    {
        var text = outcome switch
        {
            Grading.Promoted => "Lên lớp",
            Grading.Graduated => "Hoàn thành chương trình",
            Grading.Retained => "Ở lại lớp",
            _ => string.Join("; ", new[]
            {
                retest ? $"Phải kiểm tra lại {string.Join(", ", retestSubjects)}" : null,
                summer ? "Phải rèn luyện trong hè" : null,
            }.OfType<string>()),
        };
        return title switch
        {
            Grading.Outstanding => text + " · Học sinh Xuất sắc",
            Grading.Excellent => text + " · Học sinh Giỏi",
            _ => text,
        };
    }

    /// <summary>Hiệu trưởng duyệt kết quả năm học: báo từng học sinh và phụ huynh, báo giáo viên còn điểm kiểm tra lại phải nhập.</summary>
    public async Task YearApprovedAsync(AcademicYear year, IReadOnlyList<Semester> semesters, IReadOnlyList<PupilNews> pupils, IReadOnlyList<RetestNeed> retests)
    {
        await PupilsAsync(pupils, NotificationTypes.YearResultsReady, $"Đã có kết quả năm học {year.Name}", year.AcademicYearId);

        if (retests.Count == 0) return;
        var teachers = await GradeData.YearTeachersAsync(db, semesters, retests.Select(r => r.ClassId).Distinct().ToList());
        var byTeacher = retests
            .GroupBy(r => (r.ClassId, r.ClassName, r.SubjectId, r.SubjectName))
            .SelectMany(g => teachers.GetValueOrDefault((g.Key.ClassId, g.Key.SubjectId)) is { } ids
                ? ids.Select(t => (Teacher: t, Line: $"{g.Key.SubjectName} {g.Key.ClassName} ({g.Count()} em)"))
                : Enumerable.Empty<(int Teacher, string Line)>())
            .GroupBy(x => x.Teacher);
        foreach (var g in byTeacher)
            sender.Add([g.Key], NotificationTypes.RetestEntryNeeded, $"Cần nhập điểm kiểm tra lại năm học {year.Name}",
                string.Join(", ", g.Select(x => x.Line).Order()), "AcademicYear", year.AcademicYearId);
    }

    /// <summary>Hiệu trưởng duyệt sau hè: báo kết quả cuối cùng cho các em đã xét hè và phụ huynh.</summary>
    public Task SummerApprovedAsync(AcademicYear year, IReadOnlyList<PupilNews> pupils) =>
        PupilsAsync(pupils, NotificationTypes.SummerResultsReady, $"Đã có kết quả xét hè năm học {year.Name}", year.AcademicYearId);

    private async Task PupilsAsync(IReadOnlyList<PupilNews> pupils, string type, string title, int yearId)
    {
        if (pupils.Count == 0) return;
        var ids = pupils.Select(p => p.StudentId).ToList();
        var parents = await db.ParentStudentLink.AsNoTracking().Where(l => ids.Contains(l.StudentId))
            .Select(l => new { l.StudentId, l.ParentId }).ToListAsync();
        foreach (var p in pupils)
        {
            sender.Add([p.StudentId], type, title, $"Kết quả: {p.Text}.", "AcademicYear", yearId);
            var mine = parents.Where(x => x.StudentId == p.StudentId).Select(x => x.ParentId).ToList();
            if (mine.Count > 0) sender.Add(mine, type, title, $"{p.FullName}: {p.Text}.", "AcademicYear", yearId);
        }
    }

    /// <summary>
    /// Một lượt quét theo lịch: nhắc giáo viên khi còn tối đa <see cref="RemindDays"/> ngày tới hạn nhập điểm mà sổ còn thiếu, báo học sinh và
    /// phụ huynh khi học kỳ vừa hết hạn (mức học tập, rèn luyện hiện ra, BR-35). Gọi lại nhiều lần không gửi trùng. Trả số thông báo đã tạo.
    /// </summary>
    public async Task<int> SweepAsync()
    {
        var today = clock.Today;
        var semesters = await db.Semester.AsNoTracking().Include(s => s.AcademicYear).ToListAsync();
        foreach (var s in semesters)
        {
            var from = s.GradeEntryFrom ?? s.StartDate;
            var until = s.GradeEntryUntil ?? s.EndDate;
            if (s.AcademicYear.ResultsApprovedAt is null && today >= from && today <= until && until.DayNumber - today.DayNumber <= RemindDays)
                await RemindAsync(s, until);
            if (today > until && today.DayNumber - until.DayNumber <= AnnounceWithinDays)
                await AnnounceTermAsync(s);
        }
        var count = sender.PendingCount;
        if (count > 0) await db.SaveChangesAsync();
        return count;
    }

    /// <summary>Sổ (lớp × môn) còn em chưa có kết quả học kỳ thì nhắc giáo viên dạy sổ; lớp còn em chưa xếp rèn luyện thì nhắc chủ nhiệm.</summary>
    private async Task RemindAsync(Semester s, DateOnly until)
    {
        // Sĩ số tính tại hôm nay, kẹp trong học kỳ (hạn nhập có thể kéo sau ngày cuối học kỳ).
        var on = clock.Today < s.StartDate ? s.StartDate : clock.Today > s.EndDate ? s.EndDate : clock.Today;
        var entries = await PublishedTimetable.LatestEntries(db, s.SemesterId)
            .Select(e => new { e.ClassId, ClassName = e.Class.Name, e.SubjectId, e.TeacherId }).Distinct().ToListAsync();
        var books = new Dictionary<int, List<string>>();
        var conduct = new Dictionary<int, List<string>>();
        var terms = s.SemesterNo == 2 ? new byte[] { 2, Grading.YearTerm } : new[] { s.SemesterNo };

        foreach (var cls in entries.GroupBy(e => (e.ClassId, e.ClassName)))
        {
            var pupils = (await data.PupilsAsync(cls.Key.ClassId, on)).Select(p => p.StudentId).ToList();
            if (pupils.Count == 0) continue;
            var subjects = await data.SubjectsAsync(cls.Select(e => e.SubjectId));
            var scores = await data.ScoresAsync(pupils, [s.SemesterId]);
            foreach (var sub in subjects)
            {
                var complete = pupils.All(p =>
                {
                    var o = GradeData.SemesterOutcome(sub, scores.GetValueOrDefault((p, sub.SubjectId, s.SemesterId)));
                    return o.Average is not null || o.Passed is not null;
                });
                if (complete) continue;
                foreach (var t in cls.Where(e => e.SubjectId == sub.SubjectId).Select(e => e.TeacherId).Distinct())
                    (books.TryGetValue(t, out var l) ? l : books[t] = []).Add($"{sub.Name} {cls.Key.ClassName}");
            }

            var rated = await db.ConductResult.AsNoTracking()
                .Where(c => pupils.Contains(c.StudentId) && c.AcademicYearId == s.AcademicYearId && terms.Contains(c.Term) && c.Level != null)
                .Select(c => new { c.StudentId, c.Term }).ToListAsync();
            var missing = pupils.Count(p => terms.Any(t => !rated.Any(r => r.StudentId == p && r.Term == t)));
            if (missing == 0) continue;
            var homeroom = await db.HomeroomAssignment.AsNoTracking()
                .Where(h => h.ClassId == cls.Key.ClassId && h.StartDate <= on && (h.EndDate == null || h.EndDate >= on)).Select(h => h.StaffId).ToListAsync();
            foreach (var h in homeroom)
                (conduct.TryGetValue(h, out var l) ? l : conduct[h] = []).Add($"lớp {cls.Key.ClassName} còn {missing} em");
        }

        var deadline = $"{s.Name} ({until:dd/MM})";
        await SendOnceAsync(books.Keys, NotificationTypes.GradeDeadlineSoon, "Gradebook", s.SemesterId,
            t => ($"Sắp hết hạn nhập điểm {deadline}", $"Sổ còn thiếu điểm: {string.Join(", ", books[t].Order())}."));
        await SendOnceAsync(conduct.Keys, NotificationTypes.GradeDeadlineSoon, "Conduct", s.SemesterId,
            t => ($"Sắp hết hạn xếp rèn luyện {deadline}", $"Chưa xếp rèn luyện: {string.Join(", ", conduct[t])}."));
    }

    /// <summary>Học kỳ vừa hết hạn: báo học sinh học trong năm tới cuối học kỳ và phụ huynh của các em.</summary>
    private async Task AnnounceTermAsync(Semester s)
    {
        var pupils = await db.Enrollment.AsNoTracking()
            .Where(e => e.Class.AcademicYearId == s.AcademicYearId && e.StartDate <= s.EndDate && (e.EndDate == null || e.EndDate >= s.EndDate))
            .Select(e => e.StudentId).Distinct().ToListAsync();
        if (pupils.Count == 0) return;
        var parents = await db.ParentStudentLink.AsNoTracking().Where(l => pupils.Contains(l.StudentId)).Select(l => l.ParentId).Distinct().ToListAsync();
        var title = $"Đã có kết quả {s.Name} năm học {s.AcademicYear.Name}";
        await SendOnceAsync(pupils.Concat(parents), NotificationTypes.TermResultsReady, "Semester", s.SemesterId, _ => (title, null));
    }

    private async Task SendOnceAsync(IEnumerable<int> recipients, string type, string refType, int refId, Func<int, (string Title, string? Body)> text)
    {
        var list = recipients.Distinct().ToList();
        if (list.Count == 0) return;
        var sent = await db.Notification.AsNoTracking()
            .Where(n => n.NotificationType == type && n.RefEntityType == refType && n.RefEntityId == refId && list.Contains(n.RecipientPersonId))
            .Select(n => n.RecipientPersonId).ToListAsync();
        foreach (var id in list.Except(sent))
        {
            var (title, body) = text(id);
            sender.Add([id], type, title, body, refType, refId);
        }
    }
}
