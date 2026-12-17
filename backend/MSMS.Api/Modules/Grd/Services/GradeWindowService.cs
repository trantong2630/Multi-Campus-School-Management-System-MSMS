using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Audit;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Errors;
using MSMS.Api.Common.Rules;
using MSMS.Api.Common.Time;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Grd.Dtos;

namespace MSMS.Api.Modules.Grd.Services;

/// <summary>
/// Màn Thời hạn nhập điểm (BR-31): hạn nhập điểm của từng học kỳ và các sổ đang được mở lại riêng sau hạn.
/// Hiệu trưởng đổi hạn, mở lại sổ, đóng sổ sớm. Hiệu phó chỉ xem, thấy sổ của phân hiệu mình.
/// </summary>
public sealed class GradeWindowService(MsmsDbContext db, IClock clock, CurrentUser user, ScopeResolver scope, AuditWriter audit)
{
    public const int MaxUnlockDays = 30;

    private bool CanEdit => user.AccountType == AccountTypes.Principal;

    public async Task<GradeWindowBoardDto> BoardAsync(int yearId)
    {
        var year = await db.AcademicYear.AsNoTracking().Include(y => y.Semester).FirstOrDefaultAsync(y => y.AcademicYearId == yearId)
            ?? throw ApiException.NotFound("Không tìm thấy năm học.");
        var today = clock.Today;
        var approved = year.ResultsApprovedAt is not null;
        var semesters = year.Semester.OrderBy(s => s.SemesterNo).Select(s =>
        {
            var from = s.GradeEntryFrom ?? s.StartDate;
            var until = s.GradeEntryUntil ?? s.EndDate;
            var state = approved ? "Locked" : today < from ? "NotYet" : today > until ? "Expired" : "Open";
            return new GradeWindowSemesterDto(s.SemesterId, s.SemesterNo, s.Name, s.StartDate, s.EndDate, s.GradeEntryFrom, s.GradeEntryUntil, from, until, state);
        }).ToList();

        var semesterIds = semesters.Select(s => s.SemesterId).ToList();
        var query = db.GradeUnlock.AsNoTracking().Where(u => semesterIds.Contains(u.SemesterId) && u.Until >= today);
        if (user.AccountType == AccountTypes.VicePrincipal)
        {
            var campuses = await scope.LedCampusIdsAsync();
            query = query.Where(u => campuses.Contains(u.Class.CampusId));
        }
        var unlocks = approved ? [] : await query
            .OrderBy(u => u.Until).ThenBy(u => u.Class.Name).ThenBy(u => u.Subject.Name)
            .Select(u => new GradeUnlockDto(u.GradeUnlockId, u.ClassId, u.Class.Name, u.Class.Campus.Name, u.SubjectId, u.Subject.Name,
                u.SemesterId, u.Semester.Name, u.Until, u.Reason,
                db.Person.Where(p => p.PersonId == u.UnlockedByPersonId).Select(p => p.FullName).FirstOrDefault(), u.UnlockedAt))
            .ToListAsync();
        return new GradeWindowBoardDto(year.AcademicYearId, year.Name, approved, CanEdit && !approved, semesters, unlocks);
    }

    /// <summary>Lớp và môn của học kỳ theo thời khóa biểu đã phát hành, để chọn sổ cần mở lại.</summary>
    public async Task<List<GradeWindowClassDto>> GradebooksAsync(int semesterId)
    {
        var rows = await PublishedTimetable.LatestEntries(db, semesterId)
            .Select(e => new { e.ClassId, ClassName = e.Class.Name, CampusName = e.Class.Campus.Name, e.Class.GradeLevel, e.SubjectId, SubjectName = e.Subject.Name })
            .Distinct().ToListAsync();
        return rows.GroupBy(r => (r.ClassId, r.ClassName, r.CampusName, r.GradeLevel))
            .OrderBy(g => g.Key.GradeLevel).ThenBy(g => g.Key.ClassName, StringComparer.Ordinal)
            .Select(g => new GradeWindowClassDto(g.Key.ClassId, g.Key.ClassName, g.Key.CampusName, g.Key.GradeLevel,
                g.OrderBy(x => x.SubjectName, StringComparer.Ordinal).Select(x => new GradeWindowSubjectDto(x.SubjectId, x.SubjectName)).ToList()))
            .ToList();
    }

    /// <summary>Mở lại sổ của một (lớp, môn, học kỳ) tới hết một ngày, tối đa 30 ngày kể từ hôm nay. Sổ đã mở thì đổi ngày và lý do.</summary>
    public async Task<int> SaveUnlockAsync(UnlockGradebookRequest r)
    {
        EnsureCanEdit();
        var cls = await db.Class.AsNoTracking().FirstOrDefaultAsync(c => c.ClassId == r.ClassId) ?? throw ApiException.NotFound("Không tìm thấy lớp.");
        var semester = await db.Semester.AsNoTracking().Include(s => s.AcademicYear).FirstOrDefaultAsync(s => s.SemesterId == r.SemesterId)
            ?? throw ApiException.NotFound("Không tìm thấy học kỳ.");
        if (semester.AcademicYearId != cls.AcademicYearId) throw ApiException.BadRequest("Học kỳ không thuộc năm học của lớp.");
        if (!await db.Subject.AnyAsync(s => s.SubjectId == r.SubjectId)) throw ApiException.NotFound("Không tìm thấy môn.");
        if (semester.AcademicYear.ResultsApprovedAt is not null)
            throw ApiException.BadRequest($"Năm học {semester.AcademicYear.Name} đã duyệt kết quả nên sổ điểm đã khóa hẳn.");
        var today = clock.Today;
        if (r.Until < today) throw ApiException.BadRequest("Ngày hết hạn mở sổ phải từ hôm nay trở đi.");
        if (r.Until > today.AddDays(MaxUnlockDays)) throw ApiException.BadRequest($"Chỉ mở lại sổ tối đa {MaxUnlockDays} ngày.");
        var reason = Guard.Required(r.Reason, "Lý do mở lại sổ", 255);

        var row = await db.GradeUnlock.FirstOrDefaultAsync(u => u.ClassId == r.ClassId && u.SubjectId == r.SubjectId && u.SemesterId == r.SemesterId);
        if (row is null) db.GradeUnlock.Add(row = new GradeUnlock { ClassId = r.ClassId, SubjectId = r.SubjectId, SemesterId = r.SemesterId });
        row.Until = r.Until;
        row.Reason = reason;
        row.UnlockedByPersonId = user.PersonId;
        row.UnlockedAt = clock.Now;
        audit.Add(AuditCategories.Grades, AuditActions.UnlockGradebook, [r.ClassId],
            ("Lớp", r.ClassId), ("Môn", r.SubjectId), ("Học kỳ", r.SemesterId), ("Mở tới ngày", r.Until), ("Lý do", reason));
        await db.SaveChangesAsync();
        return semester.AcademicYearId;
    }

    public async Task<GradeWindowBoardDto> UnlockAsync(UnlockGradebookRequest r) => await BoardAsync(await SaveUnlockAsync(r));

    /// <summary>Đóng sớm một sổ đang mở lại: sổ quay về theo hạn chung của học kỳ.</summary>
    public async Task<GradeWindowBoardDto> CloseUnlockAsync(int unlockId)
    {
        EnsureCanEdit();
        var row = await db.GradeUnlock.Include(u => u.Semester).FirstOrDefaultAsync(u => u.GradeUnlockId == unlockId)
            ?? throw ApiException.NotFound("Sổ này không còn được mở lại. Tải lại trang.");
        var yearId = row.Semester.AcademicYearId;
        db.GradeUnlock.Remove(row);
        await db.SaveChangesAsync();
        return await BoardAsync(yearId);
    }

    private void EnsureCanEdit()
    {
        if (!CanEdit) throw ApiException.Forbidden("Chỉ Hiệu trưởng thay đổi thời hạn nhập điểm.");
    }
}
