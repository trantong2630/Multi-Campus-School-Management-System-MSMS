using MSMS.Tests.Integration.Infrastructure;

namespace MSMS.Tests.Integration.Modules.Scd;

/// <summary>SCD-01: ngày bắt đầu của Phát hành. Mặc định hôm nay, chọn được tới hết học kỳ, không chọn ngày đã qua; hôm nay đã có tiết thì chặn.</summary>
public partial class TimetableTests
{
    private static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd");

    private Task<ApiResult> PublishFromAsync(Setup s, int version, DateOnly? from, bool confirm = false) =>
        s.VpClient.PostAsync($"/api/scd/timetable/versions/{version}/publish", new { confirmWarnings = confirm, effectiveDate = from is { } d ? Iso(d) : null });

    private Task<ApiResult> PreviewFromAsync(Setup s, int version, DateOnly? from) =>
        s.VpClient.GetAsync($"/api/scd/timetable/versions/{version}/preview" + (from is { } d ? $"?effectiveDate={Iso(d)}" : ""));

    private async Task<List<DateOnly>> SessionDatesAsync(Setup s) =>
        await f.WithDbAsync(db => db.TeachingSession.Where(x => x.ClassId == s.Class1 || x.ClassId == s.Class2).Select(x => x.SessionDate).ToListAsync());

    [Fact]
    public async Task TTB_28_Without_a_date_publishing_starts_today_and_includes_today_when_it_is_a_lesson_day()
    {
        var (s, v, _, _, _) = await DraftAsync();   // chỉ có tiết thứ Hai
        var preview = await PreviewFromAsync(s, v, null);
        Assert.Equal(200, preview.Status);
        Assert.Equal(Iso(f.Clock.Today), preview.Body!["fromDate"]!.GetValue<string>());

        Assert.Equal(200, (await PublishFromAsync(s, v, null)).Status);
        var firstMonday = f.Clock.Today;
        while (firstMonday.DayOfWeek != DayOfWeek.Monday) firstMonday = firstMonday.AddDays(1);
        Assert.Equal(firstMonday, (await SessionDatesAsync(s)).Min());   // hôm nay là thứ Hai thì có tiết hôm nay, không thì thứ Hai kế tiếp
    }

    [Fact]
    public async Task TTB_29_A_chosen_future_date_is_the_start_of_the_preview_and_of_the_generated_lessons()
    {
        var (s, v, _, _, _) = await DraftAsync();
        var chosen = f.Clock.Today.AddDays(14);
        var preview = await PreviewFromAsync(s, v, chosen);
        Assert.Equal(200, preview.Status);
        Assert.Equal(Iso(chosen), preview.Body!["fromDate"]!.GetValue<string>());

        Assert.Equal(200, (await PublishFromAsync(s, v, chosen)).Status);
        Assert.All(await SessionDatesAsync(s), d => Assert.True(d >= chosen));
    }

    [Fact]
    public async Task TTB_30_A_date_in_the_past_or_after_the_semester_is_refused_and_nothing_is_published()
    {
        var (s, v, _, _, _) = await DraftAsync();
        var past = await PublishFromAsync(s, v, f.Clock.Today.AddDays(-1));
        Assert.Equal(400, past.Status);
        Assert.StartsWith("Ngày bắt đầu không được là ngày đã qua.", past.Message);

        var end = await f.WithDbAsync(db => db.Semester.Where(x => x.SemesterId == s.SemesterId).Select(x => x.EndDate).SingleAsync());
        var after = await PublishFromAsync(s, v, end.AddDays(1));
        Assert.Equal(400, after.Status);
        Assert.StartsWith("Ngày bắt đầu phải nằm trong", after.Message);

        Assert.Equal(400, (await PreviewFromAsync(s, v, f.Clock.Today.AddDays(-1))).Status);
        Assert.Equal("Draft", await f.WithDbAsync(db => db.TimetableVersion.Where(x => x.VersionId == v).Select(x => x.Status).SingleAsync()));
    }

    [Fact]
    public async Task TTB_31_Starting_today_is_blocked_when_the_classes_already_have_a_lesson_today_but_starting_tomorrow_is_not()
    {
        var (s, v, _, _, _) = await DraftAsync();
        var today = f.Clock.Today;
        var existing = await w.NewSessionAsync(s.Class1, s.S.SubjectId, s.S.Absent.PersonId, today, 1);

        var preview = await PreviewFromAsync(s, v, null);
        Assert.Equal(200, preview.Status);
        Assert.False(preview.Body!["canPublish"]!.GetValue<bool>());
        Assert.Contains(preview.Body["blockingIssues"]!.AsArray(), x => x!.GetValue<string>().StartsWith("Hôm nay đã có 1 tiết"));

        var blocked = await PublishFromAsync(s, v, null);
        Assert.Equal(400, blocked.Status);
        Assert.Contains("Hôm nay đã có 1 tiết", blocked.Message);
        Assert.Equal("Draft", await f.WithDbAsync(db => db.TimetableVersion.Where(x => x.VersionId == v).Select(x => x.Status).SingleAsync()));

        Assert.Equal(200, (await PublishFromAsync(s, v, today.AddDays(1))).Status);
        Assert.True(await f.WithDbAsync(db => db.TeachingSession.AnyAsync(x => x.SessionId == existing)));   // tiết hôm nay không bị đụng tới
    }
}
