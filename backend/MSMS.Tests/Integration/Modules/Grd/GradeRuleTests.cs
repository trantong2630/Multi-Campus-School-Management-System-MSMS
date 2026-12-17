using Microsoft.EntityFrameworkCore;
using MSMS.Tests.Integration.Infrastructure;

namespace MSMS.Tests.Integration.Modules.Grd;

/// <summary>Hủy duyệt kết quả (GRD-04), mở lại sổ (GRD-07), phạm vi đọc kết quả (GRD-08) và biên điểm 0 đến 10 (GRD-09).</summary>
public partial class GradeFlowTests
{
    private static object OneScore(Ctx c, int semesterId, decimal value) => new
    {
        classId = c.ClassId, subjectId = c.SubjectId, semesterId,
        cells = new[] { new { studentId = c.Good.PersonId, kind = "Regular", seq = 1, value, passed = (bool?)null } },
    };

    [Fact]
    public async Task GRD_04_The_principal_cancels_an_approval_and_the_books_open_again()
    {
        var c = await SetupAsync();
        var teacher = await f.LoginAsync(c.Teacher.Username);
        var homeroom = await f.LoginAsync(c.Homeroom.Username);
        var principal = await f.LoginAsync(w.Principal.Username);
        object Conduct(int term) => new
        {
            term,
            items = new[] { c.Good, c.Weak }.Select(p => new { studentId = p.PersonId, level = "Good", comment = (string?)null }).ToArray(),
        };
        try
        {
            var early = await principal.PostAsync($"/api/grd/years/{c.YearId}/cancel-approval");
            Assert.Equal(400, early.Status);
            Assert.Equal("Năm học chưa duyệt kết quả.", early.Message);

            await Window(c.Sem1, true);
            Assert.Equal(200, (await teacher.PutAsync("/api/grd/gradebook", Cells(c, c.Sem1, 9m, 8m))).Status);
            Assert.Equal(200, (await homeroom.PutAsync($"/api/grd/classes/{c.ClassId}/conduct", Conduct(1))).Status);
            await Window(c.Sem1, false);
            await Window(c.Sem2, true);
            Assert.Equal(200, (await teacher.PutAsync("/api/grd/gradebook", Cells(c, c.Sem2, 9m, 8m))).Status);
            Assert.Equal(200, (await homeroom.PutAsync($"/api/grd/classes/{c.ClassId}/conduct", Conduct(2))).Status);
            Assert.Equal(200, (await homeroom.PutAsync($"/api/grd/classes/{c.ClassId}/conduct", Conduct(3))).Status);
            var approved = await principal.PostAsync($"/api/grd/years/{c.YearId}/approve");
            Assert.True(approved.Status == 200, approved.Raw);
            Assert.Equal(400, (await teacher.PutAsync("/api/grd/gradebook", Cells(c, c.Sem2, 7m, 7m))).Status);

            Assert.Equal(403, (await homeroom.PostAsync($"/api/grd/years/{c.YearId}/cancel-approval")).Status);
            Assert.Equal(200, (await principal.PostAsync($"/api/grd/years/{c.YearId}/cancel-approval")).Status);
            Assert.Equal(0, await f.WithDbAsync(db => db.YearResult.CountAsync(r => r.AcademicYearId == c.YearId)));
            Assert.Equal(200, (await teacher.PutAsync("/api/grd/gradebook", Cells(c, c.Sem2, 7m, 7m))).Status);
        }
        finally { f.Clock.Reset(); }
    }

    [Fact]
    public async Task GRD_07_Only_the_principal_reopens_an_expired_gradebook()
    {
        var c = await SetupAsync();
        var teacher = await f.LoginAsync(c.Teacher.Username);
        var principal = await f.LoginAsync(w.Principal.Username);
        var body = new { classId = c.ClassId, subjectId = c.SubjectId, semesterId = c.Sem1, until = World.Iso(f.Clock.Today.AddDays(2)), reason = "Nhập bổ sung" };
        try
        {
            await Window(c.Sem1, false);
            var locked = await teacher.PutAsync("/api/grd/gradebook", OneScore(c, c.Sem1, 8m));
            Assert.Equal(400, locked.Status);
            Assert.Contains("Đã hết hạn nhập", locked.Message);

            Assert.Equal(403, (await teacher.PostAsync("/api/grd/gradebook/unlock", body)).Status);
            var opened = await principal.PostAsync("/api/grd/gradebook/unlock", body);
            Assert.True(opened.Status == 200, opened.Raw);
            Assert.Equal("Unlocked", opened.Body!["lockState"]!.GetValue<string>());
            Assert.Equal(200, (await teacher.PutAsync("/api/grd/gradebook", OneScore(c, c.Sem1, 8m))).Status);
        }
        finally { f.Clock.Reset(); }
    }

    [Fact]
    public async Task GRD_08b_A_homeroom_replaced_today_loses_the_class_results_at_once()
    {
        var c = await SetupAsync();
        try
        {
            var start = await f.WithDbAsync(db => db.AcademicYear.Where(y => y.AcademicYearId == c.YearId).Select(y => y.StartDate).SingleAsync());
            var today = start.AddDays(30);
            f.Clock.Set(today.ToDateTime(new TimeOnly(9, 0)));
            var summary = $"/api/grd/classes/{c.ClassId}/summary?term=1";
            var old = await f.LoginAsync(c.Homeroom.Username);
            Assert.Equal(200, (await old.GetAsync(summary)).Status);

            // Thay chủ nhiệm hôm nay: bản cũ kết thúc hôm nay, bản mới bắt đầu hôm nay (BR-09).
            var next = await w.NewStaffAsync("GV chủ nhiệm mới " + World.Uniq(), "Teacher", w.CampusAId, null);
            await f.WithDbAsync(async db =>
            {
                var h = await db.HomeroomAssignment.SingleAsync(x => x.ClassId == c.ClassId && x.StaffId == c.Homeroom.PersonId);
                var yearEnd = h.EndDate;
                h.EndDate = today;
                db.HomeroomAssignment.Add(new MSMS.Api.Data.Entities.HomeroomAssignment { ClassId = c.ClassId, StaffId = next.PersonId, StartDate = today, EndDate = yearEnd, CreatedAt = f.Clock.Now });
                await db.SaveChangesAsync();
            });
            Assert.Equal(403, (await old.GetAsync(summary)).Status);
            Assert.Equal(200, (await (await f.LoginAsync(next.Username)).GetAsync(summary)).Status);
        }
        finally { f.Clock.Reset(); }
    }

    [Fact]
    public async Task GRD_08_Class_summary_export_and_pupil_results_follow_the_viewer_scope()
    {
        var c = await SetupAsync();
        var homeroom = await f.LoginAsync(c.Homeroom.Username);
        var principal = await f.LoginAsync(w.Principal.Username);
        var viceB = await f.LoginAsync(w.ViceB.Username);
        var stranger = await f.LoginAsync((await w.NewStaffAsync("GV ngoài lớp " + World.Uniq(), "Teacher", w.CampusAId, null)).Username);
        var summary = $"/api/grd/classes/{c.ClassId}/summary?term=1";

        Assert.Equal(200, (await principal.GetAsync(summary)).Status);
        Assert.Equal(200, (await homeroom.GetAsync(summary)).Status);
        Assert.Equal(403, (await viceB.GetAsync(summary)).Status);        // hiệu phó phân hiệu khác
        Assert.Equal(403, (await stranger.GetAsync(summary)).Status);     // giáo viên không chủ nhiệm
        Assert.Equal(400, (await principal.GetAsync($"/api/grd/classes/{c.ClassId}/summary?term=4")).Status);

        var (status, bytes, type) = await principal.GetBytesAsync($"/api/grd/years/{c.YearId}/export?term=1");
        Assert.Equal(200, status);
        Assert.Contains("spreadsheet", type);
        Assert.NotEmpty(bytes);

        Assert.Equal(200, (await principal.GetAsync($"/api/grd/students/{c.Good.PersonId}/results")).Status);
        Assert.Equal(403, (await (await f.LoginAsync(w.Office.Username)).GetAsync($"/api/grd/students/{c.Good.PersonId}/results")).Status);
    }

    [Theory]
    [InlineData(-0.1, 400)]
    [InlineData(0, 200)]
    [InlineData(10, 200)]
    [InlineData(10.1, 400)]
    [InlineData(7.25, 400)]
    public async Task GRD_09_A_score_must_be_from_0_to_10_with_one_decimal(double value, int expected)
    {
        var c = await SetupAsync();
        var teacher = await f.LoginAsync(c.Teacher.Username);
        try
        {
            await Window(c.Sem1, true);
            var r = await teacher.PutAsync("/api/grd/gradebook", OneScore(c, c.Sem1, (decimal)value));
            Assert.True(r.Status == expected, $"{value}: {r.Status} {r.Raw}");
        }
        finally { f.Clock.Reset(); }
    }
}
