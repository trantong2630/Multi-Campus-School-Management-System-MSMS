using MSMS.Api.Data.Entities;
using MSMS.Tests.Integration.Infrastructure;

namespace MSMS.Tests.Integration.Modules.Sch;

/// <summary>SCH-05, SCH-06: xác nhận phương án chia lớp (ENR-32) và kết chuyển cho học sinh tốt nghiệp (ENR-33).</summary>
[Collection("api")]
public class PlacementApplyTests(ApiFactory f)
{
    private World w => f.World;

    [Fact]
    public async Task ENR_32_The_confirmed_placement_plan_enrolls_the_waiting_pupils()
    {
        await w.EnsureAsync();
        f.Clock.Reset();
        var cls = await w.NewClassAsync(w.CampusAId, "AP" + World.Uniq(), 7);
        var pupils = new List<Who>();
        for (var i = 0; i < 2; i++) pupils.Add(await w.NewAccountAsync($"HS chia lớp {i} " + World.Uniq(), "Student", "Student", "Active"));
        var ids = pupils.Select(p => p.PersonId).ToList();
        await f.WithDbAsync(async db =>
        {
            foreach (var p in await db.StudentProfile.Where(p => ids.Contains(p.StudentId)).ToListAsync()) { p.PendingGradeLevel = 7; p.PendingCampusId = w.CampusAId; }
            await db.SaveChangesAsync();
        });
        var body = new { items = ids.Select(id => new { studentId = id, classId = cls }).ToArray(), startDate = World.Iso(f.Clock.Today) };

        Assert.Equal(403, (await (await f.LoginAsync(w.Office.Username)).PostAsync("/api/sch/enrollments/apply-plan", body)).Status);
        var r = await (await f.LoginAsync(w.ViceA.Username)).PostAsync("/api/sch/enrollments/apply-plan", body);
        Assert.True(r.Status == 200, r.Raw);
        Assert.Equal(2, int.Parse(r.Raw.Trim()));
        Assert.Equal(2, await f.WithDbAsync(db => db.Enrollment.CountAsync(e => e.ClassId == cls && ids.Contains(e.StudentId))));
    }

    [Fact]
    public async Task ENR_33_Rollover_graduates_the_final_grade_pupils()
    {
        await w.EnsureAsync();
        f.Clock.Reset();
        var (fromY, classId) = await f.WithDbAsync(async db =>
        {
            var a = new AcademicYear { Name = "2501-2502", StartDate = new DateOnly(2501, 9, 5), EndDate = new DateOnly(2502, 5, 31), IsCurrent = false };
            var b = new AcademicYear { Name = "2502-2503", StartDate = new DateOnly(2502, 9, 5), EndDate = new DateOnly(2503, 5, 31), IsCurrent = false };
            db.AcademicYear.AddRange(a, b);
            await db.SaveChangesAsync();
            var c = new Class { CampusId = w.CampusAId, AcademicYearId = a.AcademicYearId, Name = "9G1", GradeLevel = 9, IsActive = true, CreatedAt = f.Clock.Now };
            db.Class.Add(c);
            await db.SaveChangesAsync();
            return (a.AcademicYearId, c.ClassId);
        });
        var (pupil, _) = await w.NewStudentAsync(classId, "HS tốt nghiệp " + World.Uniq(), new DateOnly(2501, 9, 5));
        await f.WithDbAsync(async db =>
        {
            db.YearResult.Add(new YearResult { StudentId = pupil.PersonId, AcademicYearId = fromY, ClassId = classId, AcademicLevel = "Pass", Conduct = "Good", Outcome = "Graduated", CreatedAt = f.Clock.Now });
            (await db.AcademicYear.SingleAsync(y => y.AcademicYearId == fromY)).ResultsApprovedAt = f.Clock.Now;
            await db.SaveChangesAsync();
        });

        var r = await (await f.LoginAsync(w.Office.Username)).PostAsync("/api/sch/rollover/move", new { pairs = new[] { new { sourceClassId = classId, targetClassId = (int?)null } } });
        Assert.True(r.Status == 200, r.Raw);
        Assert.Equal(1, r.Body!["graduated"]!.GetValue<int>());
        Assert.Equal("Graduated", await f.WithDbAsync(db => db.StudentProfile.Where(p => p.StudentId == pupil.PersonId).Select(p => p.Status).SingleAsync()));
    }
}
