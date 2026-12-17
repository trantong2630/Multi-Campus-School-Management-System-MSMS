using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Rules;
using MSMS.Api.Data.Entities;
using static MSMS.Api.Data.DemoSeedData;

namespace MSMS.Api.Data;

/// <summary>
/// Năm học hiện hành 2026-2027, đang giữa học kỳ I (mốc ngày tính theo hôm nay lúc chạy seeder):
/// thời khóa biểu học kỳ I đã phát hành cho 9 lớp; điểm danh mọi tiết từ đầu năm tới hôm qua; điểm thường xuyên và giữa kỳ của 7 lớp
/// (để trống <see cref="UngradedClasses"/> để demo nhập điểm); đơn nghỉ của học sinh (đã duyệt, đã từ chối, chờ duyệt) và của giáo viên
/// (đã có người dạy thay, tiết đang chờ tổ trưởng xử lý, đơn chờ Hiệu trưởng duyệt). Học kỳ II để trống cho demo import thời khóa biểu.
/// </summary>
public static partial class DemoSeeder
{
    /// <summary>Phân công năm hiện hành; chủ nhiệm lớp nào cũng dạy lớp đó.</summary>
    private static readonly ClassPlan[] CurrentPlans =
    [
        new("6A1", "KIENTD01", "HANHHB01", "HUYHA01", "KHOAMG01", "THANHLV01"),
        new("6A2", "PHUONGLM01", "PHUONGHT01", "TRANGPT01", "KHOAMG01", "THANHLV01"),
        new("7A1", "KIENTD01", "KHANHNA01", "HUYHA01", "DUYHV01", "THANHLV01"),
        new("8A1", "PHUONGLM01", "HANHHB01", "TUANNM01", "DUYHV01", "THANHLV01"),
        new("9A1", "DUNGPK01", "KHANHNA01", "TUANNM01", "LONGVQ01", "THANHLV01"),
        new("6A3", "KIENTD02", "BINHTC01", "DUYPG01", "TRANGDT01", "MENHT01"),
        new("7A2", "XUANHK01", "THUDT01", "LONGLM01", "TRANGDT01", "MENHT01"),
        new("8A2", "NGALK01", "ANHLM01", "DUYPG01", "HUNGDH01", "MENHT01"),
        new("9A2", "CHAUHM01", "BINHTC01", "NAMBH01", "HUNGDH01", "MENHT01"),
    ];

    /// <summary>Hai lớp (mỗi phân hiệu một lớp) chưa có điểm học kỳ I, để demo nhập điểm trên giao diện hoặc bằng file Excel.</summary>
    public static readonly string[] UngradedClasses = ["6A1", "6A3"];

    private static async Task SeedCurrentYearAsync(Ctx c)
    {
        var db = c.Db;
        var today = c.Today;
        var sem1 = c.Year.Semester.Single(s => s.SemesterNo == 1);
        var holidays = (await db.Holiday.Where(h => h.AcademicYearId == c.Year.AcademicYearId).Select(h => h.HolidayDate).ToListAsync()).ToHashSet();

        // ---- Thời khóa biểu học kỳ I: mỗi phân hiệu một phiên bản, phát hành trước ngày khai giảng ----
        var grid = BuildGrid(CurrentPlans);
        var publishedAt = sem1.StartDate.AddDays(-4).ToDateTime(new TimeOnly(9, 0));
        var sessions = new List<TeachingSession>();
        foreach (var campus in c.Campuses.Values)
            sessions.AddRange(Publish(c, campus, sem1, grid.Where(g => c.Classes[g.Class].CampusId == campus.CampusId), c.Classes, holidays,
                c.Vices[campus.Name], publishedAt, $"TKB_{campus.Code}_HK1_{c.Year.Name}.xlsx"));
        await db.SaveChangesAsync();

        var days = sessions.Select(s => s.SessionDate).Distinct().Order().ToList();
        var past = days.Where(d => d < today).ToList();
        var future = days.Where(d => d > today).ToList();

        TeacherLeaves(c, sessions, today);

        // ---- Đơn nghỉ của học sinh và điểm danh ----
        var roster = Pupils.GroupBy(p => p.Class).ToDictionary(g => g.Key, g => g.Select(p => c.Pupils[p.Name].PersonId).ToList());
        var absentDays = new Dictionary<(int StudentId, DateOnly Date), bool>();   // vắng cả ngày
        var lateOn = new HashSet<(int StudentId, DateOnly Date)>();
        var thang = c.Pupils["Trần Văn Thắng"];
        var dat = c.Pupils["Mai Xuân Đạt"];
        if (past.Count >= 22)
        {
            // Phụ huynh xin nghỉ ốm hai ngày, chủ nhiệm đã duyệt: hai ngày vắng có phép.
            var (from, to) = (past[^12], past[^11]);
            Leave(c, thang, "6A1", from, to, null, "Cháu bị sốt, gia đình xin cho cháu nghỉ để đi khám.", "Approved", from.AddDays(-1));
            absentDays[(thang.PersonId, from)] = absentDays[(thang.PersonId, to)] = true;

            // Đơn xin nghỉ việc riêng bị từ chối; em vẫn nghỉ nên là vắng không phép, thêm một ngày vắng không xin phép và vài lần đi muộn.
            Leave(c, dat, "8A1", past[^6], past[^6], null, "Gia đình có việc riêng.", "Rejected", past[^6].AddDays(-1),
                "Lý do chưa rõ, phụ huynh liên hệ trực tiếp giáo viên chủ nhiệm.");
            absentDays[(dat.PersonId, past[^6])] = absentDays[(dat.PersonId, past[^20])] = true;
            foreach (var i in new[] { 3, 9, 15 }) lateOn.Add((dat.PersonId, past[^i]));
        }
        if (future.Count >= 2)
        {
            Leave(c, c.Pupils["Đặng Khánh Quỳnh"], "6A1", future[0], future[0], null, "Cháu đi khám răng theo lịch hẹn của bệnh viện.", "Pending", today);
            Leave(c, c.Pupils["Hồ Kim Dung"], "8A1", future[1], future[1], LeaveScope.Join([c.Slots[1].PeriodSlotId, c.Slots[2].PeriodSlotId]),
                "Xin cho cháu nghỉ hai tiết đầu để làm thủ tục cấp căn cước.", "Pending", today);
        }

        var rng = new Random(20260905);
        foreach (var s in sessions.Where(s => s.SessionDate < today && s.Status == "Scheduled").OrderBy(s => s.SessionDate).ThenBy(s => s.PeriodSlot.PeriodNo))
            TakeAttendance(c, s, roster[s.Class.Name], id =>
            {
                if (absentDays.ContainsKey((id, s.SessionDate))) return AttendanceStatuses.Absent;
                if (lateOn.Contains((id, s.SessionDate)) && s.PeriodSlot.PeriodNo == 1) return AttendanceStatuses.Late;
                var r = rng.Next(1000);
                return r < 12 ? AttendanceStatuses.Late : r < 18 ? AttendanceStatuses.Absent : AttendanceStatuses.Present;
            });

        // ---- Điểm học kỳ I: đủ thường xuyên và giữa kỳ, chưa có cuối kỳ ----
        var marks = new Random(2026);
        var markedAt = today.AddDays(-5).ToDateTime(new TimeOnly(20, 0));
        foreach (var plan in CurrentPlans.Where(p => !UngradedClasses.Contains(p.Class)))
            foreach (var p in Pupils.Where(p => p.Class == plan.Class))
            {
                var id = c.Pupils[p.Name].PersonId;
                var ability = 5.5m + marks.Next(0, 35) / 10m;
                foreach (var (abbr, _) in WeeklyLessons)
                {
                    var target = Math.Clamp(ability + marks.Next(-8, 9) / 10m, 3.5m, 9.8m);
                    if (p.Name == "Mai Xuân Đạt" && abbr is "TOAN" or "KHTN") target = abbr == "TOAN" ? 4.0m : 4.6m;   // em học yếu để thấy cảnh báo
                    AddMarks(c, id, c.Subjects[abbr], sem1, target, midterm: true, final: false, c.Teachers[plan.TeacherOf(abbr)].PersonId, markedAt,
                        failRegular: p.Name == "Dương Quang Khoa" && abbr == "GDTC" ? 2 : null);
                }
            }
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Ba đơn nghỉ của giáo viên: một ngày đã qua đã có giáo viên cùng tổ dạy thay; một ngày sắp tới đã duyệt, các tiết đang Chờ xử lý để tổ trưởng
    /// sắp xếp; một ngày xa hơn còn chờ Hiệu trưởng duyệt.
    /// </summary>
    private static void TeacherLeaves(Ctx c, List<TeachingSession> sessions, DateOnly today)
    {
        DateOnly? DayOf(string teacher, Func<DateOnly, bool> when) => sessions
            .Where(s => s.TeacherId == c.Teachers[teacher].PersonId && when(s.SessionDate)).Select(s => (DateOnly?)s.SessionDate).Order().FirstOrDefault();
        DateOnly? LastDayOf(string teacher, Func<DateOnly, bool> when) => sessions
            .Where(s => s.TeacherId == c.Teachers[teacher].PersonId && when(s.SessionDate)).Select(s => (DateOnly?)s.SessionDate).Max();
        TeacherAbsence Absence(string teacher, DateOnly day, string reason, string status, DateOnly askedOn) => new()
        {
            TeacherId = c.Teachers[teacher].PersonId, FromDate = day, ToDate = day, Reason = reason, DeclaredByPersonId = c.Teachers[teacher].PersonId,
            CreatedAt = askedOn.ToDateTime(new TimeOnly(16, 30)), Status = status,
            DecidedByPersonId = status == "Requested" ? null : c.Principal.PersonId,
            DecidedAt = status == "Requested" ? null : askedOn.ToDateTime(new TimeOnly(17, 15)),
        };

        // Đã qua: cô Hạnh (Ngữ văn) nghỉ ốm, tổ trưởng xếp giáo viên cùng tổ còn rảnh dạy thay.
        if (LastDayOf("HANHHB01", d => d < today.AddDays(-7)) is { } sick)
        {
            var absence = Absence("HANHHB01", sick, "Nghỉ ốm.", "Approved", sick.AddDays(-1));
            c.Db.TeacherAbsence.Add(absence);
            foreach (var s in sessions.Where(s => s.TeacherId == c.Teachers["HANHHB01"].PersonId && s.SessionDate == sick))
            {
                var sub = new[] { "KHANHNA01", "PHUONGHT01" }.FirstOrDefault(t => !sessions.Any(o =>
                    o.TeacherId == c.Teachers[t].PersonId && o.SessionDate == sick && o.PeriodSlot == s.PeriodSlot));
                s.TeacherAbsence = absence;
                s.Source = "Manual";
                s.UpdatedByPersonId = c.Teachers["KHANHNA01"].PersonId;
                s.UpdatedAt = sick.AddDays(-1).ToDateTime(new TimeOnly(18, 0));
                if (sub is null) { s.Status = "Cancelled"; s.ChangeNote = "Hủy tiết Chờ xử lý"; continue; }
                s.TeacherId = c.Teachers[sub].PersonId;
                s.ChangeNote = $"Dạy thay: {c.Teachers[sub].FullName}";
            }
        }

        // Sắp tới, đã duyệt: thầy Huy (KHTN) đi tập huấn vào ngày có ít nhất hai tiết; tổ trưởng KHTN xếp người dạy thay hoặc hủy tiết.
        var huy = c.Teachers["HUYHA01"].PersonId;
        if (DayOf("HUYHA01", d => d >= today.AddDays(2) && sessions.Count(s => s.TeacherId == huy && s.SessionDate == d) >= 2) is { } training)
        {
            var absence = Absence("HUYHA01", training, "Đi tập huấn chuyên môn của Sở.", "Approved", today.AddDays(-1));
            c.Db.TeacherAbsence.Add(absence);
            foreach (var s in sessions.Where(s => s.TeacherId == c.Teachers["HUYHA01"].PersonId && s.SessionDate == training))
            {
                s.Status = "Pending";
                s.TeacherId = null;
                s.TeacherAbsence = absence;
                s.Source = "Manual";
                s.UpdatedByPersonId = c.Principal.PersonId;
                s.UpdatedAt = absence.DecidedAt;
                s.ChangeNote = $"Giáo viên {c.Teachers["HUYHA01"].FullName} nghỉ ngày {training:dd/MM/yyyy}";
            }
        }

        // Xa hơn, chờ duyệt: cô Nga (Toán, phân hiệu 2) xin nghỉ việc gia đình.
        if (DayOf("NGALK01", d => d >= today.AddDays(7)) is { } family)
            c.Db.TeacherAbsence.Add(Absence("NGALK01", family, "Việc gia đình.", "Requested", today));
    }

    private static void Leave(Ctx c, Person pupil, string className, DateOnly from, DateOnly to, string? slotIds, string reason, string status,
        DateOnly askedOn, string? note = null)
    {
        var decided = status is "Approved" or "Rejected";
        c.Db.LeaveRequest.Add(new LeaveRequest
        {
            StudentId = pupil.PersonId, ParentId = c.ParentOf[pupil.PersonId], ClassId = c.Classes[className].ClassId, FromDate = from, ToDate = to,
            SlotIds = slotIds, Reason = reason, Status = status, CreatedAt = askedOn.ToDateTime(new TimeOnly(19, 0)),
            DecidedByPersonId = decided ? c.Homerooms[className].PersonId : null, DecidedAt = decided ? askedOn.ToDateTime(new TimeOnly(20, 30)) : null,
            DecisionNote = note,
        });
    }
}
