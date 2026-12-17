using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Errors;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Sch.Dtos;
using MSMS.Api.Modules.Sch.Services;
using static MSMS.Tests.Modules.Sch.SchTestSupport;

namespace MSMS.Tests.Modules.Sch;

/// <summary>Khai một đợt nghỉ (nghỉ Tết): mỗi ngày một dòng Holiday, bỏ qua Chủ nhật và ngày đã khai, hủy tiết của cả đợt trong một lần lưu.</summary>
public class HolidayRangeTests
{
    private const int Year = 1, Teacher = 50, Student1 = 60;
    private const int SlotOpen = 2;
    // Đồng hồ giả: 20/10/2026 là Thứ Ba. Khoảng 21/10 (Thứ Tư) – 26/10 (Thứ Hai) có một Chủ nhật 25/10.
    private static readonly DateOnly Wed = Today.AddDays(1), Thu = Today.AddDays(2), Fri = Today.AddDays(3), Sun = Today.AddDays(5), Mon = Today.AddDays(6);

    private static (MsmsDbContext Db, CalendarService Svc) Create()
    {
        var db = NewDb();
        AddCampus(db, 1, "Phân hiệu 1");
        AddYear(db, Year, "2026-2027", D(2026, 9, 5), D(2027, 5, 31), current: true);
        AddClass(db, 10, 1, Year, "6A1");
        AddStaff(db, Teacher, "Cô Lan");
        db.Subject.Add(new Subject { SubjectId = 1, DepartmentId = 1, Name = "Toán", Abbreviation = "TOAN", IsActive = true });
        db.PeriodSlot.Add(new PeriodSlot { PeriodSlotId = SlotOpen, SessionOfDay = "Morning", PeriodNo = 2, StartTime = new TimeOnly(9, 0), EndTime = new TimeOnly(9, 45), IsActive = true });
        db.Enrollment.Add(new Enrollment { StudentId = Student1, ClassId = 10, StartDate = D(2026, 9, 5), CreatedAt = DateTime.UtcNow });
        db.SaveChanges();
        return (db, NewService(db));
    }

    private static TeachingSession Session(MsmsDbContext db, DateOnly date)
    {
        var s = new TeachingSession
        {
            ClassId = 10, SubjectId = 1, TeacherId = Teacher, SessionDate = date, PeriodSlotId = SlotOpen,
            Status = "Scheduled", Source = "Auto", CreatedAt = DateTime.UtcNow,
        };
        db.TeachingSession.Add(s);
        db.SaveChanges();
        return s;
    }

    private static Task<HolidayRangeResultDto> Declare(CalendarService svc, DateOnly from, DateOnly to, int? campusId = null) =>
        svc.CreateHolidayRangeAsync(new HolidayRangeRequest(Year, campusId, from, to, "Nghỉ Tết"));

    [Fact]
    public async Task Range_SavesOneRowPerDay_SkippingSundayAndDaysAlreadyDeclared()
    {
        var (db, svc) = Create();
        await svc.CreateHolidayAsync(new HolidayRequest(Year, null, Thu, "Đã khai"));

        var r = await Declare(svc, Wed, Mon);

        Assert.Equal(4, r.Created);          // 21, 23, 24, 26
        Assert.Equal(1, r.SkippedExisting);  // 22
        Assert.Equal(1, r.SkippedSundays);   // 25
        var dates = await db.Holiday.AsNoTracking().Select(h => h.HolidayDate).OrderBy(d => d).ToListAsync();
        Assert.Equal(5, dates.Count);
        Assert.DoesNotContain(Sun, dates);
        Assert.Equal(5, dates.Distinct().Count());
    }

    [Fact]
    public async Task Range_CancelsSessionsOfEveryDay_AndNotifiesOncePerPerson()
    {
        var (db, svc) = Create();
        var a = Session(db, Wed);
        var b = Session(db, Fri);
        var after = Session(db, Mon.AddDays(1));

        Assert.Equal(2, (await svc.HolidayImpactAsync(null, Wed, Mon)).Sessions);
        var r = await Declare(svc, Wed, Mon);

        Assert.Equal(2, r.CancelledSessions);
        Assert.Equal("Cancelled", (await db.TeachingSession.FindAsync(a.SessionId))!.Status);
        Assert.Equal("Cancelled", (await db.TeachingSession.FindAsync(b.SessionId))!.Status);
        Assert.Equal("Scheduled", (await db.TeachingSession.FindAsync(after.SessionId))!.Status);

        var toStudent = Assert.Single(db.Notification.Where(n => n.RecipientPersonId == Student1));
        Assert.Contains("Từ 21/10/2026 đến 26/10/2026", toStudent.Body);
        Assert.Single(db.Notification.Where(n => n.RecipientPersonId == Teacher));
        Assert.Single(db.AuditLog);
    }

    [Fact]
    public async Task SingleDayRange_KeepsTheOneDayMessage()
    {
        var (db, svc) = Create();
        Session(db, Wed);

        var r = await Declare(svc, Wed, Wed);

        Assert.Equal(1, r.Created);
        var toStudent = Assert.Single(db.Notification.Where(n => n.RecipientPersonId == Student1));
        Assert.StartsWith("21/10/2026 là ngày nghỉ (Nghỉ Tết)", toStudent.Body);
    }

    [Fact]
    public async Task Range_Rejects_WhenNothingLeftToSave_EndBeforeStart_TooLong_OrOutsideYear()
    {
        var (db, svc) = Create();
        await svc.CreateHolidayAsync(new HolidayRequest(Year, null, Wed, null));

        var dup = await Assert.ThrowsAsync<ApiException>(() => Declare(svc, Wed, Wed));
        Assert.Equal("Ngày này đã khai là ngày nghỉ cho phạm vi đã chọn.", dup.Message);
        await Assert.ThrowsAsync<ApiException>(() => Declare(svc, Sun, Sun));
        await Assert.ThrowsAsync<ApiException>(() => Declare(svc, Mon, Wed));
        await Assert.ThrowsAsync<ApiException>(() => Declare(svc, Wed, Wed.AddDays(CalendarService.MaxHolidayRangeDays)));
        await Assert.ThrowsAsync<ApiException>(() => Declare(svc, D(2027, 5, 30), D(2027, 6, 2)));
        Assert.Equal(1, await db.Holiday.CountAsync());
    }

    [Fact]
    public async Task DeleteMany_RemovesTheWholeRangeAtOnce_AndKeepsCancelledSessionsCancelled()
    {
        var (db, svc) = Create();
        var s = Session(db, Wed);
        await Declare(svc, Wed, Fri);
        var ids = await db.Holiday.Select(h => h.HolidayId).ToListAsync();

        Assert.Equal(3, await svc.DeleteHolidaysAsync(ids));

        Assert.Empty(db.Holiday);
        Assert.Equal("Cancelled", (await db.TeachingSession.FindAsync(s.SessionId))!.Status);   // BR-15
    }

    [Fact]
    public async Task DeleteMany_DeletesNothing_WhenOneDayIsAlreadyGone()
    {
        var (db, svc) = Create();
        await Declare(svc, Wed, Fri);
        var ids = await db.Holiday.Select(h => h.HolidayId).ToListAsync();

        await Assert.ThrowsAsync<ApiException>(() => svc.DeleteHolidaysAsync([.. ids, 9999]));
        await Assert.ThrowsAsync<ApiException>(() => svc.DeleteHolidaysAsync([]));
        Assert.Equal(3, await db.Holiday.CountAsync());
    }

    [Fact]
    public async Task CampusRange_DoesNotCountWholeSchoolDaysAsDeclared()
    {
        var (db, svc) = Create();
        await svc.CreateHolidayAsync(new HolidayRequest(Year, null, Wed, null));

        var r = await Declare(svc, Wed, Thu, campusId: 1);

        Assert.Equal(2, r.Created);
        Assert.Equal(0, r.SkippedExisting);
    }
}
