using MSMS.Api.Common.Rules;
using MSMS.Api.Data.Entities;
using MSMS.Tests.Integration.Infrastructure;

namespace MSMS.Tests.Integration.Modules.Sch;

/// <summary>SCH-05, tab Chia lớp đầu năm: bảng chia lớp, số em chờ và chia tự động không được bỏ sót em nào khi danh sách chờ rất dài.</summary>
[Collection("api")]
public class PlacementBoardTests(ApiFactory f)
{
    private World w => f.World;

    [Fact]
    public async Task ENR_30_Board_counts_and_auto_plan_include_every_waiting_pupil_beyond_500()
    {
        await w.EnsureAsync();
        f.Clock.Reset();
        const byte grade = 9;
        const int many = 520;
        var cls1 = await w.NewClassAsync(w.CampusAId, "CL" + World.Uniq(), grade);
        var cls2 = await w.NewClassAsync(w.CampusAId, "CL" + World.Uniq(), grade);
        var ids = await f.WithDbAsync(async db =>
        {
            var pupils = Enumerable.Range(0, many).Select(i => new StudentProfile
            {
                Student = new Person
                {
                    PersonType = "Student", PersonCode = "HS7" + World.Uniq(), FullName = $"Chờ chia {i:000}", DateOfBirth = new DateOnly(2012, 1, 1),
                    Gender = i % 2 == 0 ? "Male" : "Female", CreatedAt = f.Clock.Now,
                },
                Status = "Studying", PendingGradeLevel = grade, PendingCampusId = w.CampusAId, EntranceScore = i % 31,
            }).ToList();
            db.StudentProfile.AddRange(pupils);
            await db.SaveChangesAsync();
            return pupils.Select(p => p.StudentId).ToHashSet();
        });

        var vice = await f.LoginAsync(w.ViceA.Username);
        var board = await vice.GetAsync($"/api/sch/enrollments/placement-board?yearId={w.YearId}&campusId={w.CampusAId}&gradeLevel={grade}");
        Assert.Equal(200, board.Status);
        var waiting = board.Body!["waiting"]!.AsArray().Select(x => x!["studentId"]!.GetValue<int>()).ToHashSet();
        Assert.Subset(waiting, ids);   // đủ cả 520 em, không bị cắt ở 500
        Assert.Contains(board.Body!["classes"]!.AsArray(), c => c!["classId"]!.GetValue<int>() == cls1);

        var counts = await vice.GetAsync($"/api/sch/enrollments/waiting-counts?yearId={w.YearId}");
        Assert.Equal(200, counts.Status);
        var mine = counts.Body!.AsArray().Single(x => x!["campusId"]!.GetValue<int>() == w.CampusAId && x!["gradeLevel"]!.GetValue<int>() == grade);
        Assert.True(mine!["count"]!.GetValue<int>() >= many);

        var plan = await vice.PostAsync("/api/sch/enrollments/auto-plan",
            new { yearId = w.YearId, campusId = w.CampusAId, gradeLevel = grade, classIds = new[] { cls1, cls2 }, balanceScore = true, balanceGender = false });
        Assert.Equal(200, plan.Status);
        var added = plan.Body!.AsArray().SelectMany(c => c!["added"]!.AsArray().Select(x => x!["studentId"]!.GetValue<int>())).ToHashSet();
        Assert.Subset(added, ids);   // chia tự động cũng chia đủ
        var sizes = plan.Body!.AsArray().Select(c => c!["added"]!.AsArray().Count).ToList();
        Assert.True(Math.Abs(sizes[0] - sizes[1]) <= 1);
    }

    [Fact]
    public async Task ENR_31_Board_marks_pupils_whose_latest_year_result_is_retained()
    {
        await w.EnsureAsync();
        f.Clock.Reset();
        const byte grade = 8;
        var cls = await w.NewClassAsync(w.CampusAId, "CL" + World.Uniq(), grade);
        var (retained, fresh) = await f.WithDbAsync(async db =>
        {
            StudentProfile Pupil(string name) => new()
            {
                Student = new Person
                {
                    PersonType = "Student", PersonCode = "HS7" + World.Uniq(), FullName = name, DateOfBirth = new DateOnly(2013, 1, 1),
                    Gender = "Male", CreatedAt = f.Clock.Now,
                },
                Status = "Studying", PendingGradeLevel = grade, PendingCampusId = w.CampusAId,
            };
            var (a, b) = (Pupil("Ở lại " + World.Uniq()), Pupil("Mới " + World.Uniq()));
            db.StudentProfile.AddRange(a, b);
            await db.SaveChangesAsync();
            db.YearResult.Add(new YearResult
            {
                StudentId = a.StudentId, AcademicYearId = w.YearId, ClassId = cls, AcademicLevel = Grading.Fail, Conduct = Grading.Pass,
                Outcome = Grading.Retained, CreatedAt = f.Clock.Now,
            });
            await db.SaveChangesAsync();
            return (a.StudentId, b.StudentId);
        });

        var vice = await f.LoginAsync(w.ViceA.Username);
        var board = await vice.GetAsync($"/api/sch/enrollments/placement-board?yearId={w.YearId}&campusId={w.CampusAId}&gradeLevel={grade}");
        Assert.Equal(200, board.Status);
        bool Flag(int id) => board.Body!["waiting"]!.AsArray().Single(x => x!["studentId"]!.GetValue<int>() == id)!["retained"]!.GetValue<bool>();
        Assert.True(Flag(retained));
        Assert.False(Flag(fresh));
    }
}
