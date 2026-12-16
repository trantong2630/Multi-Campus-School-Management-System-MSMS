using MSMS.Api.Data.Entities;
using MSMS.Tests.Integration.Infrastructure;

namespace MSMS.Tests.Integration.Modules.Sch;

/// <summary>SCH/PPL: các chặn giữ dữ liệu không mâu thuẫn khi chuyển lớp, rời lớp, đổi tổ, ngừng phân hiệu, bỏ viết tắt.</summary>
[Collection("api")]
public class SchPplGuardTests(ApiFactory f)
{
    private World w => f.World;
    private async Task<ApiClient> AdminAsync() { await w.EnsureAsync(); f.Clock.Reset(); return await f.LoginAsync(w.SchoolAdmin.Username); }
    private static string U() => World.Uniq();

    private Task<int> NewCampusAsync(bool active) => f.WithDbAsync(async db =>
    {
        var u = U();
        var c = new Campus { Code = "G" + u, Name = "Phân hiệu chặn " + u, IsActive = active, CreatedAt = f.Clock.Now };
        db.Campus.Add(c);
        await db.SaveChangesAsync();
        return c.CampusId;
    });

    [Fact]
    public async Task GRD_01_Transfer_cannot_start_on_or_before_a_day_already_taken_in_the_old_class()
    {
        await w.EnsureAsync();
        f.Clock.Reset();
        var s = await w.NewScenarioAsync();
        var target = await w.NewClassAsync(w.CampusAId, "CD" + U(), 6);
        var (pupil, enr) = await w.NewStudentAsync(s.ClassAId, "HS đã điểm danh " + U());
        var day = f.Clock.Today.AddDays(-2);
        var session = await w.NewSessionAsync(s.ClassAId, s.SubjectId, s.Absent.PersonId, day, 1);
        await f.WithDbAsync(async db =>
        {
            db.AttendanceRecord.Add(new AttendanceRecord { SessionId = session, StudentId = pupil.PersonId, Status = "Present", RecordedByPersonId = s.Absent.PersonId, RecordedAt = f.Clock.Now });
            await db.SaveChangesAsync();
        });
        var vice = await f.LoginAsync(w.ViceA.Username);

        var single = await vice.PostAsync($"/api/sch/enrollments/{enr}/transfer", new { toClassId = target, effectiveDate = World.Iso(day) });
        Assert.Equal(400, single.Status);
        Assert.Contains($"đến ngày {day:dd/MM/yyyy}", single.Message);
        var bulk = await vice.PostAsync("/api/sch/enrollments/transfer-bulk", new { enrollmentIds = new[] { enr }, toClassId = target, effectiveDate = World.Iso(day) });
        Assert.Equal(400, bulk.Status);

        Assert.Equal(204, (await vice.PostAsync($"/api/sch/enrollments/{enr}/transfer", new { toClassId = target, effectiveDate = World.Iso(day.AddDays(1)) })).Status);
    }

    [Fact]
    public async Task GRD_02_A_department_head_cannot_be_moved_and_a_scheduled_teacher_keeps_an_abbreviation()
    {
        var a = await AdminAsync();
        var s = await w.NewScenarioAsync();
        var other = await w.NewScenarioAsync();
        object Body(Who who, int? departmentId, string? abbr) => new
        {
            fullName = who.FullName, dateOfBirth = "1985-05-05", gender = "Male", primaryCampusId = w.CampusAId,
            departmentId, teacherAbbr = abbr, position = "Teacher", hireDate = "2015-09-01",
        };
        Task<string?> AbbrOf(Who who) => f.WithDbAsync(db => db.StaffProfile.Where(p => p.StaffId == who.PersonId).Select(p => p.TeacherAbbr).SingleAsync());

        var moved = await a.PutAsync($"/api/ppl/staff/{s.Head.PersonId}", Body(s.Head, other.DepartmentId, await AbbrOf(s.Head)));
        Assert.Equal(400, moved.Status);
        Assert.StartsWith("Đang là tổ trưởng", moved.Message);

        await w.NewSessionAsync(s.ClassAId, s.SubjectId, s.Absent.PersonId, w.NextMonday(), 1);
        var removed = await a.PutAsync($"/api/ppl/staff/{s.Absent.PersonId}", Body(s.Absent, s.DepartmentId, null));
        Assert.Equal(400, removed.Status);
        Assert.StartsWith("Giáo viên đang có trong thời khóa biểu", removed.Message);
        // Đổi sang viết tắt khác vẫn được; giáo viên không có tiết thì bỏ được viết tắt và đổi tổ được.
        var renamed = await a.PutAsync($"/api/ppl/staff/{s.Absent.PersonId}", Body(s.Absent, s.DepartmentId, "Z" + U()));
        Assert.True(renamed.Ok, renamed.Message);
        var free = await a.PutAsync($"/api/ppl/staff/{s.Sub.PersonId}", Body(s.Sub, other.DepartmentId, null));
        Assert.True(free.Ok, free.Message);
    }

    [Fact]
    public async Task GRD_03_Homeroom_end_date_stays_inside_the_academic_year()
    {
        await w.EnsureAsync();
        f.Clock.Reset();
        var s = await w.NewScenarioAsync();
        var (record, yearEnd) = await f.WithDbAsync(async db =>
        {
            var h = new HomeroomAssignment { ClassId = s.ClassAId, StaffId = s.Sub.PersonId, StartDate = new DateOnly(2026, 9, 5), CreatedAt = f.Clock.Now };
            db.HomeroomAssignment.Add(h);
            await db.SaveChangesAsync();
            return (h.Id, await db.AcademicYear.Where(y => y.AcademicYearId == w.YearId).Select(y => y.EndDate).SingleAsync());
        });
        var principal = await f.LoginAsync(w.Principal.Username);
        var late = await principal.PostAsync("/api/ppl/responsibilities/end", new { kind = "homeroom", recordId = record, endDate = World.Iso(yearEnd.AddDays(1)) });
        Assert.Equal(400, late.Status);
        Assert.StartsWith($"Năm học kết thúc ngày {yearEnd:dd/MM/yyyy}", late.Message);
        var onTime = await principal.PostAsync("/api/ppl/responsibilities/end", new { kind = "homeroom", recordId = record, endDate = World.Iso(yearEnd) });
        Assert.True(onTime.Ok, onTime.Message);
    }

    [Fact]
    public async Task GRD_04_An_inactive_campus_keeps_its_classes_off_and_waiting_pupils_block_deactivation()
    {
        var a = await AdminAsync();
        var closed = await NewCampusAsync(active: false);
        var cls = await w.NewClassAsync(closed, "NG" + U(), 6);
        await f.WithDbAsync(async db => { (await db.Class.SingleAsync(c => c.ClassId == cls)).IsActive = false; await db.SaveChangesAsync(); });
        var reopen = await a.PutAsync($"/api/sch/classes/{cls}/active", new { isActive = true });
        Assert.Equal(400, reopen.Status);
        Assert.Equal("Phân hiệu của lớp đã ngừng hoạt động. Bật lại phân hiệu trước.", reopen.Message);

        var campus = await NewCampusAsync(active: true);
        var pupil = await w.NewAccountAsync("HS chờ xếp " + U(), "Student", "Student", "Active");
        await f.WithDbAsync(async db =>
        {
            var p = await db.StudentProfile.SingleAsync(x => x.StudentId == pupil.PersonId);
            p.PendingCampusId = campus;
            p.PendingGradeLevel = 6;
            await db.SaveChangesAsync();
        });
        var blocked = await a.PutAsync($"/api/sch/campuses/{campus}/active", new { isActive = false });
        Assert.Equal(400, blocked.Status);
        Assert.StartsWith("Còn 1 học sinh chờ xếp lớp", blocked.Message);
        await f.WithDbAsync(async db => { (await db.StudentProfile.SingleAsync(x => x.StudentId == pupil.PersonId)).PendingCampusId = w.CampusAId; await db.SaveChangesAsync(); });
        var done = await a.PutAsync($"/api/sch/campuses/{campus}/active", new { isActive = false });
        Assert.True(done.Ok, done.Message);
    }

    [Fact]
    public async Task GRD_05_Leaving_a_class_for_transfer_puts_the_pupil_on_the_waiting_list()
    {
        await w.EnsureAsync();
        f.Clock.Reset();
        var s = await w.NewScenarioAsync();
        var (pupil, enr) = await w.NewStudentAsync(s.ClassAId, "HS rời lớp chờ " + U());
        var vice = await f.LoginAsync(w.ViceA.Username);
        Assert.Equal(204, (await vice.PostAsync($"/api/sch/enrollments/{enr}/close", new { reason = "ClassTransfer" })).Status);
        var pending = await f.WithDbAsync(db => db.StudentProfile.Where(p => p.StudentId == pupil.PersonId).Select(p => new { p.PendingGradeLevel, p.PendingCampusId }).SingleAsync());
        Assert.Equal((byte)6, pending.PendingGradeLevel);
        Assert.Equal(w.CampusAId, pending.PendingCampusId);
    }

    [Fact]
    public async Task GRD_06_A_class_cannot_be_created_in_a_finished_academic_year()
    {
        var a = await AdminAsync();
        var taken = await f.WithDbAsync(db => db.AcademicYear.Select(y => y.StartDate.Year).ToListAsync());
        var by = Enumerable.Range(0, 400).Select(i => 1100 + i * 2).First(y => !taken.Any(t => Math.Abs(t - y) <= 1));
        var yearId = await f.WithDbAsync(async db =>
        {
            var y = new AcademicYear { Name = $"{by}-{by + 1}", StartDate = new DateOnly(by, 9, 5), EndDate = new DateOnly(by + 1, 5, 31), IsCurrent = false };
            db.AcademicYear.Add(y);
            await db.SaveChangesAsync();
            return y.AcademicYearId;
        });
        var res = await a.PostAsync("/api/sch/classes", new { campusId = w.CampusAId, academicYearId = yearId, name = "CU" + U(), gradeLevel = 6 });
        Assert.Equal(400, res.Status);
        Assert.Equal($"Năm học {by}-{by + 1} đã kết thúc. Chọn năm khác.", res.Message);
    }

    /// <summary>Năm học tương lai còn trống (không trùng tên, không chồng khoảng) kèm một lớp khối cho trước.</summary>
    private async Task<(int YearId, DateOnly Start, DateOnly End)> FutureYearAsync()
    {
        var taken = await f.WithDbAsync(db => db.AcademicYear.Select(y => y.StartDate.Year).ToListAsync());
        var by = Enumerable.Range(0, 400).Select(i => 4000 + i * 3).First(y => !taken.Any(t => Math.Abs(t - y) <= 2));
        return await f.WithDbAsync(async db =>
        {
            var y = new AcademicYear { Name = $"{by}-{by + 1}", StartDate = new DateOnly(by, 9, 5), EndDate = new DateOnly(by + 1, 5, 31), IsCurrent = false };
            db.AcademicYear.Add(y);
            await db.SaveChangesAsync();
            return (y.AcademicYearId, y.StartDate, y.EndDate);
        });
    }

    private Task<int> ClassInAsync(int yearId, byte grade) => f.WithDbAsync(async db =>
    {
        var c = new Class { CampusId = w.CampusAId, AcademicYearId = yearId, Name = "TL" + U(), GradeLevel = grade, IsActive = true, CreatedAt = f.Clock.Now };
        db.Class.Add(c);
        await db.SaveChangesAsync();
        return c.ClassId;
    });

    private Task<List<Enrollment>> EnrollmentsOf(int studentId) =>
        f.WithDbAsync(db => db.Enrollment.AsNoTracking().Where(e => e.StudentId == studentId).OrderBy(e => e.StartDate).ToListAsync());

    [Fact]
    public async Task GRD_07_A_pupil_without_a_class_or_with_a_scheduled_move_can_leave_the_school()
    {
        await w.EnsureAsync();
        f.Clock.Reset();
        var s = await w.NewScenarioAsync();
        var other = await w.NewClassAsync(w.CampusAId, "RT" + U(), 6);
        var (left, leftEnr) = await w.NewStudentAsync(s.ClassAId, "HS rời lớp rồi chuyển trường " + U());
        var (moving, movingEnr) = await w.NewStudentAsync(s.ClassAId, "HS hẹn chuyển lớp " + U());
        var waiting = await w.NewAccountAsync("HS chờ chuyển trường " + U(), "Student", "Student", "Active");
        await f.WithDbAsync(async db =>
        {
            var p = await db.StudentProfile.SingleAsync(x => x.StudentId == waiting.PersonId);
            p.PendingCampusId = w.CampusAId;
            p.PendingGradeLevel = 6;
            await db.SaveChangesAsync();
        });
        var vice = await f.LoginAsync(w.ViceA.Username);
        Assert.Equal(204, (await vice.PostAsync($"/api/sch/enrollments/{leftEnr}/close", new { reason = "ClassTransfer" })).Status);
        Assert.Equal(204, (await vice.PostAsync($"/api/sch/enrollments/{movingEnr}/transfer", new { toClassId = other, effectiveDate = World.Iso(f.Clock.Today.AddDays(20)) })).Status);

        var office = await f.LoginAsync(w.Office.Username);
        var ids = new[] { left.PersonId, moving.PersonId, waiting.PersonId };
        var res = await office.PostAsync("/api/ppl/students/leave", new { studentIds = ids, reason = "SchoolTransfer" });
        Assert.True(res.Ok, res.Message);
        foreach (var id in ids)
        {
            var p = await f.WithDbAsync(db => db.StudentProfile.AsNoTracking().SingleAsync(x => x.StudentId == id));
            Assert.Equal("Transferred", p.Status);
            Assert.Null(p.PendingGradeLevel);
            Assert.Equal("Locked", await f.WithDbAsync(db => db.Account.Where(a => a.PersonId == id).Select(a => a.Status).SingleAsync()));
            Assert.DoesNotContain(await EnrollmentsOf(id), e => e.StartDate > f.Clock.Today || e.EndDate == null || e.EndDate > f.Clock.Today);
        }
    }

    [Fact]
    public async Task GRD_08_A_responsibility_cannot_be_extended_over_the_scheduled_successor_or_revived()
    {
        await w.EnsureAsync();
        f.Clock.Reset();
        var s = await w.NewScenarioAsync();
        var record = await f.WithDbAsync(db => db.DepartmentHead.Where(h => h.DepartmentId == s.DepartmentId).Select(h => h.Id).SingleAsync());
        var principal = await f.LoginAsync(w.Principal.Username);
        Task<ApiResult> End(int days) => principal.PostAsync("/api/ppl/responsibilities/end",
            new { kind = "department", recordId = record, endDate = World.Iso(f.Clock.Today.AddDays(days)) });

        Assert.True((await End(10)).Ok);
        var next = await principal.PostAsync("/api/ppl/responsibilities/assign",
            new { kind = "department", targetId = s.DepartmentId, staffId = s.Absent.PersonId, startDate = World.Iso(f.Clock.Today.AddDays(11)) });
        Assert.True(next.Ok, next.Message);
        var over = await End(60);
        Assert.Equal(400, over.Status);
        Assert.StartsWith($"Đã hẹn {s.Absent.FullName} nhận từ", over.Message);
        Assert.True((await End(11)).Ok);   // đúng ngày người mới nhận thì không chồng, không hở ngày nào
        Assert.True((await End(0)).Ok);
        var revive = await End(5);
        Assert.Equal(400, revive.Status);
        Assert.Equal("Trách nhiệm này đã kết thúc từ trước.", revive.Message);
    }

    [Fact]
    public async Task GRD_09_Moving_the_opening_day_of_a_coming_year_takes_its_enrollments_along()
    {
        var a = await AdminAsync();
        var (yearId, start, end) = await FutureYearAsync();
        var cls = await ClassInAsync(yearId, 7);
        var (onTime, _) = await w.NewStudentAsync(cls, "HS khai giảng " + U(), start);
        var (late, _) = await w.NewStudentAsync(cls, "HS vào muộn " + U(), start.AddDays(3));
        var name = await f.WithDbAsync(db => db.AcademicYear.Where(y => y.AcademicYearId == yearId).Select(y => y.Name).SingleAsync());
        Task<ApiResult> Move(DateOnly to) => a.PutAsync($"/api/sch/academic-years/{yearId}", new { name, startDate = World.Iso(to), endDate = World.Iso(end) });

        Assert.Equal(204, (await Move(start.AddDays(-4))).Status);
        Assert.Equal(start.AddDays(-4), (await EnrollmentsOf(onTime.PersonId)).Single().StartDate);
        Assert.Equal(start.AddDays(3), (await EnrollmentsOf(late.PersonId)).Single().StartDate);
        Assert.Equal(204, (await Move(start.AddDays(5))).Status);
        Assert.Equal(start.AddDays(5), (await EnrollmentsOf(onTime.PersonId)).Single().StartDate);
        Assert.Equal(start.AddDays(5), (await EnrollmentsOf(late.PersonId)).Single().StartDate);
    }

    [Fact]
    public async Task GRD_10_Leaving_a_class_that_has_not_started_cancels_it_and_rollover_leaves_that_pupil_alone()
    {
        await w.EnsureAsync();
        f.Clock.Reset();
        var s = await w.NewScenarioAsync();
        var other = await w.NewClassAsync(w.CampusAId, "HC" + U(), 6);
        var (pupil, enr) = await w.NewStudentAsync(s.ClassAId, "HS hủy lịch chuyển " + U());
        var vice = await f.LoginAsync(w.ViceA.Username);
        Task<ApiResult> Cancel(int id) => vice.PostAsync($"/api/sch/enrollments/{id}/close", new { reason = "ClassTransfer" });

        // Hủy lịch chuyển lớp: về lại lớp cũ, không vào danh sách chờ.
        Assert.Equal(204, (await vice.PostAsync($"/api/sch/enrollments/{enr}/transfer", new { toClassId = other, effectiveDate = World.Iso(f.Clock.Today.AddDays(20)) })).Status);
        var scheduled = (await EnrollmentsOf(pupil.PersonId)).Last();
        Assert.Equal(204, (await Cancel(scheduled.EnrollmentId)).Status);
        var kept = Assert.Single(await EnrollmentsOf(pupil.PersonId));
        Assert.Null(kept.EndDate);
        Assert.Null(kept.Reason);

        // Hủy lớp năm sau sau khi kết chuyển: vào danh sách chờ, bấm kết chuyển lại không đưa em về lớp cũ.
        var (fromY, _, _) = await FutureYearAsync();
        var (toY, toStart, _) = await FutureYearAsync();
        var source = await ClassInAsync(fromY, 6);
        var target = await ClassInAsync(toY, 7);
        var (up, _) = await w.NewStudentAsync(source, "HS lên lớp " + U(), await f.WithDbAsync(db => db.AcademicYear.Where(y => y.AcademicYearId == fromY).Select(y => y.StartDate).SingleAsync()));
        await f.WithDbAsync(async db =>
        {
            db.YearResult.Add(new YearResult { StudentId = up.PersonId, AcademicYearId = fromY, ClassId = source, AcademicLevel = "Pass", Conduct = "Good", Outcome = "Promoted", CreatedAt = f.Clock.Now });
            (await db.AcademicYear.SingleAsync(y => y.AcademicYearId == fromY)).ResultsApprovedAt = f.Clock.Now;
            await db.SaveChangesAsync();
        });
        var office = await f.LoginAsync(w.Office.Username);
        var move = new { pairs = new[] { new { sourceClassId = source, targetClassId = target } } };
        var first = await office.PostAsync("/api/sch/rollover/move", move);
        Assert.True(first.Ok, first.Message);
        var next = (await EnrollmentsOf(up.PersonId)).Last();
        Assert.Equal(toStart, next.StartDate);
        Assert.Equal(204, (await Cancel(next.EnrollmentId)).Status);
        Assert.Single(await EnrollmentsOf(up.PersonId));
        var pending = await f.WithDbAsync(db => db.StudentProfile.AsNoTracking().SingleAsync(x => x.StudentId == up.PersonId));
        Assert.Equal((byte)7, pending.PendingGradeLevel);
        var again = await office.PostAsync("/api/sch/rollover/move", move);
        Assert.Equal(400, again.Status);
        Assert.EndsWith("đã kết chuyển.", again.Message);
        Assert.Single(await EnrollmentsOf(up.PersonId));
    }

    [Fact]
    public async Task GRD_11_A_waiting_pupil_only_joins_a_class_of_the_grade_they_wait_for()
    {
        await w.EnsureAsync();
        f.Clock.Reset();
        var six = await w.NewClassAsync(w.CampusAId, "K6" + U(), 6);
        var seven = await w.NewClassAsync(w.CampusAId, "K7" + U(), 7);
        var pupil = await w.NewAccountAsync("HS chờ khối sáu " + U(), "Student", "Student", "Active");
        await f.WithDbAsync(async db =>
        {
            var p = await db.StudentProfile.SingleAsync(x => x.StudentId == pupil.PersonId);
            p.PendingCampusId = w.CampusAId;
            p.PendingGradeLevel = 6;
            await db.SaveChangesAsync();
        });
        var vice = await f.LoginAsync(w.ViceA.Username);
        var start = World.Iso(f.Clock.Today);
        var expected = $"{pupil.FullName} đang chờ xếp lớp khối 6 nên không xếp vào lớp";

        foreach (var res in new[]
                 {
                     await vice.PostAsync($"/api/sch/classes/{seven}/enrollments", new { studentId = pupil.PersonId, startDate = start }),
                     await vice.PostAsync($"/api/sch/classes/{seven}/enrollments/bulk", new { studentIds = new[] { pupil.PersonId }, startDate = start }),
                     await vice.PostAsync("/api/sch/enrollments/apply-plan", new { items = new[] { new { studentId = pupil.PersonId, classId = seven } }, startDate = start }),
                 })
        {
            Assert.Equal(400, res.Status);
            Assert.StartsWith(expected, res.Message);
        }
        Assert.Empty(await EnrollmentsOf(pupil.PersonId));
        Assert.Equal(204, (await vice.PostAsync($"/api/sch/classes/{six}/enrollments", new { studentId = pupil.PersonId, startDate = start })).Status);
    }
}
