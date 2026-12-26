using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using WebChamThi.API.Data;
using WebChamThi.API.Hubs;
using WebChamThi.API.Services;
using WebChamThi.API.Services.AI;
using WebChamThi.API.Services.Grading;
using WebChamThi.API.Services.Storage;
using WebChamThi.API.Workers;

var builder = WebApplication.CreateBuilder(args);
var sandboxRunnerEnabled = builder.Configuration.GetValue<bool>("SandboxRunner:Enabled");

// Giới hạn upload file tối đa 1GB
const long MaxUploadBytes = 1L * 1024 * 1024 * 1024;
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = MaxUploadBytes);
builder.Services.Configure<FormOptions>(options => options.MultipartBodyLengthLimit = MaxUploadBytes);

// Add services to the container.
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection"),
        sql =>
        {
            sql.EnableRetryOnFailure(maxRetryCount: 5, maxRetryDelay: TimeSpan.FromSeconds(10), errorNumbersToAdd: null);
            sql.CommandTimeout(30);
        }));

builder.Services.AddControllers();
builder.Services.AddHttpClient();
builder.Services.AddHttpClient("SandboxRunner", client =>
{
    client.Timeout = TimeSpan.FromSeconds(60);
});
builder.Services.AddSignalR();
builder.Services.AddHealthChecks();

// Rate Limiting chống spam / quá tải lúc cao điểm (hỗ trợ 40-50+ SV chung IP phòng máy)
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, token) =>
    {
        context.HttpContext.Response.ContentType = "text/plain; charset=utf-8";
        await context.HttpContext.Response.WriteAsync(
            "Hệ thống đang giới hạn tần suất yêu cầu. Vui lòng thử lại sau ít giây.", token);
    };

    // Global limit: đã đăng nhập -> 120 req/phút/UserId; khách ẩn danh -> 600 req/phút/IP (tránh khóa cả phòng thi chung Wi-Fi)
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
    {
        var uid = ctx.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!string.IsNullOrEmpty(uid))
        {
            return RateLimitPartition.GetFixedWindowLimiter(
                $"user:{uid}",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 120,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0
                });
        }

        return RateLimitPartition.GetFixedWindowLimiter(
            $"ip:{ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown"}",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 600,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            });
    });

    // Policy riêng cho nộp bài: tối đa 6 lần/phút theo UserId (chạy sau UseAuthentication nên không bị gộp chung IP)
    options.AddPolicy("SubmitPolicy", ctx =>
        RateLimitPartition.GetFixedWindowLimiter(
            ctx.User?.FindFirstValue(ClaimTypes.NameIdentifier) ?? ctx.Connection.RemoteIpAddress?.ToString() ?? "anon",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 6,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));

    // Policy đăng nhập/đăng ký: 120 req/phút/IP để 50 SV cùng phòng thi đăng nhập đồng thời không bị 429
    options.AddPolicy("AuthPolicy", ctx =>
        RateLimitPartition.GetFixedWindowLimiter(
            ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 120,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
});
builder.Services.AddSingleton<SubmissionQueue>();
builder.Services.AddSingleton<JwtTokenService>();
builder.Services.AddScoped<DataScopeService>();
builder.Services.AddSingleton<TestCaseStorageService>();
builder.Services.AddSingleton<PlagiarismService>();
builder.Services.AddSingleton<AiCodeDetectorService>();
builder.Services.AddSingleton<SqlGraderService>();
builder.Services.AddSingleton<TestCaseSuggestionService>();
builder.Services.AddSingleton<DockerCodeRunner>(sp => new DockerCodeRunner(
    sp.GetRequiredService<TestCaseStorageService>(),
    sp.GetRequiredService<IConfiguration>(),
    sp.GetRequiredService<IHttpClientFactory>()));
builder.Services.AddSingleton<IAiGraderService, AiGraderService>();
if (!sandboxRunnerEnabled)
    builder.Services.AddHostedService<SubmissionWorker>();

var authBuilder = builder.Services.AddAuthentication(options =>
{
    // Mặc định dùng JWT cho API
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    // Cookie dùng cho OAuth callback (sign-in tạm thời)
    options.DefaultSignInScheme = "ExternalCookies";
})
.AddCookie("ExternalCookies", options =>
{
    options.Cookie.Name = "WebChamThi.External";
    options.Cookie.HttpOnly = true;
    options.ExpireTimeSpan = TimeSpan.FromMinutes(10);
})
.AddJwtBearer(options =>
{
    var jwtKey = builder.Configuration["Jwt:Key"] ?? "";
    if (!sandboxRunnerEnabled && builder.Environment.IsProduction() &&
        (jwtKey.Length < 32 || jwtKey.StartsWith("DEV_ONLY_", StringComparison.OrdinalIgnoreCase) || jwtKey.StartsWith("REPLACE_VIA_", StringComparison.OrdinalIgnoreCase)))
    {
        throw new InvalidOperationException("JWT_KEY production chưa được cấu hình an toàn (tối thiểu 32 ký tự).");
    }
    var effectiveKey = jwtKey.Length >= 16 ? jwtKey : "SANDBOX_RUNNER_UNUSED_PLACEHOLDER_KEY_32CHARS";

    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = builder.Configuration["Jwt:Issuer"],
        ValidAudience = builder.Configuration["Jwt:Audience"],
        IssuerSigningKey = new SymmetricSecurityKey(
            Encoding.UTF8.GetBytes(effectiveKey))
    };
    // Cho phép SignalR truyền token qua query string
    options.Events = new JwtBearerEvents
    {
        OnMessageReceived = ctx =>
        {
            var path = ctx.HttpContext.Request.Path;
            var token = ctx.Request.Query["access_token"];
            if (!string.IsNullOrEmpty(token) && path.StartsWithSegments("/hubs"))
                ctx.Token = token;
            return Task.CompletedTask;
        }
    };
});

if (!sandboxRunnerEnabled)
{
    var googleClientId = builder.Configuration["Authentication:Google:ClientId"];
    var googleClientSecret = builder.Configuration["Authentication:Google:ClientSecret"];
    if (!string.IsNullOrWhiteSpace(googleClientId) && !string.IsNullOrWhiteSpace(googleClientSecret))
    {
        authBuilder.AddGoogle(options =>
        {
            options.ClientId = googleClientId;
            options.ClientSecret = googleClientSecret;
            options.CallbackPath = "/signin-google";
            options.SignInScheme = "ExternalCookies";
        });
    }

    var msClientId = builder.Configuration["Authentication:Microsoft:ClientId"];
    var msClientSecret = builder.Configuration["Authentication:Microsoft:ClientSecret"];
    if (!string.IsNullOrWhiteSpace(msClientId) && !string.IsNullOrWhiteSpace(msClientSecret))
    {
        authBuilder.AddMicrosoftAccount(options =>
        {
            options.ClientId = msClientId;
            options.ClientSecret = msClientSecret;
            options.CallbackPath = "/signin-microsoft";
            options.SignInScheme = "ExternalCookies";
        });
    }
}
builder.Services.AddAuthorization();

builder.Services.AddCors(options =>
{
    options.AddPolicy("Frontend", policy =>
        policy.WithOrigins("http://localhost:5173")
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials());
});

// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// Xử lý lỗi thống nhất toàn cục
app.UseExceptionHandler(errApp =>
{
    errApp.Run(async context =>
    {
        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        context.Response.ContentType = "application/json; charset=utf-8";
        await context.Response.WriteAsJsonAsync(new
        {
            error = "Đã xảy ra lỗi hệ thống. Vui lòng thử lại sau.",
            traceId = context.TraceIdentifier
        });
    });
});

// Đọc IP thật & giao thức HTTPS từ Caddy / Nginx / Load Balancer
var forwardedOpts = new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
};
forwardedOpts.KnownNetworks.Clear();
forwardedOpts.KnownProxies.Clear();
app.UseForwardedHeaders(forwardedOpts);

app.UseCors("Frontend");
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

// Serve React SPA (wwwroot) — dùng khi build production
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapHealthChecks("/health");
app.MapControllers();
app.MapHub<GradingHub>("/hubs/grading");

// SPA fallback: trả index.html cho mọi route không khớp API
app.MapFallbackToFile("index.html");

// Tự động tạo tài khoản, môn học, lớp học và ngân hàng câu hỏi mẫu nếu DB trống
if (!sandboxRunnerEnabled)
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();

    if (app.Environment.IsDevelopment() || builder.Configuration.GetValue<bool>("SeedDemoData"))
        await DbSeeder.SeedAsync(db);
}

app.Run();
