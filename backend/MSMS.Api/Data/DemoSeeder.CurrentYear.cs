using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Rules;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Sch.Services;
using static MSMS.Api.Data.DemoSeedData;

namespace MSMS.Api.Data;

/// <summary>
/// Năm học hiện hành 2026-2027, đang giữa học kỳ I (mốc ngày tính theo hôm nay lúc chạy seeder):
/// thời khóa biểu học kỳ I hai buổi đã phát hành cho 9 lớp (thứ Ba của <see cref="PinnedTeacher"/> cố định: sáng tiết 1–2 và chiều tiết 1–2 đều là Toán 6A1, ngoài ra không tiết nào);
/// điểm danh mọi tiết từ đầu năm tới hôm qua; điểm thường xuyên và giữa kỳ của 7 lớp (để trống <see cref="UngradedClasses"/> để demo nhập
/// điểm). Không có đơn nghỉ nào của học sinh hay giáo viên. Học kỳ II để trống cho demo import thời khóa biểu.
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

    /// <summary>Giáo viên Toán và chủ nhiệm 6A1, dạy cố định chiều thứ Ba tiết 1–3 của lớp này.</summary>
    private const string PinnedTeacher = "KIENTD01";

    /// <summary>Hai lớp (mỗi phân hiệu một lớp) chưa có điểm học kỳ I, để demo nhập điểm trên giao diện hoặc bằng file Excel.</summary>
    public static readonly string[] UngradedClasses = ["6A1", "6A3"];

    private static async Task SeedCurrentYearAsync(Ctx c)
    {
        var db = c.Db;
        var today = c.Today;
        var sem1 = c.Year.Semester.Single(s => s.SemesterNo == 1);
        var holidays = (await db.Holiday.Where(h => h.AcademicYearId == c.Year.AcademicYearId).Select(h => h.HolidayDate).ToListAsync()).ToHashSet();

        // ---- Thời khóa biểu học kỳ I: mỗi phân hiệu một phiên bản, phát hành trước ngày khai giảng ----
        var pinned = Enumerable.Range(1, 2).SelectMany(no => new[]
        {
            new Cell("6A1", 3, new SlotKey(SessionOfDay.Morning, no), "TOAN", PinnedTeacher),
            new Cell("6A1", 3, new SlotKey(SessionOfDay.Afternoon, no), "TOAN", PinnedTeacher),
        }).ToList();
        var grid = BuildGrid(CurrentPlans, WeeklyLessons, CurrentPeriods, pinned);
        var publishedAt = sem1.StartDate.AddDays(-4).ToDateTime(new TimeOnly(9, 0));
        var sessions = new List<TeachingSession>();
        foreach (var campus in c.Campuses.Values)
            sessions.AddRange(Publish(c, campus, sem1, grid.Where(g => c.Classes[g.Class].CampusId == campus.CampusId), c.Classes, holidays,
                c.Vices[campus.Name], publishedAt, $"TKB_{campus.Code}_HK1_{c.Year.Name}.xlsx"));
        await db.SaveChangesAsync();

        // ---- Điểm danh: em Thắng nghỉ hai ngày, em Đạt nghỉ hai ngày và vài lần đi muộn tiết đầu, các em khác lác đác ----
        var past = sessions.Select(s => s.SessionDate).Where(d => d < today).Distinct().Order().ToList();
        var roster = Pupils.GroupBy(p => p.Class).ToDictionary(g => g.Key, g => g.Select(p => c.Pupils[p.Name].PersonId).ToList());
        var absentDays = new HashSet<(int StudentId, DateOnly Date)>();   // vắng cả ngày
        var lateOn = new HashSet<(int StudentId, DateOnly Date)>();
        if (past.Count >= 22)
        {
            var thang = c.Pupils["Trần Văn Thắng"].PersonId;
            var dat = c.Pupils["Mai Xuân Đạt"].PersonId;
            absentDays.UnionWith([(thang, past[^12]), (thang, past[^11]), (dat, past[^6]), (dat, past[^20])]);
            foreach (var i in new[] { 3, 9, 15 }) lateOn.Add((dat, past[^i]));
        }

        var rng = new Random(20260905);
        foreach (var s in sessions.Where(s => s.SessionDate < today && s.Status == "Scheduled").OrderBy(s => s.SessionDate).ThenBy(s => s.PeriodSlot.StartTime))
            TakeAttendance(c, s, roster[s.Class.Name], id =>
            {
                if (absentDays.Contains((id, s.SessionDate))) return AttendanceStatuses.Absent;
                if (lateOn.Contains((id, s.SessionDate)) && s.PeriodSlot.SessionOfDay == SessionOfDay.Morning && s.PeriodSlot.PeriodNo == 1)
                    return AttendanceStatuses.Late;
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
}
