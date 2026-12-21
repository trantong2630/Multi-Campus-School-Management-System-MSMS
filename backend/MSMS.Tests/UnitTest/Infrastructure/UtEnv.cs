using System.Collections.Concurrent;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Hosting;
using MSMS.Api.Common.Ai;
using MSMS.Api.Common.Audit;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Email;
using MSMS.Api.Common.Notifications;
using MSMS.Api.Common.Storage;
using MSMS.Api.Common.Time;
using MSMS.Api.Data;
using MSMS.Api.Modules.Adm;
using MSMS.Api.Modules.Att;
using MSMS.Api.Modules.Com;
using MSMS.Api.Modules.Grd;
using MSMS.Api.Modules.Iam;
using MSMS.Api.Modules.Iam.Services;
using MSMS.Api.Modules.Lrn;
using MSMS.Api.Modules.Par;
using MSMS.Api.Modules.Ppl;
using MSMS.Api.Modules.Scd;
using MSMS.Api.Modules.Sch;

namespace MSMS.Tests.UnitTest.Infrastructure;

/// <summary>Đồng hồ cố định của bộ Unit Test (giờ Việt Nam), đổi được trong từng test.</summary>
public sealed class UtClock(DateTime now) : IClock
{
    public DateTime Now { get; set; } = now;
    public DateOnly Today => DateOnly.FromDateTime(Now);
}

internal sealed class UtHttpContextAccessor : IHttpContextAccessor
{
    public HttpContext? HttpContext { get; set; } = new DefaultHttpContext();
}

/// <summary>Email OTP giả: ghi lại mã đã gửi; Fail = true để giả SMTP lỗi.</summary>
public sealed class UtOtpSender : IOtpEmailSender
{
    public bool Fail { get; set; }
    public List<(string To, string Code, DateTime ExpiresAt)> Sent { get; } = [];

    public Task<bool> SendAsync(string recipient, string code, DateTime expiresAt, CancellationToken ct = default)
    {
        if (Fail) return Task.FromResult(false);
        lock (Sent) Sent.Add((recipient, code, expiresAt));
        return Task.FromResult(true);
    }
}

/// <summary>Email thường giả (thư phân công dạy thay/bù).</summary>
public sealed class UtEmailSender : IEmailSender
{
    private readonly ConcurrentQueue<(string To, string Subject, string Body)> _sent = new();
    public IReadOnlyList<(string To, string Subject, string Body)> Sent => _sent.ToArray();

    public Task<bool> SendAsync(string recipient, string subject, string body, CancellationToken ct = default)
    {
        _sent.Enqueue((recipient, subject, body));
        return Task.FromResult(true);
    }

    /// <summary>Thư được gửi chạy nền sau commit; chờ tối đa 5 giây cho đủ số thư.</summary>
    public async Task<IReadOnlyList<(string To, string Subject, string Body)>> WaitAsync(int count)
    {
        for (var i = 0; i < 100 && _sent.Count < count; i++) await Task.Delay(50);
        return Sent;
    }
}

/// <summary>Kho ảnh giả trong bộ nhớ thay cho Cloudinary.</summary>
public sealed class UtImageStorage : IImageStorage
{
    private int _next;
    public ConcurrentDictionary<string, byte[]> Files { get; } = new();
    public List<string> Deleted { get; } = [];

    public Task<string> SaveAsync(string folder, string prefix, byte[] bytes, string extension)
    {
        var name = $"{prefix}_{Interlocked.Increment(ref _next)}{extension}";
        Files[$"{folder}/{name}"] = bytes;
        return Task.FromResult(name);
    }

    public Task DeleteAsync(string folder, string? fileName)
    {
        if (fileName is null) return Task.CompletedTask;
        lock (Deleted) Deleted.Add(fileName);
        Files.TryRemove($"{folder}/{fileName}", out _);
        return Task.CompletedTask;
    }

    public Task<StoredImage?> OpenAsync(string folder, string fileName) =>
        Task.FromResult(Files.TryGetValue($"{folder}/{fileName}", out var b)
            ? new StoredImage(new MemoryStream(b), ImageContentTypes.FromFileName(fileName))
            : null);
}

/// <summary>AI giả: trả lời theo <see cref="Json"/> (hoặc ném <see cref="Error"/>) và ghi lại mọi yêu cầu, không gọi ra ngoài.</summary>
public sealed class UtAiClient : IAiClient
{
    public string Json { get; set; } = "{}";
    public Exception? Error { get; set; }
    public ConcurrentQueue<(string Prompt, int Images)> Requests { get; } = new();
    public Queue<AiChatReply> ChatReplies { get; } = new();

    public Task<string> GenerateJsonAsync(string systemInstruction, string prompt, IReadOnlyList<AiImage> images, CancellationToken ct = default)
    {
        Requests.Enqueue((prompt, images.Count));
        return Error is null ? Task.FromResult(Json) : Task.FromException<string>(Error);
    }

    public Task<AiChatReply> ChatAsync(string systemInstruction, IReadOnlyList<AiChatMessage> messages, IReadOnlyList<AiTool> tools, bool allowTools,
        CancellationToken ct = default) =>
        Error is null ? Task.FromResult(ChatReplies.Count > 0 ? ChatReplies.Dequeue() : new AiChatReply("OK", [], null)) : Task.FromException<AiChatReply>(Error);
}

internal sealed class UtLifetime : IHostApplicationLifetime
{
    public CancellationToken ApplicationStarted => CancellationToken.None;
    public CancellationToken ApplicationStopping => CancellationToken.None;
    public CancellationToken ApplicationStopped => CancellationToken.None;
    public void StopApplication() { }
}

/// <summary>
/// Môi trường của một test case Report-5.1: DB in-memory riêng đã nạp dữ liệu demo (<see cref="DemoSeeder"/>, giống DB dev),
/// service đăng ký như Program.cs, đồng hồ cố định, người gọi đổi được, phần gọi ra ngoài (SMTP, Cloudinary) là bản giả.
/// Dùng: <c>await using var env = await UtEnv.CreateAsync();</c>
/// </summary>
public sealed class UtEnv : IAsyncDisposable
{
    /// <summary>Mốc mặc định: thứ Hai 16/11/2026 09:00, giữa học kỳ I năm 2026-2027.</summary>
    public static readonly DateTime SeedAt = new(2026, 11, 16, 9, 0, 0);
    public static readonly DateTime Nov10 = new(2026, 11, 10, 9, 0, 0);
    public static readonly DateTime Nov11 = new(2026, 11, 11, 9, 0, 0);
    public static readonly DateTime Nov23 = new(2026, 11, 23, 9, 0, 0);

    private readonly ServiceProvider _root;
    private readonly IServiceScope _scope;
    private readonly UtHttpContextAccessor _http = new();
    private readonly string _dbName = "UT_" + Guid.NewGuid().ToString("N");

    public UtClock Clock { get; }
    public UtOtpSender Otp { get; } = new();
    public UtEmailSender Email { get; } = new();
    public UtImageStorage Images { get; } = new();
    public UtAiClient Ai { get; } = new();

    /// <summary>DbContext dùng chung với service lấy qua <see cref="Get{T}"/>.</summary>
    public MsmsDbContext Db => _scope.ServiceProvider.GetRequiredService<MsmsDbContext>();

    /// <summary>Chuỗi kết nối tới DB SQL Server tạm (chế độ <see cref="CreateSqlServerAsync"/>); null = in-memory.</summary>
    private readonly string? _sql;

    /// <summary>true = DB SQL Server tạm của riêng env này, xóa khi dispose; false = DB dùng chung của <see cref="UtSqlDb"/>.</summary>
    private readonly bool _ownsSql;

    private UtEnv(DateTime now, string? sql = null, bool ownsSql = true)
    {
        _ownsSql = ownsSql;
        Clock = new UtClock(now);
        _sql = sql;
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Key"] = "msms-unit-test-signing-key-with-at-least-thirty-two-bytes",
            ["Jwt:Issuer"] = "msms-tests",
            ["Jwt:ExpiryMinutes"] = "15",
            ["Jwt:RefreshDays"] = "7",
        }).Build();

        var s = new ServiceCollection();
        s.AddSingleton<IConfiguration>(config);
        s.AddLogging(b => b.SetMinimumLevel(LogLevel.Warning));
        if (sql is null)
            s.AddDbContext<MsmsDbContext>(o => o.UseInMemoryDatabase(_dbName)
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)));
        else
            s.AddDbContext<MsmsDbContext>(o => o.UseSqlServer(sql, x => x.CommandTimeout(180)));
        s.AddSingleton<IClock>(Clock);
        s.AddSingleton<IHttpContextAccessor>(_http);
        s.AddScoped<CurrentUser>();
        s.AddScoped<AccountAccessValidator>();
        s.AddScoped<AccountScopeResolver>();
        s.AddScoped<ScopeResolver>();
        s.AddScoped<AuditWriter>();
        s.AddScoped<NotificationSender>();
        s.Configure<JwtOptions>(config.GetSection("Jwt"));
        s.AddSignalR();
        s.AddIamModule();
        s.AddSchModule();
        s.AddPplModule();
        s.AddScdModule();
        s.AddAttModule();
        s.AddGrdModule(config);
        s.AddComModule();
        s.AddParModule();
        s.AddLrnModule(config);
        s.AddAdmModule();
        s.AddSingleton<IOtpEmailSender>(Otp);
        s.AddSingleton<IEmailSender>(Email);
        s.AddSingleton<IImageStorage>(Images);
        s.AddSingleton<IAiClient>(Ai);
        s.AddSingleton<IHostApplicationLifetime, UtLifetime>();

        _root = s.BuildServiceProvider();
        _scope = _root.CreateScope();
    }

    /// <summary>Tạo môi trường và nạp dữ liệu demo theo đúng 'hôm nay' = <paramref name="now"/> (mặc định <see cref="SeedAt"/>).</summary>
    public static async Task<UtEnv> CreateAsync(DateTime? now = null)
    {
        var env = new UtEnv(now ?? SeedAt);
        await using (var scope = env._root.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MsmsDbContext>();
            var n = 100000;
            await DemoSeeder.RunAsync(db, env.Clock, NullLogger.Instance, _ => Task.FromResult(++n));
        }
        return env;
    }

    /// <summary>Chuỗi kết nối SQL Server (không tên DB) cho các ca cần SQL Server: biến môi trường MSMS_TEST_SQLSERVER hoặc MSMS_IAM_SQLSERVER.</summary>
    public static string? SqlServer =>
        Environment.GetEnvironmentVariable("MSMS_TEST_SQLSERVER") is { Length: > 0 } a ? a
        : Environment.GetEnvironmentVariable("MSMS_IAM_SQLSERVER") is { Length: > 0 } b ? b : null;

    /// <summary>
    /// Chế độ SQL Server cho ca cần tính năng chỉ SQL Server có (sequence sinh mã hồ sơ): tạo DB tạm MSMS_UT_..., chạy migration,
    /// nạp dữ liệu demo (mã hồ sơ lấy từ sequence như thật); DB bị xóa khi test xong.
    /// </summary>
    public static async Task<UtEnv> CreateSqlServerAsync(DateTime? now = null)
    {
        var name = $"MSMS_UT_{DateTime.Now:yyyyMMddHHmmss}_{Guid.NewGuid():N}"[..48];
        var cs = new SqlConnectionStringBuilder(SqlServer ?? throw new InvalidOperationException("Chưa đặt MSMS_TEST_SQLSERVER."))
        {
            InitialCatalog = name, TrustServerCertificate = true, Pooling = false,
        }.ConnectionString;
        var env = new UtEnv(now ?? SeedAt, cs);
        await using (var scope = env._root.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MsmsDbContext>();
            await db.Database.MigrateAsync();
            await DemoSeeder.RunAsync(db, env.Clock, NullLogger.Instance);
        }
        return env;
    }

    /// <summary>Mở một env trên DB SQL Server có sẵn, không nạp lại dữ liệu và không xóa DB khi dispose.</summary>
    internal static UtEnv Attach(string connectionString, DateTime? now = null) => new(now ?? SeedAt, connectionString, ownsSql: false);

    internal string SqlConnectionString => _sql ?? throw new InvalidOperationException("Env này chạy in-memory.");

    public T Get<T>() where T : notnull => _scope.ServiceProvider.GetRequiredService<T>();

    /// <summary>Service trong một scope mới (một request mới, DbContext mới).</summary>
    public T Fresh<T>() where T : notnull => _root.CreateScope().ServiceProvider.GetRequiredService<T>();

    /// <summary>DbContext mới để chuẩn bị dữ liệu hoặc đọc lại kết quả đã lưu, không dùng chung bộ nhớ đệm với service.</summary>
    public MsmsDbContext NewDb() => _root.CreateScope().ServiceProvider.GetRequiredService<MsmsDbContext>();

    /// <summary>Đổi người gọi sang một tài khoản demo trong <see cref="Ut.Accounts"/> (PersonId = AccountId).</summary>
    public UtEnv As(int id, Guid? sessionId = null) =>
        As(id, Ut.Accounts.First(a => a.Id == id).AccountType, id, sessionId);

    /// <summary>Đổi người gọi sang tài khoản có username cho trước.</summary>
    public UtEnv As(string username, Guid? sessionId = null)
    {
        using var db = NewDb();
        var a = db.Account.AsNoTracking().Single(x => x.Username == username);
        return As(a.PersonId, a.AccountType, a.AccountId, sessionId);
    }

    public UtEnv As(int personId, string accountType, int accountId, Guid? sessionId = null)
    {
        _http.HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([
                new Claim(CurrentUser.AccountIdClaim, accountId.ToString()),
                new Claim(CurrentUser.PersonIdClaim, personId.ToString()),
                new Claim(CurrentUser.TypeClaim, accountType),
                new Claim(CurrentUser.SessionIdClaim, (sessionId ?? Guid.NewGuid()).ToString()),
            ], "UnitTest")),
        };
        return this;
    }

    /// <summary>Chuẩn bị dữ liệu (Pre-conditions) bằng DbContext riêng rồi lưu.</summary>
    public async Task ArrangeAsync(Func<MsmsDbContext, Task> arrange)
    {
        await using var db = NewDb();
        await arrange(db);
        await db.SaveChangesAsync();
    }

    public Task ArrangeAsync(Action<MsmsDbContext> arrange) => ArrangeAsync(db => { arrange(db); return Task.CompletedTask; });

    public async ValueTask DisposeAsync()
    {
        _scope.Dispose();
        await _root.DisposeAsync();
        if (_sql is not null && _ownsSql)
        {
            try
            {
                var master = new SqlConnectionStringBuilder(_sql) { InitialCatalog = "master" };
                var name = new SqlConnectionStringBuilder(_sql).InitialCatalog;
                await using var conn = new SqlConnection(master.ConnectionString);
                await conn.OpenAsync();
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = $"ALTER DATABASE [{name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{name}];";
                await cmd.ExecuteNonQueryAsync();
            }
            catch
            {
                // DB tạm còn sót (tên bắt đầu MSMS_UT_) xóa tay được, không ảnh hưởng DB dev.
            }
        }
    }
}

/// <summary>
/// DB SQL Server tạm dùng chung cho các ca của một module (nạp dữ liệu demo một lần, xóa khi chạy xong) vì provider in-memory không chạy được
/// ExecuteUpdate/ExecuteDelete. Các ca trong cùng collection chạy lần lượt; mỗi ca tự tạo bản ghi của mình, không dựa vào dữ liệu ca khác.
/// </summary>
public sealed class UtSqlDb : IAsyncLifetime
{
    private UtEnv? _owner;

    public async Task InitializeAsync()
    {
        if (UtEnv.SqlServer is not null) _owner = await UtEnv.CreateSqlServerAsync();
    }

    public UtEnv Open(DateTime? now = null) =>
        UtEnv.Attach((_owner ?? throw new InvalidOperationException("Chưa có SQL Server cho Unit Test.")).SqlConnectionString, now);

    public async Task DisposeAsync()
    {
        if (_owner is not null) await _owner.DisposeAsync();
    }
}
