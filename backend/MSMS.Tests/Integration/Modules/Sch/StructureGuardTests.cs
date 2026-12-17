using MSMS.Api.Data.Entities;
using MSMS.Tests.Integration.Infrastructure;

namespace MSMS.Tests.Integration.Modules.Sch;

/// <summary>SCH-02/03: các chặn khi ngừng lớp, ngừng khung giờ, đổi và xóa năm học (STR-13, 17, 21, 22).</summary>
[Collection("api")]
public class StructureGuardTests(ApiFactory f)
{
    private World w => f.World;
    private async Task<ApiClient> AdminAsync() { await w.EnsureAsync(); f.Clock.Reset(); return await f.LoginAsync(w.SchoolAdmin.Username); }
    private static string U() => World.Uniq();

    [Fact]
    public async Task STR_13_Deactivating_a_class_is_blocked_until_pupils_sessions_and_homeroom_are_cleared()
    {
        var a = await AdminAsync();
        var s = await w.NewScenarioAsync();
        var cls = s.ClassAId;
        var (pupil, enr) = await w.NewStudentAsync(cls, "HS ngừng lớp " + U());
        var day = f.Clock.Today.AddDays(3);
        var session = await w.NewSessionAsync(cls, s.SubjectId, s.Absent.PersonId, day, 1);
        var hr = await f.WithDbAsync(async db =>
        {
            var h = new HomeroomAssignment { ClassId = cls, StaffId = s.Sub.PersonId, StartDate = new DateOnly(2026, 9, 5), CreatedAt = f.Clock.Now };
            db.HomeroomAssignment.Add(h);
            await db.SaveChangesAsync();
            return h.Id;
        });
        // Bước 1: còn học sinh
        var r1 = await a.PutAsync($"/api/sch/classes/{cls}/active", new { isActive = false });
        Assert.Equal(400, r1.Status);
        Assert.Equal("Lớp còn 1 học sinh đang học hoặc sắp vào lớp. Chuyển lớp hoặc cho rời lớp trước.", r1.Message);
        // Bước 2: cho học sinh rời lớp, còn tiết và chủ nhiệm
        Assert.Equal(204, (await (await f.LoginAsync(w.ViceA.Username)).PostAsync($"/api/sch/enrollments/{enr}/close", new { reason = "SchoolTransfer" })).Status);
        await f.WithDbAsync(async db => { (await db.Enrollment.SingleAsync(e => e.EnrollmentId == enr)).EndDate = f.Clock.Today.AddDays(-1); await db.SaveChangesAsync(); });   // rời lớp từ hôm qua
        var r2 = await a.PutAsync($"/api/sch/classes/{cls}/active", new { isActive = false });
        Assert.Equal(400, r2.Status);
        Assert.StartsWith("Lớp còn 1 tiết chưa diễn ra", r2.Message);
        Assert.Contains("chủ nhiệm " + s.Sub.FullName, r2.Message);
        Assert.EndsWith("Dọn xong rồi ngừng hoạt động lớp.", r2.Message);
        // Bước 3: hủy tiết
        await f.WithDbAsync(async db => { (await db.TeachingSession.SingleAsync(x => x.SessionId == session)).Status = "Cancelled"; await db.SaveChangesAsync(); });
        var r3 = await a.PutAsync($"/api/sch/classes/{cls}/active", new { isActive = false });
        Assert.Equal(400, r3.Status);
        Assert.DoesNotContain("tiết chưa diễn ra", r3.Message);
        Assert.Contains("chủ nhiệm", r3.Message);
        // Bước 4: kết thúc chủ nhiệm
        await f.WithDbAsync(async db => { (await db.HomeroomAssignment.SingleAsync(x => x.Id == hr)).EndDate = f.Clock.Today.AddDays(-1); await db.SaveChangesAsync(); });
        var r4 = await a.PutAsync($"/api/sch/classes/{cls}/active", new { isActive = false });
        Assert.True(r4.Ok);
        Assert.False(await f.WithDbAsync(db => db.Class.Where(c => c.ClassId == cls).Select(c => c.IsActive).SingleAsync()));
        Assert.NotEqual(0, pupil.PersonId);
    }

    [Fact]
    public async Task STR_14_Grade_of_a_class_changes_only_while_it_has_no_sessions_assignments_or_grades()
    {
        var a = await AdminAsync();
        var s = await w.NewScenarioAsync();
        // Lớp chỉ có học sinh: sửa khối khai nhầm được
        var fresh = await w.NewClassAsync(w.CampusAId, "KN" + U(), 6);
        await w.NewStudentAsync(fresh, "HS khối nhầm " + U());
        Assert.Equal(204, (await a.PutAsync($"/api/sch/classes/{fresh}", new { name = "KN" + U(), gradeLevel = 7 })).Status);
        Assert.Equal(7, await f.WithDbAsync(db => db.Class.Where(c => c.ClassId == fresh).Select(c => (int)c.GradeLevel).SingleAsync()));
        // Lớp đã có tiết học: không đổi khối, vẫn sửa tên được
        var cls = s.ClassAId;
        await w.NewSessionAsync(cls, s.SubjectId, s.Absent.PersonId, f.Clock.Today.AddDays(3), 1);
        var grade = await f.WithDbAsync(db => db.Class.Where(c => c.ClassId == cls).Select(c => c.GradeLevel).SingleAsync());
        var blocked = await a.PutAsync($"/api/sch/classes/{cls}", new { name = "KD" + U(), gradeLevel = grade == 9 ? 8 : grade + 1 });
        Assert.Equal(400, blocked.Status);
        Assert.Contains("đã có tiết học nên không đổi khối được", blocked.Message);
        Assert.Equal(204, (await a.PutAsync($"/api/sch/classes/{cls}", new { name = "KD" + U(), gradeLevel = grade })).Status);
    }

    [Fact]
    public async Task STR_20b_Homeroom_end_follows_the_year_end_and_a_late_appointment_blocks_shortening()
    {
        var a = await AdminAsync();
        // Năm học không được trùng tên hay chồng khoảng với năm có sẵn (kể cả năm do lần chạy trước tạo): chọn năm còn trống.
        var taken = await f.WithDbAsync(db => db.AcademicYear.Select(y => y.StartDate.Year).ToListAsync());
        var by = Enumerable.Range(0, 400).Select(i => 2900 + i * 2).First(y => !taken.Any(t => Math.Abs(t - y) <= 1));
        var (yearId, start, end, cls, early, late) = await f.WithDbAsync(async db =>
        {
            var y = new AcademicYear { Name = $"{by}-{by + 1}", StartDate = new DateOnly(by, 9, 5), EndDate = new DateOnly(by + 1, 5, 31), IsCurrent = false };
            db.AcademicYear.Add(y);
            await db.SaveChangesAsync();
            var c = new Class { CampusId = w.CampusAId, AcademicYearId = y.AcademicYearId, Name = "NH" + U(), GradeLevel = 6, IsActive = true, CreatedAt = f.Clock.Now };
            db.Class.Add(c);
            await db.SaveChangesAsync();
            var t1 = (await w.NewStaffAsync("GVCN 1 " + U(), "Teacher", w.CampusAId, null)).PersonId;
            var t2 = (await w.NewStaffAsync("GVCN 2 " + U(), "Teacher", w.CampusAId, null)).PersonId;
            var h1 = new HomeroomAssignment { ClassId = c.ClassId, StaffId = t1, StartDate = y.StartDate, EndDate = new DateOnly(by + 1, 4, 30), CreatedAt = f.Clock.Now };
            var h2 = new HomeroomAssignment { ClassId = c.ClassId, StaffId = t2, StartDate = new DateOnly(by + 1, 5, 1), EndDate = y.EndDate, CreatedAt = f.Clock.Now };
            db.HomeroomAssignment.AddRange(h1, h2);
            await db.SaveChangesAsync();
            return (y.AcademicYearId, y.StartDate, y.EndDate, c.ClassId, h1.Id, h2.Id);
        });
        string Iso(DateOnly d) => d.ToString("yyyy-MM-dd");
        // Kéo dài năm học: bản kết thúc đúng ngày cuối năm đi theo, bản đã kết thúc sớm giữ nguyên.
        var longer = end.AddDays(10);
        Assert.Equal(204, (await a.PutAsync($"/api/sch/academic-years/{yearId}", new { name = $"{by}-{by + 1}", startDate = Iso(start), endDate = Iso(longer) })).Status);
        Assert.Equal(longer, await f.WithDbAsync(db => db.HomeroomAssignment.Where(h => h.Id == late).Select(h => h.EndDate).SingleAsync()));
        Assert.Equal(new DateOnly(by + 1, 4, 30), await f.WithDbAsync(db => db.HomeroomAssignment.Where(h => h.Id == early).Select(h => h.EndDate).SingleAsync()));
        // Rút ngắn tới trước ngày bắt đầu của bản chủ nhiệm sau: chặn.
        var blocked = await a.PutAsync($"/api/sch/academic-years/{yearId}", new { name = $"{by}-{by + 1}", startDate = Iso(start), endDate = Iso(new DateOnly(by + 1, 4, 20)) });
        Assert.Equal(400, blocked.Status);
        Assert.Contains("Hủy lịch hẹn đó trước", blocked.Message);
        Assert.NotEqual(0, cls);
    }

    [Fact]
    public async Task STR_17_A_period_slot_used_by_sessions_cannot_be_deactivated()
    {
        var a = await AdminAsync();
        var s = await w.NewScenarioAsync();
        await w.NewSessionAsync(s.ClassAId, s.SubjectId, s.Absent.PersonId, f.Clock.Today.AddDays(4), 1);
        var slotId = await f.WithDbAsync(db => db.PeriodSlot.Where(p => p.SessionOfDay == "Morning" && p.PeriodNo == 1).Select(p => p.PeriodSlotId).SingleAsync());
        var r = await a.PutAsync($"/api/sch/period-slots/{slotId}/active", new { isActive = false });
        Assert.Equal(400, r.Status);
        Assert.Equal("Khung giờ đang có tiết học hoặc thời khóa biểu tham chiếu nên không ngừng dùng được.", r.Message);
        Assert.True(await f.WithDbAsync(db => db.PeriodSlot.Where(p => p.PeriodSlotId == slotId).Select(p => p.IsActive).SingleAsync()));
    }

    [Fact]
    public async Task STR_21_Setting_the_current_year_leaves_exactly_one_current_year()
    {
        var a = await AdminAsync();
        var next = await f.WithDbAsync(async db =>
        {
            var y = new AcademicYear { Name = "Năm kế " + U(), StartDate = new DateOnly(2300, 9, 5), EndDate = new DateOnly(2301, 5, 31), IsCurrent = false };
            db.AcademicYear.Add(y);
            await db.SaveChangesAsync();
            return y.AcademicYearId;
        });
        try
        {
            f.Clock.Set(new DateTime(2027, 6, 1, 9, 0, 0));   // năm đang chạy đã kết thúc thì mới đổi được (STR-36)
            a = await f.LoginAsync(w.SchoolAdmin.Username);
            Assert.True((await a.PutAsync($"/api/sch/academic-years/{next}/current", new { })).Ok);
            var current = await f.WithDbAsync(db => db.AcademicYear.Where(y => y.IsCurrent).Select(y => y.AcademicYearId).ToListAsync());
            Assert.Equal([next], current);
            Assert.Equal(404, (await a.PutAsync("/api/sch/academic-years/987654/current", new { })).Status);
        }
        finally
        {
            await a.PutAsync($"/api/sch/academic-years/{w.YearId}/current", new { });
            f.Clock.Reset();
        }
        Assert.Equal([w.YearId], await f.WithDbAsync(db => db.AcademicYear.Where(y => y.IsCurrent).Select(y => y.AcademicYearId).ToListAsync()));
    }

    [Fact]
    public async Task STR_36_The_current_year_cannot_be_switched_while_it_is_running()
    {
        var a = await AdminAsync();
        var s = await w.NewScenarioAsync();
        await w.NewSessionAsync(s.ClassAId, s.SubjectId, s.Absent.PersonId, f.Clock.Today.AddDays(2), 1);
        var empty = await f.WithDbAsync(async db =>
        {
            var y = new AcademicYear { Name = "Năm trống " + U(), StartDate = new DateOnly(2340, 9, 5), EndDate = new DateOnly(2341, 5, 31), IsCurrent = false };
            db.AcademicYear.Add(y);
            await db.SaveChangesAsync();
            return y.AcademicYearId;
        });

        var refused = await a.PutAsync($"/api/sch/academic-years/{empty}/current", new { });

        Assert.Equal(400, refused.Status);
        Assert.Contains("đang diễn ra", refused.Message);
        Assert.True(await f.WithDbAsync(db => db.AcademicYear.Where(y => y.AcademicYearId == w.YearId).Select(y => y.IsCurrent).SingleAsync()));

        // Đặt nhầm một năm trống thì vẫn đổi lại được.
        await f.WithDbAsync(async db =>
        {
            foreach (var y in await db.AcademicYear.ToListAsync()) y.IsCurrent = y.AcademicYearId == empty;
            await db.SaveChangesAsync();
        });
        Assert.Equal(204, (await a.PutAsync($"/api/sch/academic-years/{w.YearId}/current", new { })).Status);
    }

    [Fact]
    public async Task STR_37_Semester_dates_cannot_leave_sessions_outside_the_semester()
    {
        var a = await AdminAsync();
        var s = await w.NewScenarioAsync();
        var (yearId, classId) = await f.WithDbAsync(async db =>
        {
            var y = new AcademicYear { Name = "Năm học kỳ " + U(), StartDate = new DateOnly(2350, 9, 5), EndDate = new DateOnly(2351, 5, 31), IsCurrent = false };
            db.AcademicYear.Add(y);
            await db.SaveChangesAsync();
            var c = new Class { CampusId = w.CampusBId, AcademicYearId = y.AcademicYearId, Name = "HK" + U(), GradeLevel = 6, IsActive = true, CreatedAt = f.Clock.Now };
            db.Class.Add(c);
            await db.SaveChangesAsync();
            return (y.AcademicYearId, c.ClassId);
        });
        object Semesters(string end1) => new
        {
            semester1 = new { startDate = "2350-09-05", endDate = end1 },
            semester2 = new { startDate = "2351-01-15", endDate = "2351-05-31" },
        };
        var url = $"/api/sch/academic-years/{yearId}/semesters";
        Assert.True((await a.PutAsync(url, Semesters("2350-12-31"))).Ok);
        var session = await w.NewSessionAsync(classId, s.SubjectId, s.Absent.PersonId, new DateOnly(2350, 11, 7), 1);

        var refused = await a.PutAsync(url, Semesters("2350-09-30"));
        Assert.Equal(400, refused.Status);
        Assert.Contains("còn 1 tiết học", refused.Message);
        Assert.True((await a.PutAsync(url, Semesters("2351-01-10"))).Ok);   // kéo dài thì được

        await f.WithDbAsync(async db => { (await db.TeachingSession.SingleAsync(x => x.SessionId == session)).Status = "Cancelled"; await db.SaveChangesAsync(); });
        Assert.True((await a.PutAsync(url, Semesters("2350-09-30"))).Ok);   // tiết đã hủy không còn giữ ngày
    }

    [Fact]
    public async Task STR_38_A_subject_taught_in_a_running_year_cannot_move_to_another_department()
    {
        var a = await AdminAsync();
        var s = await w.NewScenarioAsync();
        var created = await a.PostAsync("/api/sch/departments", new { name = "Tổ nhận " + U() });
        Assert.True(created.Ok, created.Raw);
        var target = created.Body!["departmentId"]!.GetValue<int>();
        var subject = await f.WithDbAsync(db => db.Subject.AsNoTracking().SingleAsync(x => x.SubjectId == s.SubjectId));
        object Body(int departmentId) => new { departmentId, name = subject.Name, abbreviation = subject.Abbreviation };
        var url = $"/api/sch/subjects/{s.SubjectId}";

        var session = await w.NewSessionAsync(s.ClassAId, s.SubjectId, s.Absent.PersonId, f.Clock.Today.AddDays(5), 1);
        var refused = await a.PutAsync(url, Body(target));
        Assert.Equal(400, refused.Status);
        Assert.Contains("chưa chuyển tổ được", refused.Message);
        Assert.Equal(204, (await a.PutAsync(url, Body(subject.DepartmentId))).Status);   // giữ nguyên tổ thì vẫn sửa được

        await f.WithDbAsync(async db => { db.TeachingSession.Remove(await db.TeachingSession.SingleAsync(x => x.SessionId == session)); await db.SaveChangesAsync(); });
        if (!await f.WithDbAsync(db => db.TeachingSession.AnyAsync(x => x.SubjectId == s.SubjectId)))
            Assert.Equal(204, (await a.PutAsync(url, Body(target))).Status);
    }

    [Fact]
    public async Task STR_39_Changing_a_period_slot_keeps_the_times_of_sessions_already_taught()
    {
        var a = await AdminAsync();
        var s = await w.NewScenarioAsync();
        var past = await w.NewSessionAsync(s.ClassAId, s.SubjectId, s.Absent.PersonId, f.Clock.Today.AddDays(-7), 1);
        var next = await w.NewSessionAsync(s.ClassAId, s.SubjectId, s.Absent.PersonId, f.Clock.Today.AddDays(7), 1);
        var slot = await f.WithDbAsync(db => db.PeriodSlot.AsNoTracking().SingleAsync(p => p.SessionOfDay == "Morning" && p.PeriodNo == 1));
        Assert.Equal((slot.StartTime, slot.EndTime), await Times(past));   // tiết mới lấy giờ của khung
        var shorter = slot.EndTime.AddMinutes(-5);
        var url = $"/api/sch/period-slots/{slot.PeriodSlotId}";
        try
        {
            var r = await a.PutAsync(url, new { startTime = slot.StartTime, endTime = shorter });
            Assert.True(r.Ok, r.Raw);
            Assert.Equal((slot.StartTime, slot.EndTime), await Times(past));
            Assert.Equal((slot.StartTime, shorter), await Times(next));
        }
        finally { await a.PutAsync(url, new { startTime = slot.StartTime, endTime = slot.EndTime }); }

        async Task<(TimeOnly, TimeOnly)> Times(long id)
        {
            var x = await f.WithDbAsync(db => db.TeachingSession.AsNoTracking().SingleAsync(y => y.SessionId == id));
            return (x.StartTime, x.EndTime);
        }
    }

    [Fact]
    public async Task STR_22_Delete_academic_year_guards()
    {
        var a = await AdminAsync();
        var (used, empty) = await f.WithDbAsync(async db =>
        {
            var u = new AcademicYear { Name = "Năm đã dùng " + U(), StartDate = new DateOnly(2310, 9, 5), EndDate = new DateOnly(2311, 5, 31), IsCurrent = false };
            var e = new AcademicYear { Name = "Năm trống " + U(), StartDate = new DateOnly(2320, 9, 5), EndDate = new DateOnly(2321, 5, 31), IsCurrent = false };
            db.AcademicYear.AddRange(u, e);
            await db.SaveChangesAsync();
            db.Class.Add(new Class { CampusId = w.CampusAId, AcademicYearId = u.AcademicYearId, Name = "L" + U(), GradeLevel = 6, IsActive = true, CreatedAt = f.Clock.Now });
            await db.SaveChangesAsync();
            return (u.AcademicYearId, e.AcademicYearId);
        });
        var cur = await a.DeleteAsync($"/api/sch/academic-years/{w.YearId}");
        Assert.Equal(400, cur.Status);
        Assert.EndsWith("đang là năm học hiện hành. Đặt năm học khác làm hiện hành trước rồi mới xóa.", cur.Message);
        var u1 = await a.DeleteAsync($"/api/sch/academic-years/{used}");
        Assert.Equal(400, u1.Status);
        Assert.Contains("đã có 1 lớp nên không xóa được.", u1.Message);
        Assert.True((await a.DeleteAsync($"/api/sch/academic-years/{empty}")).Ok);
        Assert.False(await f.WithDbAsync(db => db.AcademicYear.AnyAsync(y => y.AcademicYearId == empty)));
        Assert.Equal(404, (await a.DeleteAsync($"/api/sch/academic-years/{empty}")).Status);
    }

    [Fact]
    public async Task STR_18_Changing_slot_times_changes_when_a_session_gets_locked()
    {
        var a = await AdminAsync();
        var s = await w.NewScenarioAsync();
        var slot = await f.WithDbAsync(db => db.PeriodSlot.Where(p => p.SessionOfDay == "Morning" && p.PeriodNo == 1).Select(p => new { p.PeriodSlotId, p.StartTime, p.EndTime }).SingleAsync());
        var sid = await w.NewSessionAsync(s.ClassAId, s.SubjectId, s.Absent.PersonId, f.Clock.Today, 1);
        var vice = await f.LoginAsync(w.ViceA.Username);
        var body = new { teacherId = s.Sub.PersonId };
        try
        {
            f.Clock.Set(f.Clock.Today.ToDateTime(new TimeOnly(7, 47)));
            var locked = await vice.PutAsync($"/api/scd/adjust/sessions/{sid}/teacher", body);   // 07:47 > 07:45: tiết đã kết thúc
            Assert.Equal(400, locked.Status);
            // kéo dài giờ kết thúc tới 07:49 (tiết 2 bắt đầu 07:50 nên không thể dài hơn)
            Assert.True((await a.PutAsync($"/api/sch/period-slots/{slot.PeriodSlotId}", new { startTime = "07:00", endTime = "07:49" })).Ok);
            f.Clock.Set(f.Clock.Today.ToDateTime(new TimeOnly(7, 47)));
            var ok = await vice.PutAsync($"/api/scd/adjust/sessions/{sid}/teacher", body);
            Assert.True(ok.Ok, ok.Raw);
            var tooLong = await a.PutAsync($"/api/sch/period-slots/{slot.PeriodSlotId}", new { startTime = "07:00", endTime = "08:00" });
            Assert.Equal(400, tooLong.Status);   // chồng với tiết 2
        }
        finally
        {
            f.Clock.Reset();
            await a.PutAsync($"/api/sch/period-slots/{slot.PeriodSlotId}", new { startTime = slot.StartTime.ToString("HH:mm"), endTime = slot.EndTime.ToString("HH:mm") });
        }
    }
}
