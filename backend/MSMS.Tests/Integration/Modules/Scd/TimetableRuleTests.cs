using MSMS.Tests.Integration.Infrastructure;

namespace MSMS.Tests.Integration.Modules.Scd;

/// <summary>SCD-01: phát hành khi môn đã ngừng (TTB-32) và tổ trưởng xem lịch dạy giáo viên trong tổ (TTB-33).</summary>
public partial class TimetableTests
{
    [Fact]
    public async Task TTB_32_Publishing_a_draft_with_an_inactive_subject_is_blocked()
    {
        var (s, v, _, _, _) = await DraftAsync();
        await f.WithDbAsync(async db => { (await db.Subject.FindAsync(s.S.SubjectId))!.IsActive = false; await db.SaveChangesAsync(); });

        var preview = await PreviewFromAsync(s, v, null);
        Assert.False(preview.Body!["canPublish"]!.GetValue<bool>());
        Assert.Contains(preview.Body["blockingIssues"]!.AsArray(), x => x!.GetValue<string>().Contains("đã ngừng hoạt động. Bật lại môn"));
        Assert.Equal(400, (await PublishFromAsync(s, v, null)).Status);
        Assert.Equal("Draft", await f.WithDbAsync(db => db.TimetableVersion.Where(x => x.VersionId == v).Select(x => x.Status).SingleAsync()));
    }

    [Fact]
    public async Task TTB_33_A_department_head_reads_the_schedule_of_teachers_of_the_own_department_only()
    {
        await w.EnsureAsync();
        f.Clock.Reset();
        var s = await w.NewScenarioAsync();
        var other = await w.NewScenarioAsync();
        var day = w.NextMonday();
        var mine = await w.NewSessionAsync(s.ClassAId, s.SubjectId, s.Absent.PersonId, day, 1);
        string Url(int teacherId) => $"/api/scd/schedule/department/teacher?teacherId={teacherId}&from={World.Iso(day)}&to={World.Iso(day)}";

        var head = await f.LoginAsync(s.Head.Username);
        var ok = await head.GetAsync(Url(s.Absent.PersonId));
        Assert.Equal(200, ok.Status);
        Assert.Equal(mine, Assert.Single(ok.Body!.AsArray())!["sessionId"]!.GetValue<long>());
        Assert.Equal(403, (await head.GetAsync(Url(other.Absent.PersonId))).Status);
        Assert.Equal(403, (await (await f.LoginAsync(s.Sub.Username)).GetAsync(Url(s.Absent.PersonId))).Status);   // không phải tổ trưởng
    }
}
