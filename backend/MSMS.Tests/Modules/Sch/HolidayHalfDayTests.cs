using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Errors;
using MSMS.Api.Common.Rules;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Sch.Dtos;
using MSMS.Api.Modules.Sch.Services;
using static MSMS.Tests.Modules.Sch.SchTestSupport;

namespace MSMS.Tests.Modules.Sch;

/// <summary>Nghỉ nửa ngày: chỉ tiết của buổi nghỉ bị hủy; khai thêm buổi còn lại thì thành nghỉ cả ngày.</summary>
public class HolidayHalfDayTests
{
    private const int Year = 1, Teacher = 50, Student1 = 60;
    private const int MorningSlot = 2, AfternoonSlot = 7;
    // Đồng hồ giả: 20/10/2026 là Thứ Ba; Wed = 21/10, Thu = 22/10.
    private static readonly DateOnly Wed = Today.AddDays(1), Thu = Today.AddDays(2);

    private static (MsmsDbContext Db, CalendarService Svc) Create()
    {
        var db = NewDb();
        AddCampus(db, 1, "Phân hiệu 1");
        AddYear(db, Year, "2026-2027", D(2026, 9, 5), D(2027, 5, 31), current: true);
        AddClass(db, 10, 1, Year, "6A1");
        AddStaff(db, Teacher, "Cô Lan");
        db.Subject.Add(new Subject { SubjectId = 1, DepartmentId = 1, Name = "Toán", Abbreviation = "TOAN", IsActive = true });
        db.PeriodSlot.Add(new PeriodSlot { PeriodSlotId = MorningSlot, SessionOfDay = SessionOfDay.Morning, PeriodNo = 2, StartTime = new TimeOnly(9, 0), EndTime = new TimeOnly(9, 45), IsActive = true });
        db.PeriodSlot.Add(new PeriodSlot { PeriodSlotId = AfternoonSlot, SessionOfDay = SessionOfDay.Afternoon, PeriodNo = 2, StartTime = new TimeOnly(14, 20), EndTime = new TimeOnly(15, 5), IsActive = true });
        db.Enrollment.Add(new Enrollment { StudentId = Student1, ClassId = 10, StartDate = D(2026, 9, 5), CreatedAt = DateTime.UtcNow });
        db.SaveChanges();
        return (db, NewService(db));
    }

    private static TeachingSession Session(MsmsDbContext db, DateOnly date, int slotId)
    {
        var s = new TeachingSession
        {
            ClassId = 10, SubjectId = 1, TeacherId = Teacher, SessionDate = date, PeriodSlotId = slotId,
            Status = "Scheduled", Source = "Auto", CreatedAt = DateTime.UtcNow,
        };
        db.TeachingSession.Add(s);
        db.SaveChanges();
        return s;
    }

    private static Task<HolidayRangeResultDto> Declare(CalendarService svc, DateOnly from, DateOnly to, string? session) =>
        svc.CreateHolidayRangeAsync(new HolidayRangeRequest(Year, null, from, to, "Họp phụ huynh", session));

    private static async Task<string> StatusOf(MsmsDbContext db, TeachingSession s) =>
        (await db.TeachingSession.AsNoTracking().FirstAsync(x => x.SessionId == s.SessionId)).Status;

    [Fact]
    public async Task MorningOff_CancelsOnlyMorningSessions()
    {
        var (db, svc) = Create();
        var morning = Session(db, Wed, MorningSlot);
        var afternoon = Session(db, Wed, AfternoonSlot);

        Assert.Equal(1, (await svc.HolidayImpactAsync(null, Wed, Wed, SessionOfDay.Morning)).Sessions);
        Assert.Equal(2, (await svc.HolidayImpactAsync(null, Wed, Wed)).Sessions);
        var r = await Declare(svc, Wed, Wed, SessionOfDay.Morning);

        Assert.Equal(1, r.CancelledSessions);
        Assert.Equal("Cancelled", await StatusOf(db, morning));
        Assert.Equal("Scheduled", await StatusOf(db, afternoon));
        Assert.Equal(SessionOfDay.Morning, (await db.Holiday.AsNoTracking().SingleAsync()).SessionOfDay);
        var toStudent = Assert.Single(db.Notification.Where(n => n.RecipientPersonId == Student1));
        Assert.StartsWith("21/10/2026 nghỉ buổi sáng (Họp phụ huynh); 1 tiết buổi sáng đã hủy.", toStudent.Body);
    }

    [Fact]
    public async Task AfternoonAfterMorning_BecomesFullDay_AndCancelsTheAfternoon()
    {
        var (db, svc) = Create();
        var afternoon = Session(db, Wed, AfternoonSlot);
        await Declare(svc, Wed, Wed, SessionOfDay.Morning);

        var r = await Declare(svc, Wed, Thu, SessionOfDay.Afternoon);

        Assert.Equal(1, r.Created);            // Thu: nghỉ chiều mới
        Assert.Equal(1, r.ExtendedToFullDay);  // Wed: sáng + chiều = cả ngày
        Assert.Equal(0, r.SkippedExisting);
        Assert.Equal("Cancelled", await StatusOf(db, afternoon));
        var rows = await db.Holiday.AsNoTracking().OrderBy(h => h.HolidayDate).ToListAsync();
        Assert.Equal(2, rows.Count);
        Assert.Null(rows[0].SessionOfDay);
        Assert.Equal(SessionOfDay.Afternoon, rows[1].SessionOfDay);
    }

    [Fact]
    public async Task SameHalfAgain_OrHalfOnAFullDay_IsRejected()
    {
        var (_, svc) = Create();
        await Declare(svc, Wed, Wed, SessionOfDay.Morning);
        await Declare(svc, Thu, Thu, null);

        await Assert.ThrowsAsync<ApiException>(() => Declare(svc, Wed, Wed, SessionOfDay.Morning));
        await Assert.ThrowsAsync<ApiException>(() => Declare(svc, Thu, Thu, SessionOfDay.Afternoon));
    }

    [Fact]
    public async Task UnknownSession_IsRejected()
    {
        var (_, svc) = Create();
        await Assert.ThrowsAsync<ApiException>(() => Declare(svc, Wed, Wed, "Evening"));
    }

    [Fact]
    public void HolidayDates_HalfDaysOfDifferentScopesAddUpToAFullDay()
    {
        var day = D(2026, 10, 21);
        var other = D(2026, 10, 22);
        (DateOnly, string?)[] rows = [(day, SessionOfDay.Morning), (day, SessionOfDay.Afternoon), (other, SessionOfDay.Morning)];

        Assert.Equal(new[] { day }, SchoolCalendarRules.HolidayDates(rows));
        Assert.Equal(new HashSet<DateOnly> { day, other }, SchoolCalendarRules.HolidayDates(rows, SessionOfDay.Morning));
        Assert.Equal(new[] { day }, SchoolCalendarRules.HolidayDates(rows, SessionOfDay.Afternoon));
    }
}
