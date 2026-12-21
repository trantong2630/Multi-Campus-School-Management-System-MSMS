using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using MSMS.Api.Common.Audit;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Errors;
using MSMS.Api.Common.Notifications;
using MSMS.Api.Common.Storage;
using MSMS.Api.Common.Time;
using MSMS.Api.Data;
using MSMS.Api.Modules.Adm;
using MSMS.Api.Modules.Att;
using MSMS.Api.Modules.Com;
using MSMS.Api.Modules.Grd;
using MSMS.Api.Modules.Iam;
using MSMS.Api.Modules.Lrn;
using MSMS.Api.Modules.Ppl;
using MSMS.Api.Modules.Sch;
using MSMS.Api.Modules.Scd;
using MSMS.Api.Modules.Par;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((ctx, cfg) => cfg
    .ReadFrom.Configuration(ctx.Configuration)
    .WriteTo.Console()
    .WriteTo.File("logs/msms-.log", rollingInterval: RollingInterval.Day));

builder.Services.AddDbContext<MsmsDbContext>(o =>
    o.UseSqlServer(builder.Configuration.GetConnectionString("Default")));

builder.Services.AddSingleton<IClock, SystemClock>();
builder.Services.AddImageStorage(builder.Configuration);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<CurrentUser>();
builder.Services.AddScoped<AccountAccessValidator>();
builder.Services.AddScoped<AccountScopeResolver>();
builder.Services.AddScoped<ScopeResolver>();
builder.Services.AddScoped<AuditWriter>();
builder.Services.AddScoped<NotificationSender>();

var jwt = builder.Configuration.GetSection("Jwt").Get<JwtOptions>() ?? new JwtOptions();
// Khóa JWT trong appsettings.json công khai theo repo, chỉ dùng ở máy dev và khi chạy test. Máy chủ thật phải có khóa riêng
// (appsettings.Production.json trên VPS); thiếu hoặc trùng khóa dev thì dừng ngay, không chạy với khóa ai cũng giả được token.
if (!builder.Environment.IsDevelopment())
{
    var devKey = new ConfigurationBuilder().SetBasePath(builder.Environment.ContentRootPath)
        .AddJsonFile("appsettings.json", optional: true).Build()["Jwt:Key"];
    if (string.IsNullOrWhiteSpace(jwt.Key) || jwt.Key == devKey)
        throw new InvalidOperationException("Jwt:Key của máy chủ chưa được đặt hoặc đang trùng khóa dev trong appsettings.json. Đặt khóa riêng trong appsettings.Production.json.");
}
builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection("Jwt"));
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = jwt.Issuer,
            ValidAudience = jwt.Issuer,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
            ClockSkew = TimeSpan.FromMinutes(1),
        };
        
        // COM-4.8.6: Cấu hình lấy token từ query string cho SignalR (cả negotiate và websocket)
        o.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                var path = context.HttpContext.Request.Path;
                
                // Nếu request đi vào endpoint /signalr và có access_token trên query string
                if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/signalr"))
                {
                    context.Token = accessToken;
                }
                
                return Task.CompletedTask;
            },
            OnChallenge = ctx =>
            {
                ctx.HandleResponse();
                return ExceptionMiddleware.Write(ctx.HttpContext, 401, ErrorCodes.Unauthorized,
                    "Phiên đăng nhập đã hết hạn hoặc không hợp lệ. Đăng nhập lại để tiếp tục.");
            },
            OnForbidden = ctx => ExceptionMiddleware.Write(ctx.HttpContext, 403, ErrorCodes.Forbidden,
                "Không có quyền thực hiện thao tác này."),
        };
    });
builder.Services.AddAuthorization(Policies.Register);

builder.Services.AddIamModule();
builder.Services.AddSchModule();
builder.Services.AddPplModule();
builder.Services.AddScdModule();
builder.Services.AddAttModule();
builder.Services.AddGrdModule(builder.Configuration);
builder.Services.AddComModule();
builder.Services.AddParModule();
builder.Services.AddLrnModule(builder.Configuration);

builder.Services.AddAdmModule();

// Đăng ký SignalR Hub cho thông báo và tin nhắn realtime
// COM-4.8.6: Hub xác thực bằng access_token qua query string
builder.Services.AddSignalR();

builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .SetIsOriginAllowed(_ => true)
    .AllowAnyHeader()
    .AllowAnyMethod()
    .AllowCredentials()));

builder.Services.AddControllers()
    .ConfigureApiBehaviorOptions(o => o.InvalidModelStateResponseFactory = ModelStateErrorResponse.Create);

// Swagger chỉ bật ở máy dev (xem cuối file): /swagger liệt kê mọi API, nút Authorize nhận token lấy từ /api/auth/login.
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(o =>
{
    o.SwaggerDoc("v1", new OpenApiInfo { Title = "MSMS API", Version = "v1" });
    o.CustomSchemaIds(t => t.FullName!.Replace('+', '.'));   // DTO trùng tên ở các module khác nhau
    o.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT",
        Description = "Dán token (trường \"token\") nhận được từ POST /api/auth/login.",
    });
    o.AddSecurityRequirement(doc => new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference("Bearer", doc)] = [] });
});

var app = builder.Build();

// Bản triển khai chép web đã build (web/dist) vào wwwroot nên một site IIS phục vụ cả web lẫn /api, /signalr.
// Ở máy dev không có wwwroot/index.html: web chạy bằng Vite như cũ.
var servesWeb = File.Exists(Path.Combine(app.Environment.WebRootPath ?? Path.Combine(app.Environment.ContentRootPath, "wwwroot"), "index.html"));
// index.html luôn hỏi lại server (no-cache) để deploy xong là mọi máy thấy bản mới; file trong /assets có mã băm trong tên nên giữ lâu.
var webFiles = new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        if (ctx.File.Name == "index.html") ctx.Context.Response.Headers.CacheControl = "no-cache";
        else if (ctx.Context.Request.Path.StartsWithSegments("/assets")) ctx.Context.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
    },
};

app.UseMiddleware<ExceptionMiddleware>();
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(o => o.DocumentTitle = "MSMS API");
}
if (servesWeb)
{
    app.UseDefaultFiles();
    app.UseStaticFiles(webFiles);
}
app.UseCors();
app.UseAuthentication();
app.UseMiddleware<AccountStatusMiddleware>();
app.UseAuthorization();
app.UseRateLimiter();
app.MapControllers();

// Đăng ký SignalR Hub route
// COM-4.8.6: Token được truyền qua query string: /signalr?access_token=...
app.MapHub<CommunicationHub>("/signalr", o => o.CloseOnAuthenticationExpiration = true);

if (servesWeb)
{
    // Đường dẫn của web (vd. /students khi bấm F5) trả index.html để React Router xử lý; /api sai đường dẫn vẫn là 404 chứ không ra trang web.
    // index.html là vỏ trang (chưa có dữ liệu) nên mở được khi chưa đăng nhập, khác chính sách mặc định bắt đăng nhập của API.
    app.MapFallback("/api/{**path}", () => Results.NotFound()).AllowAnonymous();
    app.MapFallbackToFile("index.html", webFiles).AllowAnonymous();
}

if (app.Environment.IsDevelopment())
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<MsmsDbContext>();
    var clock = scope.ServiceProvider.GetRequiredService<IClock>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    // Seed:Demo=true (biến môi trường Seed__Demo) thì chỉ tạo School Admin demo thay cho dữ liệu mẫu đầy đủ.
    if (app.Configuration.GetValue<bool>("Seed:Demo")) await DemoSeeder.RunAsync(db, clock, logger);
    else await DevSeeder.RunAsync(db, clock, logger);
}

// Mục lục sách giáo khoa cần có ở mọi môi trường (khác dữ liệu mẫu chỉ dành cho Development).
using (var scope = app.Services.CreateScope())
{
    await TextbookSeeder.RunAsync(
        scope.ServiceProvider.GetRequiredService<MsmsDbContext>(),
        app.Environment.ContentRootPath,
        scope.ServiceProvider.GetRequiredService<ILogger<Program>>());
}

app.Run();
