using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Notifications;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Com.Dtos;
using MSMS.Api.Modules.Com.Services;
using MSMS.Tests.UnitTest.Infrastructure;
using Xunit.Abstractions;
using static MSMS.Tests.UnitTest.Infrastructure.UtType;

// Report-5.1 Unit Test, sheet COM. Clock cố định 10/11/2026 09:00 (hàm bổ sung 23/11/2026 09:00).
namespace MSMS.Tests.UnitTest.COM;

internal static class Com
{
    public const string AuthorOnly = "Chỉ Hiệu trưởng, Hiệu phó và giáo viên mới thao tác được với bài đăng.";
    public const string NotOwn = "Bài đăng không tồn tại hoặc không phải bài của bạn.";
    public const string NotVisible = "Bài đăng không tồn tại hoặc không còn hiển thị.";
    public const string Title = "Lịch họp tổ";
    public const string Content = "Họp tổ chuyên môn lúc 15:00 thứ Sáu.";

    public static async Task<UtEnv> EnvAsync(DateTime now, int caller)
    {
        var env = await UtEnv.CreateAsync(now);
        env.As(caller);
        return env;
    }

    public static async Task<Post> PostAsync(UtEnv env, int author, string status = "Posted", int? hiddenBy = null, int images = 0)
    {
        Post p = null!;
        await env.ArrangeAsync(db =>
        {
            p = db.NewPost(author, status, hiddenBy: hiddenBy);
            for (var i = 1; i <= images; i++)
            {
                var file = $"post_seed_{i}.png";
                env.Images.Files[$"posts/{file}"] = UtArrange.Png(UtArrange.KB);
                p.PostImage.Add(new PostImage { FilePath = file, OrderNo = (byte)i, FileSizeBytes = UtArrange.KB, UploadedAt = UtArrange.Created });
            }
        });
        return p;
    }

    public static async Task<Post?> ReloadAsync(UtEnv env, int id)
    {
        await using var db = env.NewDb();
        return await db.Post.AsNoTracking().Include(p => p.PostImage).FirstOrDefaultAsync(p => p.PostId == id);
    }

    public static string Show(Post p) =>
        $"Status = {p.Status}, HiddenBy = {p.HiddenByPersonId?.ToString() ?? "null"}, HiddenAt = {p.HiddenAt?.ToString() ?? "null"}, HiddenReason = {UtEvidence.Format(p.HiddenReason)}";
}

[Trait("Module", "COM")]
[Trait("Function", "PostImageStorage.ReadAsync")]
public class F01_PostImageStorage_ReadAsync(ITestOutputHelper output) : UtTest(output)
{
    private static readonly PostImageStorage Storage = new(new UtImageStorage());

    private async Task Reads(byte[] bytes, string name, string label, string ext)
    {
        E.Case("N/A", $"file = {label}", $"Return: (bytes, \"{ext}\")");
        var (read, extension) = await E.ReturnsAsync(() => Storage.ReadAsync(UtArrange.File(bytes, name)));
        Assert.Equal(ext, extension);
        Assert.Equal(bytes.Length, read.Length);
    }

    private async Task Fails(byte[] bytes, string name, string label, string expected)
    {
        E.Case("N/A", $"file = {label}", $"400 \"{expected}\"");
        await E.ThrowsAsync(400, expected, () => Storage.ReadAsync(UtArrange.File(bytes, name)));
    }

    [UtFact("UTC001", N, "PNG 1 KB → (bytes, .png)")]
    public Task UTC001() => Reads(UtArrange.Png(UtArrange.KB), "a.png", "PNG 1 KB", ".png");

    [UtFact("UTC002", N, "JPG 1 KB → (bytes, .jpg)")]
    public Task UTC002() => Reads(UtArrange.Jpg(UtArrange.KB), "a.jpg", "JPG 1 KB", ".jpg");

    [UtFact("UTC003", A, "File rỗng → 400")]
    public Task UTC003() => Fails([], "empty.png", "empty (0 B)", "Có ảnh bị rỗng. Chọn lại ảnh.");

    [UtFact("UTC004", B, "PNG đúng 2 MB → hợp lệ")]
    public Task UTC004() => Reads(UtArrange.Png(UtArrange.MB2), "big.png", "PNG exactly 2 MB", ".png");

    [UtFact("UTC005", B, "PNG 2 MB + 1 B → 400")]
    public Task UTC005() => Fails(UtArrange.Png(UtArrange.MB2 + 1), "big.png", "PNG 2 MB + 1 B", "Ảnh ... lớn hơn 2 MB...");

    [UtFact("UTC006", A, "Ảnh GIF → 400")]
    public Task UTC006() => Fails(UtArrange.Gif(UtArrange.KB), "a.gif", "GIF image", "Ảnh ... không phải JPG hoặc PNG...");

    [UtFact("UTC007", A, "File văn bản đặt tên .jpg → 400")]
    public Task UTC007() => Fails(UtArrange.Text(UtArrange.KB), "note.jpg", "text file named .jpg", "Ảnh ... không phải JPG hoặc PNG...");
}

[Trait("Module", "COM")]
[Trait("Function", "PostService.CreateAsync")]
public class F02_PostService_CreateAsync(ITestOutputHelper output) : UtTest(output)
{
    private static PostForm Form(string? title = Com.Title, string? content = Com.Content, string visibility = "Internal", int images = 0)
    {
        var files = new FormFileCollection();
        for (var i = 1; i <= images; i++) files.Add(UtArrange.File(UtArrange.Png(UtArrange.KB), $"anh{i}.png", "image/png"));
        return new PostForm { Title = title, Content = content, Visibility = visibility, Files = images == 0 ? null : files };
    }

    private static string Input(int caller, PostForm f) =>
        $"caller = {Ut.Username(caller)}, title = {UtEvidence.Format(f.Title?.Length > 40 ? $"{f.Title.Length} characters" : f.Title)}, " +
        $"content = {UtEvidence.Format(f.Content?.Length > 60 ? $"{f.Content.Length} characters" : f.Content)}, visibility = \"{f.Visibility}\", images = {f.Files?.Count ?? 0}";

    private async Task Creates(PostForm f)
    {
        E.Case("N/A", Input(Ut.Huy, f), "Post created: Status = Posted, author = caller" + (f.Files is null ? "" : "; Images stored in order (first = cover)"));
        await using var env = await Com.EnvAsync(UtEnv.Nov10, Ut.Huy);
        var dto = await E.ReturnsAsync(() => env.Get<PostService>().CreateAsync(f));
        Assert.Equal("Posted", dto.Status);
        Assert.Equal(Ut.Huy, dto.AuthorPersonId);
        var count = f.Files?.Count ?? 0;
        Assert.Equal(count, dto.Images.Count);
        Assert.Equal(Enumerable.Range(1, count), dto.Images.Select(i => i.OrderNo));
        Assert.Equal(count, env.Images.Files.Count);
    }

    private async Task Fails(int caller, PostForm f, int code, string expected)
    {
        E.Case("N/A", Input(caller, f), $"{code} \"{expected}\"");
        await using var env = await Com.EnvAsync(UtEnv.Nov10, caller);
        await E.ThrowsAsync(code, expected, () => env.Get<PostService>().CreateAsync(f));
    }

    [UtFact("UTC008", N, "Giáo viên đăng bài Nội bộ không ảnh → Posted")]
    public Task UTC008() => Creates(Form());

    [UtFact("UTC009", N, "Bài Toàn trường kèm 2 ảnh PNG → lưu ảnh theo thứ tự")]
    public Task UTC009() => Creates(Form(visibility: "School", images: 2));

    [UtFact("UTC010", B, "Kèm 5 ảnh → lưu")]
    public Task UTC010() => Creates(Form(visibility: "School", images: 5));

    [UtFact("UTC011", B, "Kèm 6 ảnh → 400")]
    public Task UTC011() => Fails(Ut.Huy, Form(visibility: "School", images: 6), 400, "Mỗi bài tối đa 5 ảnh...");

    [UtFact("UTC012", A, "Học sinh đăng bài → 403")]
    public Task UTC012() => Fails(Ut.Dat, Form(visibility: "School"), 403, Com.AuthorOnly);

    [UtFact("UTC013", A, "Tiêu đề trống → 400")]
    public Task UTC013() => Fails(Ut.Huy, Form(title: ""), 400, "Tiêu đề không được để trống...");

    [UtFact("UTC014", B, "Tiêu đề 201 ký tự → 400")]
    public Task UTC014() => Fails(Ut.Huy, Form(title: new string('T', 201)), 400, "Tiêu đề tối đa 200 ký tự...");

    [UtFact("UTC015", B, "Nội dung 5001 ký tự → 400")]
    public Task UTC015() => Fails(Ut.Huy, Form(content: new string('c', 5001)), 400, "Nội dung tối đa 5000 ký tự...");

    [UtFact("UTC016", A, "Phạm vi \"Public\" → 400")]
    public Task UTC016() => Fails(Ut.Huy, Form(visibility: "Public"), 400, "Chọn phạm vi bài đăng: Nội bộ hoặc Toàn trường.");

    [UtFact("UTC017", A, "School Admin đăng bài → 403")]
    public Task UTC017() => Fails(Ut.Admin, Form(visibility: "School"), 403, Com.AuthorOnly);
}

[Trait("Module", "COM")]
[Trait("Function", "PostService.UpdateAsync")]
public class F03_PostService_UpdateAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Post written by huyhacb100017 (Hoàng Anh Huy)";
    private static readonly PostUpdateRequest Valid = new("Lịch họp tổ (cập nhật)", "Họp lúc 16:00.", "School");

    private async Task Fails(int caller, PostUpdateRequest r, string input, int code, string expected)
    {
        E.Case(Pre, $"caller = {Ut.Username(caller)}, request = {input}", $"{code} \"{expected}\"");
        await using var env = await Com.EnvAsync(UtEnv.Nov10, caller);
        var p = await Com.PostAsync(env, Ut.Huy);
        await E.ThrowsAsync(code, expected, () => env.Get<PostService>().UpdateAsync(p.PostId, r));
    }

    [UtFact("UTC018", N, "Tác giả sửa bài → cập nhật, UpdatedAt = now")]
    public async Task UTC018()
    {
        E.Case(Pre, "caller = huyhacb100017 (author), request = title \"Lịch họp tổ (cập nhật)\", content \"Họp lúc 16:00.\", visibility \"School\"",
            "Post updated; UpdatedAt = now");
        await using var env = await Com.EnvAsync(UtEnv.Nov10, Ut.Huy);
        var p = await Com.PostAsync(env, Ut.Huy);
        var dto = await E.ReturnsAsync(() => env.Get<PostService>().UpdateAsync(p.PostId, Valid));
        Assert.Equal("Lịch họp tổ (cập nhật)", dto.Title);
        Assert.Equal("Họp lúc 16:00.", dto.Content);
        Assert.Equal("School", dto.Visibility);
        Assert.Equal(UtEnv.Nov10, dto.UpdatedAt);
    }

    [UtFact("UTC019", A, "Giáo viên khác sửa → 404")]
    public Task UTC019() => Fails(Ut.Kien, Valid, "title \"Lịch họp tổ (cập nhật)\"...", 404, Com.NotOwn);

    [UtFact("UTC020", A, "School Admin sửa → 403")]
    public Task UTC020() => Fails(Ut.Admin, Valid, "title \"Lịch họp tổ (cập nhật)\"...", 403, Com.AuthorOnly);

    [UtFact("UTC021", A, "Nội dung trống → 400")]
    public Task UTC021() => Fails(Ut.Huy, Valid with { Content = "" }, "content \"\" (empty)", 400, "Nội dung không được để trống...");

    [UtFact("UTC022", A, "Phạm vi \"Everyone\" → 400")]
    public Task UTC022() => Fails(Ut.Huy, Valid with { Visibility = "Everyone" }, "visibility \"Everyone\"", 400, "Chọn phạm vi bài đăng...");
}

[Trait("Module", "COM")]
[Trait("Function", "PostService.HideAsync")]
public class F04_PostService_HideAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Post of huyhacb100017 (Hoàng Anh Huy), status Posted";

    private async Task Hides(int caller, string? reason, string label)
    {
        E.Case(Pre, $"caller = {label}, reason = {UtEvidence.Format(reason)}", "Status = Hidden; HiddenBy = caller; HiddenAt = now; reason saved");
        await using var env = await Com.EnvAsync(UtEnv.Nov10, caller);
        var p = await Com.PostAsync(env, Ut.Huy);
        await E.ReturnsAsync(() => env.Get<PostService>().HideAsync(p.PostId, new HidePostRequest(reason)));
        var row = (await Com.ReloadAsync(env, p.PostId))!;
        E.Actual(Com.Show(row));
        Assert.Equal("Hidden", row.Status);
        Assert.Equal(caller, row.HiddenByPersonId);
        Assert.Equal(UtEnv.Nov10, row.HiddenAt);
        Assert.Equal(string.IsNullOrWhiteSpace(reason) ? null : reason, row.HiddenReason);
    }

    private async Task Fails(int caller, string? reason, string label, int code, string expected, string status = "Posted", bool missing = false, string pre = Pre)
    {
        E.Case(pre, $"caller = {label}, reason = {UtEvidence.Format(reason)}, postId = {(missing ? "999999" : "id of the post")}", $"{code} \"{expected}\"");
        await using var env = await Com.EnvAsync(UtEnv.Nov10, caller);
        var p = await Com.PostAsync(env, Ut.Huy, status, status == "Hidden" ? Ut.Huy : null);
        await E.ThrowsAsync(code, expected, () => env.Get<PostService>().HideAsync(missing ? 999999 : p.PostId, new HidePostRequest(reason)));
    }

    [UtFact("UTC023", N, "Tác giả ẩn bài, không lý do → Hidden")]
    public Task UTC023() => Hides(Ut.Huy, "", "huyhacb100017 (author)");

    [UtFact("UTC024", A, "Hiệu phó ẩn bài giáo viên → 403")]
    public Task UTC024() => Fails(Ut.Lan, "Sai thông tin", "landtcb100003 (Vice Principal)", 403, "Bạn không có quyền ẩn bài của người này.");

    [UtFact("UTC025", N, "Hiệu trưởng ẩn bài giáo viên có lý do → Hidden")]
    public Task UTC025() => Hides(Ut.Trung, "Sai thông tin", "trungpccb100002 (Principal)");

    [UtFact("UTC026", A, "Hiệu trưởng ẩn bài người khác không lý do → 400")]
    public Task UTC026() => Fails(Ut.Trung, "", "trungpccb100002 (Principal)", 400, "Lý do ẩn bài không được để trống...");

    [UtFact("UTC027", A, "Giáo viên khác ẩn → 403")]
    public Task UTC027() => Fails(Ut.Kien, "Sai thông tin", "kientdcb100005 (other teacher)", 403, "Bạn không có quyền ẩn bài của người này.");

    [UtFact("UTC028", A, "Bài đã ẩn → 409")]
    public Task UTC028() => Fails(Ut.Huy, "", "huyhacb100017 (author)", 409, "Bài đăng này đã được ẩn.", status: "Hidden", pre: "Post already Hidden");

    [UtFact("UTC029", A, "Bài không tồn tại → 404")]
    public Task UTC029() => Fails(Ut.Trung, "Sai thông tin", "trungpccb100002 (Principal)", 404, Com.NotVisible, missing: true, pre: "N/A");

    [UtFact("UTC030", A, "Học sinh ẩn → 403")]
    public Task UTC030() => Fails(Ut.Dat, "Sai thông tin", "datmxhs100067 (student)", 403, Com.AuthorOnly);

    [UtFact("UTC031", A, "School Admin ẩn → 403")]
    public Task UTC031() => Fails(Ut.Admin, "Sai thông tin", "admin123 (School Admin)", 403, Com.AuthorOnly);
}

[Trait("Module", "COM")]
[Trait("Function", "NotificationService.MarkReadAsync")]
public class F05_NotificationService_MarkReadAsync(ITestOutputHelper output) : UtTest(output)
{
    private static async Task<Notification> ReloadAsync(UtEnv env, long id)
    {
        await using var db = env.NewDb();
        return await db.Notification.AsNoTracking().FirstAsync(n => n.NotificationId == id);
    }

    [UtFact("UTC032", N, "Thông báo chưa đọc → IsRead = true, ReadAt = now")]
    public async Task UTC032()
    {
        E.Case("huyhacb100017 (Hoàng Anh Huy) has an unread notification", "notificationId = id of the caller's notification", "IsRead = true, ReadAt = now");
        await using var env = await Com.EnvAsync(UtEnv.Nov10, Ut.Huy);
        Notification n = null!;
        await env.ArrangeAsync(db => n = db.Notify(Ut.Huy, NotificationTypes.ScheduleChanged));
        await E.SucceedsAsync(() => env.Get<NotificationService>().MarkReadAsync(n.NotificationId));
        var row = await ReloadAsync(env, n.NotificationId);
        E.Actual($"IsRead = {row.IsRead}; ReadAt = {row.ReadAt}");
        Assert.True(row.IsRead);
        Assert.Equal(UtEnv.Nov10, row.ReadAt);
    }

    [UtFact("UTC033", B, "Đã đọc hôm qua → giữ nguyên ReadAt")]
    public async Task UTC033()
    {
        E.Case("Notification already read yesterday", "notificationId = id of the caller's notification", "Stays read, ReadAt unchanged");
        await using var env = await Com.EnvAsync(UtEnv.Nov10, Ut.Huy);
        var yesterday = UtEnv.Nov10.AddDays(-1);
        Notification n = null!;
        await env.ArrangeAsync(db => n = db.Notify(Ut.Huy, NotificationTypes.ScheduleChanged, read: true, readAt: yesterday));
        await E.SucceedsAsync(() => env.Get<NotificationService>().MarkReadAsync(n.NotificationId));
        var row = await ReloadAsync(env, n.NotificationId);
        E.Actual($"IsRead = {row.IsRead}; ReadAt = {row.ReadAt}");
        Assert.True(row.IsRead);
        Assert.Equal(yesterday, row.ReadAt);
    }

    [UtFact("UTC034", A, "Thông báo của người khác → 404")]
    public async Task UTC034()
    {
        E.Case("Notification belongs to kientdcb100005 (Trần Đức Kiên)", "notificationId = id of the other person's notification", "404 \"Không tìm thấy thông báo.\"");
        await using var env = await Com.EnvAsync(UtEnv.Nov10, Ut.Huy);
        Notification n = null!;
        await env.ArrangeAsync(db => n = db.Notify(Ut.Kien, NotificationTypes.ScheduleChanged));
        await E.ThrowsAsync(404, "Không tìm thấy thông báo.", () => env.Get<NotificationService>().MarkReadAsync(n.NotificationId));
    }

    [UtFact("UTC035", A, "Thông báo không tồn tại → 404")]
    public async Task UTC035()
    {
        E.Case("N/A", "notificationId = 999999", "404 \"Không tìm thấy thông báo.\"");
        await using var env = await Com.EnvAsync(UtEnv.Nov10, Ut.Huy);
        await E.ThrowsAsync(404, "Không tìm thấy thông báo.", () => env.Get<NotificationService>().MarkReadAsync(999999));
    }
}

[Trait("Module", "COM")]
[Trait("Function", "NotificationService.MarkAllReadAsync")]
public class F06_NotificationService_MarkAllReadAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "trangptcb100019 (Phạm Thùy Trang) has 3 unread bell notifications, 1 already read";

    private static async Task<(UtEnv, List<Notification> Unread, Notification? Extra)> ArrangeAsync(int? extraFor = null, string extraType = NotificationTypes.ScheduleChanged, bool none = false)
    {
        var env = await Com.EnvAsync(UtEnv.Nov10, Ut.TrangPt);
        var unread = new List<Notification>();
        Notification? extra = null;
        await env.ArrangeAsync(db =>
        {
            // Pre-conditions nêu đúng số thông báo của trangptcb100019: bỏ thông báo có sẵn trong dữ liệu nền.
            db.Notification.RemoveRange(db.Notification.Where(n => n.RecipientPersonId == Ut.TrangPt));
            if (!none)
            {
                for (var i = 0; i < 3; i++) unread.Add(db.Notify(Ut.TrangPt, NotificationTypes.ScheduleChanged));
                db.Notify(Ut.TrangPt, NotificationTypes.SessionPending, read: true, readAt: UtEnv.Nov10.AddDays(-2));
            }
            if (extraFor is { } who) extra = db.Notify(who, extraType);
        });
        return (env, unread, extra);
    }

    private async Task<int> Marks(UtEnv env, List<Notification> unread)
    {
        var count = await E.ReturnsAsync(() => env.Get<NotificationService>().MarkAllReadAsync());
        await using var db = env.NewDb();
        var ids = unread.Select(u => u.NotificationId).ToList();
        var rows = await db.Notification.AsNoTracking().Where(n => ids.Contains(n.NotificationId)).ToListAsync();
        Assert.All(rows, n => { Assert.True(n.IsRead); Assert.Equal(UtEnv.Nov10, n.ReadAt); });
        return count;
    }

    private static async Task<bool> IsReadAsync(UtEnv env, long id)
    {
        await using var db = env.NewDb();
        return (await db.Notification.AsNoTracking().FirstAsync(n => n.NotificationId == id)).IsRead;
    }

    [UtFact("UTC036", N, "3 chưa đọc, 1 đã đọc → trả 3, cả 3 đã đọc")]
    public async Task UTC036()
    {
        E.Case(Pre, "N/A", "Returns 3; those notifications IsRead = true, ReadAt = now");
        var (env, unread, _) = await ArrangeAsync();
        await using var _env = env;
        Assert.Equal(3, await Marks(env, unread));
    }

    [UtFact("UTC037", N, "Tin nhắn MessageReceived chưa đọc → vẫn chưa đọc")]
    public async Task UTC037()
    {
        E.Case(Pre + " / trangptcb100019 has 1 unread MessageReceived notification", "N/A", "MessageReceived notification stays unread");
        var (env, unread, extra) = await ArrangeAsync(Ut.TrangPt, NotificationTypes.MessageReceived);
        await using var _env = env;
        Assert.Equal(3, await Marks(env, unread));
        var read = await IsReadAsync(env, extra!.NotificationId);
        E.Actual("MessageReceived IsRead", read);
        Assert.False(read);
    }

    [UtFact("UTC038", N, "Thông báo của người khác → vẫn chưa đọc")]
    public async Task UTC038()
    {
        E.Case(Pre + " / hanhhbcb100023 (Hồ Bích Hạnh) has 1 unread notification", "N/A", "Other person's notification stays unread");
        var (env, unread, extra) = await ArrangeAsync(Ut.Hanh);
        await using var _env = env;
        Assert.Equal(3, await Marks(env, unread));
        var read = await IsReadAsync(env, extra!.NotificationId);
        E.Actual("hanhhbcb100023's notification IsRead", read);
        Assert.False(read);
    }

    [UtFact("UTC039", B, "Không có thông báo chưa đọc → trả 0")]
    public async Task UTC039()
    {
        E.Case("trangptcb100019 (Phạm Thùy Trang) has no unread notification", "N/A", "Returns 0");
        var (env, unread, _) = await ArrangeAsync(none: true);
        await using var _env = env;
        Assert.Equal(0, await Marks(env, unread));
    }
}

[Trait("Module", "COM")]
[Trait("Function", "PostService.UnhideAsync")]
public class F07_PostService_UnhideAsync(ITestOutputHelper output) : UtTest(output)
{
    private async Task Unhides(int caller, int hiddenBy, string pre)
    {
        E.Case(pre, "postId = hidden post", "Status = Posted, HiddenBy / HiddenAt / HiddenReason cleared");
        await using var env = await Com.EnvAsync(UtEnv.Nov23, caller);
        var p = await Com.PostAsync(env, Ut.Kien, "Hidden", hiddenBy);
        await E.ReturnsAsync(() => env.Get<PostService>().UnhideAsync(p.PostId));
        var row = (await Com.ReloadAsync(env, p.PostId))!;
        E.Actual(Com.Show(row));
        Assert.Equal("Posted", row.Status);
        Assert.Null(row.HiddenByPersonId);
        Assert.Null(row.HiddenAt);
        Assert.Null(row.HiddenReason);
    }

    private async Task Fails(int caller, string pre, string input, int code, string expected, string status = "Hidden", int? hiddenBy = Ut.Kien, bool missing = false)
    {
        E.Case(pre, input, $"{code} \"{expected}\"");
        await using var env = await Com.EnvAsync(UtEnv.Nov23, caller);
        var p = await Com.PostAsync(env, Ut.Kien, status, status == "Hidden" ? hiddenBy : null);
        await E.ThrowsAsync(code, expected, () => env.Get<PostService>().UnhideAsync(missing ? 999999 : p.PostId));
    }

    [UtFact("UTC040", N, "Tự hiện lại bài mình đã ẩn → Posted")]
    public Task UTC040() => Unhides(Ut.Kien, Ut.Kien, "Caller = kientdcb100005 (Trần Đức Kiên) / Own post hidden by kientdcb100005 himself");

    [UtFact("UTC041", N, "Hiệu trưởng hiện lại bài mình đã ẩn → Posted")]
    public Task UTC041() => Unhides(Ut.Trung, Ut.Trung, "Caller = trungpccb100002 (Phạm Công Trung, Principal) / Teacher's post hidden by the Principal");

    [UtFact("UTC042", A, "Bài đang hiển thị → 409")]
    public Task UTC042() => Fails(Ut.Kien, "Caller = kientdcb100005 / Own post Posted (visible)", "postId = visible post", 409, "Bài đăng này đang hiển thị.", status: "Posted");

    [UtFact("UTC043", A, "Tác giả hiện lại bài do Hiệu trưởng ẩn → 403")]
    public Task UTC043() => Fails(Ut.Kien, "Caller = kientdcb100005 / Own post hidden by the Principal", "postId = hidden post", 403,
        "Chỉ người đã ẩn bài mới hiện lại được bài này.", hiddenBy: Ut.Trung);

    [UtFact("UTC044", A, "Học sinh → 403")]
    public Task UTC044() => Fails(Ut.Dat, "Caller = datmxhs100067 (student) / Post hidden", "postId = hidden post", 403, Com.AuthorOnly);

    [UtFact("UTC045", A, "Bài không tồn tại → 404")]
    public Task UTC045() => Fails(Ut.Kien, "Caller = kientdcb100005", "postId = 999999 (not existing)", 404, Com.NotVisible, missing: true);

    [UtFact("UTC046", A, "School Admin → 403")]
    public Task UTC046() => Fails(Ut.Admin, "Caller = admin123 (School Admin) / Post hidden", "postId = hidden post", 403, Com.AuthorOnly);
}

[Trait("Module", "COM")]
[Trait("Function", "PostService.DeleteAsync")]
public class F08_PostService_DeleteAsync(ITestOutputHelper output) : UtTest(output)
{
    private async Task Deletes(int images, string pre, string expected, string status = "Posted", int? hiddenBy = null)
    {
        E.Case(pre, "postId = own post", expected);
        await using var env = await Com.EnvAsync(UtEnv.Nov23, Ut.Kien);
        var p = await Com.PostAsync(env, Ut.Kien, status, hiddenBy, images);
        await E.SucceedsAsync(() => env.Get<PostService>().DeleteAsync(p.PostId));
        var row = await Com.ReloadAsync(env, p.PostId);
        await using var db = env.NewDb();
        var imageRows = await db.PostImage.CountAsync(i => i.PostId == p.PostId);
        E.Actual($"Post exists = {row is not null}; image rows = {imageRows}; files deleted = [{string.Join(", ", env.Images.Deleted)}]");
        Assert.Null(row);
        Assert.Equal(0, imageRows);
        Assert.Equal(images, env.Images.Deleted.Count);
    }

    private async Task Fails(int caller, string pre, string input, int code, string expected, bool missing = false)
    {
        E.Case(pre, input, $"{code} \"{expected}\"");
        await using var env = await Com.EnvAsync(UtEnv.Nov23, caller);
        var p = await Com.PostAsync(env, Ut.Kien);
        await E.ThrowsAsync(code, expected, () => env.Get<PostService>().DeleteAsync(missing ? 999999 : p.PostId));
    }

    [UtFact("UTC047", N, "Xóa bài có 2 ảnh → xóa bài, 2 dòng ảnh và 2 file")]
    public Task UTC047() => Deletes(2, "Caller = kientdcb100005 (Trần Đức Kiên) / Own post with 2 images", "Post and 2 image rows removed, 2 image files deleted");

    [UtFact("UTC048", B, "Xóa bài không ảnh → không xóa file nào")]
    public Task UTC048() => Deletes(0, "Caller = kientdcb100005 / Own post without images", "Post removed, no file deleted");

    [UtFact("UTC049", B, "Xóa bài của mình đang bị Hiệu trưởng ẩn → xóa được")]
    public Task UTC049() => Deletes(0, "Caller = kientdcb100005 / Own post hidden by the Principal", "Post removed, no file deleted", "Hidden", Ut.Trung);

    [UtFact("UTC050", A, "Xóa bài người khác → 404")]
    public Task UTC050() => Fails(Ut.Hanh, "Caller = hanhhbcb100023 (Hồ Bích Hạnh) / Post of kientdcb100005", "postId = other person's post", 404, Com.NotOwn);

    [UtFact("UTC051", A, "Phụ huynh xóa → 403")]
    public Task UTC051() => Fails(Ut.QuangMm, "Post of kientdcb100005 / Caller = quangmmph100068 (parent)", "postId = other person's post", 403, Com.AuthorOnly);

    [UtFact("UTC052", A, "Bài không tồn tại → 404")]
    public Task UTC052() => Fails(Ut.Kien, "Caller = kientdcb100005", "postId = 999999 (not existing)", 404, Com.NotOwn, missing: true);

    [UtFact("UTC053", A, "School Admin xóa → 403")]
    public Task UTC053() => Fails(Ut.Admin, "Caller = admin123 (School Admin)", "postId = id of the post", 403, Com.AuthorOnly);
}

[Trait("Module", "COM")]
[Trait("Function", "NotificationService.OpenAsync")]
public class F09_NotificationService_OpenAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Lesson = "Lesson 6A1 on 02/12 taught by kientdcb100005 (Trần Đức Kiên)";

    private async Task Opens(int caller, string pre, string input, string type, bool lesson, long? refId, bool expectAccess, string? route, string? reason,
        string? refType = "TeachingSession")
    {
        E.Case(pre, $"notification = {input}",
            expectAccess ? $"IsRead = true, CanAccess = true, route \"{route}\"" : $"IsRead = true, CanAccess = false, no route, \"{reason}\"");
        await using var env = await Com.EnvAsync(UtEnv.Nov23, caller);
        Notification n = null!;
        await env.ArrangeAsync(async db =>
        {
            long? id = refId;
            if (lesson)
            {
                var s = db.Lesson(Ut.C6A1, Ut.Toan, Ut.Kien, new DateOnly(2026, 12, 2), Ut.Morning(1));
                await db.SaveChangesAsync();
                id = s.SessionId;
            }
            n = db.Notify(caller, type, refType, id);
        });
        var r = await E.ReturnsAsync(() => env.Get<NotificationService>().OpenAsync(n.NotificationId));
        Assert.True(r.IsRead);
        Assert.Equal(expectAccess, r.CanAccess);
        Assert.Equal(route, r.TargetRoute);
        Assert.Equal(reason, r.ReasonNotAllowed);
    }

    [UtFact("UTC054", N, "Giáo viên của tiết mở ScheduleChanged → /scd/schedule")]
    public Task UTC054() => Opens(Ut.Kien, "Caller = kientdcb100005 / " + Lesson, "ScheduleChanged → that lesson", NotificationTypes.ScheduleChanged,
        true, null, true, "/scd/schedule", null);

    [UtFact("UTC055", N, "Giáo viên khác (người dạy cũ/mới) mở → /scd/schedule")]
    public Task UTC055() => Opens(Ut.PhuongHt, Lesson + " / Caller = phuonghtcb100025 (Hồ Thanh Phương)", "ScheduleChanged → that lesson", NotificationTypes.ScheduleChanged,
        true, null, true, "/scd/schedule", null);

    [UtFact("UTC056", N, "Học sinh 6A1 mở → /scd/my-class")]
    public Task UTC056() => Opens(Ut.Thang, Lesson + " / Caller = thangtvhs100034 (student of 6A1)", "ScheduleChanged → that lesson", NotificationTypes.ScheduleChanged,
        true, null, true, "/scd/my-class", null);

    [UtFact("UTC057", N, "Phụ huynh học sinh 6A1 mở → /scd/my-class")]
    public Task UTC057() => Opens(Ut.Oanh, Lesson + " / Caller = oanhtnph100035 (parent of thangtvhs100034, 6A1)", "ScheduleChanged → that lesson",
        NotificationTypes.ScheduleChanged, true, null, true, "/scd/my-class", null);

    [UtFact("UTC058", A, "Tiết đã xóa → không truy cập, \"Nội dung này không còn tồn tại.\"")]
    public Task UTC058() => Opens(Ut.Kien, "Caller = kientdcb100005 / Lesson deleted", "ScheduleChanged → 999999 (deleted lesson)",
        NotificationTypes.ScheduleChanged, false, 999999, false, null, "Nội dung này không còn tồn tại.");

    [UtFact("UTC059", N, "Hiệu phó đang phụ trách mở SessionPending → /scd/schedule")]
    public Task UTC059() => Opens(Ut.Lan, "Caller = landtcb100003 (Vice Principal leading campus PH1)", "SessionPending",
        NotificationTypes.SessionPending, false, null, true, "/scd/schedule", null, refType: null);

    [UtFact("UTC060", A, "Giáo viên mở SessionPending → \"Bạn không còn quyền xem nội dung này.\"")]
    public Task UTC060() => Opens(Ut.Kien, "Caller = kientdcb100005", "SessionPending",
        NotificationTypes.SessionPending, false, null, false, null, "Bạn không còn quyền xem nội dung này.", refType: null);

    [UtFact("UTC061", B, "TimetablePublished không có mã nguồn → \"Nội dung này không còn tồn tại.\"")]
    public Task UTC061() => Opens(Ut.Kien, "Caller = kientdcb100005", "TimetablePublished without source id",
        NotificationTypes.TimetablePublished, false, null, false, null, "Nội dung này không còn tồn tại.", refType: null);

    [UtFact("UTC062", A, "Thông báo của người khác → 404")]
    public async Task UTC062()
    {
        E.Case("Caller = kientdcb100005 / Notification belongs to hanhhbcb100023 (Hồ Bích Hạnh)", "notification = another person's notification",
            "404 \"Không tìm thấy thông báo.\"");
        await using var env = await Com.EnvAsync(UtEnv.Nov23, Ut.Kien);
        Notification n = null!;
        await env.ArrangeAsync(db => n = db.Notify(Ut.Hanh, NotificationTypes.ScheduleChanged));
        await E.ThrowsAsync(404, "Không tìm thấy thông báo.", () => env.Get<NotificationService>().OpenAsync(n.NotificationId));
    }

    private async Task OpensAbsence(int caller, string pre, int teacher, string status, string route)
    {
        E.Case(pre, "notification = SessionPending → that leave request", $"IsRead = true, CanAccess = true, route \"{route}\"");
        await using var env = await Com.EnvAsync(UtEnv.Nov23, caller);
        Notification n = null!;
        await env.ArrangeAsync(async db =>
        {
            var day = new DateOnly(2026, 12, 8);
            var a = new TeacherAbsence { TeacherId = teacher, FromDate = day, ToDate = day, Reason = "Ốm", Status = status, CreatedAt = UtArrange.Created };
            db.TeacherAbsence.Add(a);
            await db.SaveChangesAsync();
            n = db.Notify(caller, NotificationTypes.SessionPending, "TeacherAbsence", a.AbsenceId);
        });
        var r = await E.ReturnsAsync(() => env.Get<NotificationService>().OpenAsync(n.NotificationId));
        Assert.True(r.IsRead);
        Assert.True(r.CanAccess);
        Assert.Equal(route, r.TargetRoute);
        Assert.Null(r.ReasonNotAllowed);
    }

    [UtFact("UTC063", N, "Hiệu trưởng mở thông báo đơn nghỉ chờ duyệt → /scd/absences")]
    public Task UTC063() => OpensAbsence(Ut.Trung, "Caller = trungpccb100002 (Phạm Công Trung, Principal) / Leave request of huyhacb100017 (Hoàng Anh Huy) on 08/12, Requested",
        Ut.Huy, "Requested", "/scd/absences");

    [UtFact("UTC064", N, "Giáo viên mở kết quả duyệt đơn nghỉ của mình → /scd/my-leave")]
    public Task UTC064() => OpensAbsence(Ut.Huy, "Caller = huyhacb100017 (Hoàng Anh Huy, Teacher) / own leave request on 08/12, Approved",
        Ut.Huy, "Approved", "/scd/my-leave");

    [UtFact("UTC065", B, "Tổ trưởng mở kết quả đơn nghỉ của chính mình → /scd/my-leave, không phải trang của tổ")]
    public Task UTC065() => OpensAbsence(Ut.Tuan, "Caller = tuannmcb100018 (Ngô Minh Tuấn, Teacher and department head) / own leave request on 08/12, Rejected",
        Ut.Tuan, "Rejected", "/scd/my-leave");
}
