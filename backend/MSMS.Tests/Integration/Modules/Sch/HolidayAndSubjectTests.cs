using MSMS.Api.Data.Entities;
using MSMS.Tests.Integration.Infrastructure;

namespace MSMS.Tests.Integration.Modules.Sch;

/// <summary>SCH-02, SCH-03: khai đợt nghỉ, nghỉ một buổi, xóa nhiều ngày nghỉ và chặn ngừng môn còn tiết (STR-32..35).</summary>
[Collection("api")]
public class HolidayAndSubjectTests(ApiFactory f)
{
    private World w => f.World;
    private static int campusTick;

    /// <summary>Phân hiệu riêng cho mỗi test để ngày nghỉ không ảnh hưởng test khác.</summary>
    private async Task<(ApiClient Admin, int Campus, int Class, DateOnly Monday)> SetupAsync()
    {
        await w.EnsureAsync();
        f.Clock.Reset();
        var n = Interlocked.Increment(ref campusTick);
        var campus = await f.WithDbAsync(async db =>
        {
            var c = new Campus { Code = "HD" + World.Uniq(), Name = "Phân hiệu nghỉ " + World.Uniq(), IsActive = true, CreatedAt = f.Clock.Now };
            db.Campus.Add(c);
            await db.SaveChangesAsync();
            return c.CampusId;
        });
        var cls = await w.NewClassAsync(campus, "HD" + World.Uniq(), 6);
        return (await f.LoginAsync(w.SchoolAdmin.Username), campus, cls, w.NextMonday().AddDays(7 * n));
    }

    private object Range(int campus, DateOnly from, DateOnly to, string? session = null) =>
        new { academicYearId = w.YearId, campusId = campus, startDate = World.Iso(from), endDate = World.Iso(to), reason = "Nghỉ đợt", sessionOfDay = session };

    [Fact]
    public async Task STR_32_A_holiday_range_skips_sunday_and_cancels_the_unlocked_sessions()
    {
        var (admin, campus, cls, monday) = await SetupAsync();
        var s = await w.NewScenarioAsync();
        var session = await w.NewSessionAsync(cls, s.SubjectId, s.Absent.PersonId, monday, 1);

        var r = await admin.PostAsync("/api/sch/holidays/range", Range(campus, monday, monday.AddDays(6)));
        Assert.True(r.Status == 200, r.Raw);
        Assert.Equal(6, r.Body!["created"]!.GetValue<int>());
        Assert.Equal(1, r.Body["skippedSundays"]!.GetValue<int>());
        Assert.Equal(1, r.Body["cancelledSessions"]!.GetValue<int>());
        Assert.Equal("Cancelled", (await w.SessionAsync(session)).Status);

        var again = await admin.PostAsync("/api/sch/holidays/range", Range(campus, monday, monday.AddDays(6)));
        Assert.Equal(400, again.Status);
        Assert.StartsWith("Các ngày đã chọn đều là Chủ nhật hoặc đã khai", again.Message);
    }

    [Fact]
    public async Task STR_33_Range_validations_and_a_half_day_is_extended_to_a_full_day()
    {
        var (admin, campus, _, monday) = await SetupAsync();
        var reversed = await admin.PostAsync("/api/sch/holidays/range", Range(campus, monday.AddDays(1), monday));
        Assert.Equal("Ngày kết thúc phải bằng hoặc sau ngày bắt đầu.", reversed.Message);
        var tooLong = await admin.PostAsync("/api/sch/holidays/range", Range(campus, monday, monday.AddDays(31)));   // 32 ngày
        Assert.Equal("Một đợt nghỉ dài tối đa 31 ngày. Chia thành nhiều đợt.", tooLong.Message);

        Assert.Equal(200, (await admin.PostAsync("/api/sch/holidays/range", Range(campus, monday, monday, "Morning"))).Status);
        var afternoon = await admin.PostAsync("/api/sch/holidays/range", Range(campus, monday, monday, "Afternoon"));
        Assert.True(afternoon.Status == 200, afternoon.Raw);
        Assert.Equal(1, afternoon.Body!["extendedToFullDay"]!.GetValue<int>());
        Assert.Null(await f.WithDbAsync(db => db.Holiday.Where(h => h.CampusId == campus && h.HolidayDate == monday).Select(h => h.SessionOfDay).SingleAsync()));
    }

    [Fact]
    public async Task STR_34_Several_holidays_are_deleted_together_or_not_at_all()
    {
        var (admin, campus, _, monday) = await SetupAsync();
        Assert.Equal(200, (await admin.PostAsync("/api/sch/holidays/range", Range(campus, monday, monday.AddDays(1)))).Status);
        var ids = await f.WithDbAsync(db => db.Holiday.Where(h => h.CampusId == campus).Select(h => h.HolidayId).ToListAsync());

        Assert.Equal(400, (await admin.PostAsync("/api/sch/holidays/delete", new { holidayIds = Array.Empty<int>() })).Status);
        Assert.Equal(404, (await admin.PostAsync("/api/sch/holidays/delete", new { holidayIds = ids.Append(99999999).ToArray() })).Status);
        Assert.Equal(2, await f.WithDbAsync(db => db.Holiday.CountAsync(h => h.CampusId == campus)));
        Assert.Equal(204, (await admin.PostAsync("/api/sch/holidays/delete", new { holidayIds = ids })).Status);
        Assert.Equal(0, await f.WithDbAsync(db => db.Holiday.CountAsync(h => h.CampusId == campus)));
    }

    [Fact]
    public async Task STR_35_A_subject_with_lessons_still_to_teach_cannot_be_deactivated()
    {
        await w.EnsureAsync();
        f.Clock.Reset();
        var s = await w.NewScenarioAsync();
        var admin = await f.LoginAsync(w.SchoolAdmin.Username);
        var session = await w.NewSessionAsync(s.ClassAId, s.SubjectId, s.Absent.PersonId, w.NextMonday(), 1);

        var refused = await admin.PutAsync($"/api/sch/subjects/{s.SubjectId}/active", new { isActive = false });
        Assert.Equal(400, refused.Status);
        Assert.Contains("còn 1 tiết chưa dạy", refused.Message);

        await f.WithDbAsync(async db => { (await db.TeachingSession.FindAsync(session))!.Status = "Cancelled"; await db.SaveChangesAsync(); });
        Assert.Equal(204, (await admin.PutAsync($"/api/sch/subjects/{s.SubjectId}/active", new { isActive = false })).Status);
    }
}
