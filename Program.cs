using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using MiniAccounting.Data;
using MiniAccounting.Services;
using Serilog;
using VinaCore.Core;
using VinaCore.Core.Auth;
using VinaCore.Core.Copilot;

LowMemPdfWriter.EnsureFontResolver();
JwtSecurityTokenHandler.DefaultMapInboundClaims = false;
AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

FleetObs.ConfigureLogger("miniaccounting");
var builder = WebApplication.CreateBuilder(args);
builder.Host.UseSerilog();

var port = Environment.GetEnvironmentVariable("PORT") ?? "8080";
builder.WebHost.UseUrls($"http://0.0.0.0:{port}");

var conn = Environment.GetEnvironmentVariable("CONNECTION_STRING")
    ?? builder.Configuration.GetConnectionString("DefaultConnection") ?? "Data Source=miniacc.db";
builder.Services.AddDbContext<AppDbContext>(o =>
{
    if (DbUtil.IsPostgres(conn)) o.UseNpgsql(DbUtil.ToNpgsql(conn));
    else o.UseSqlite(conn);
});
builder.Services.AddScoped<ITenantContext, TenantContext>();
builder.Services.AddScoped<IAccountingService, AccountingService>();
builder.Services.AddScoped<IEnterpriseModulesService, EnterpriseModulesService>();
builder.Services.AddScoped<IDunningAutomationService, DunningAutomationService>();
builder.Services.AddScoped<IRecurringBillingService, RecurringBillingService>();
builder.Services.AddScoped<IExportService, ExportService>();
builder.Services.AddHostedService<OverdueReminderWorker>();
builder.Services.AddHostedService<AutoRenewalWorker>();
builder.Services.AddSingleton(new MiniAccounting.Controllers.DunningChaseStore(DbUtil.IsPostgres(conn) ? DbUtil.ToNpgsql(conn) : conn));
builder.Services.AddSingleton(new MiniAccounting.Controllers.Vat01CrossCheckStore(DbUtil.IsPostgres(conn) ? DbUtil.ToNpgsql(conn) : conn));
builder.Services.AddHttpClient();
var ssoAuthority = (Environment.GetEnvironmentVariable("SSO_AUTHORITY")
    ?? throw new InvalidOperationException("Missing required environment variable SSO_AUTHORITY (MiniSSO base URL).")).TrimEnd('/');
if (Uri.TryCreate(ssoAuthority, UriKind.Absolute, out var ssoUri) && string.Equals(ssoUri.Host, "minisso" + ".onrender.com", StringComparison.OrdinalIgnoreCase))
{
    ssoAuthority = "https://minisso-pw2f.onrender.com";
    Environment.SetEnvironmentVariable("SSO_AUTHORITY", ssoAuthority);
}
var ssoClientSecret = Environment.GetEnvironmentVariable("SSO_CLIENT_SECRET");
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
{
    o.Authority = ssoAuthority;
    o.RequireHttpsMetadata = ssoAuthority.StartsWith("https");
    o.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidIssuer = ssoAuthority,
        ValidateAudience = false,
        ValidateLifetime = true,
        NameClaimType = "name",
        RoleClaimType = "role"
    };
    o.Events = new JwtBearerEvents
    {
        OnMessageReceived = ctx =>
        {
            if (string.IsNullOrEmpty(ctx.Token) && ctx.Request.Cookies.TryGetValue("vc_access_token", out var cookieToken))
                ctx.Token = cookieToken;
            return Task.CompletedTask;
        }
    };
});
static bool IsAnonymousPath(PathString p)
{
    var s = p.Value ?? "/";
    if (!s.StartsWith("/api/", StringComparison.OrdinalIgnoreCase) && !s.Equals("/api", StringComparison.OrdinalIgnoreCase)) return true; // static / SPA fallback
    return s.StartsWith("/api/auth/", StringComparison.OrdinalIgnoreCase)
        || s.StartsWith("/api/v1/auth/", StringComparison.OrdinalIgnoreCase)
        || s.Equals("/api/auth", StringComparison.OrdinalIgnoreCase)
        || s.Equals("/api/v1/auth", StringComparison.OrdinalIgnoreCase)
        || s.StartsWith("/api/v1/consent/", StringComparison.OrdinalIgnoreCase)
        || s.Equals("/api/v1/consent", StringComparison.OrdinalIgnoreCase)
        || s.StartsWith("/api/v1/copilot/", StringComparison.OrdinalIgnoreCase)
        || s.Equals("/api/v1/copilot", StringComparison.OrdinalIgnoreCase);
}
static bool IsAnonymousHttp(HttpContext c)
{
    var s = c.Request.Path.Value ?? "/";
    return s.Equals("/health", StringComparison.OrdinalIgnoreCase)
        || s.Equals("/healthz", StringComparison.OrdinalIgnoreCase)
        || IsAnonymousPath(c.Request.Path);
}
var securedPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
    .RequireAssertion(ac =>
    {
        if (ac.User.Identity?.IsAuthenticated == true) return true;
        var http = ac.Resource as HttpContext
            ?? (ac.Resource as Microsoft.AspNetCore.Mvc.Filters.AuthorizationFilterContext)?.HttpContext;
        if (http == null) return false;
        if (http.Items.TryGetValue("ApiKeyOrgVerified", out var v) && v is true) return true;
        return IsAnonymousHttp(http);
    }).Build();
builder.Services.AddAuthorization(o =>
{
    o.DefaultPolicy = securedPolicy;
    o.FallbackPolicy = securedPolicy;
});
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    // Có gửi cookie nên chỉ nhận đúng trang của app; máy lập trình chỉ khi không phải Production.
    .SetIsOriginAllowed(origin => origin == "https://miniaccounting-ezw7.onrender.com"
        || (!builder.Environment.IsProduction() && Uri.TryCreate(origin, UriKind.Absolute, out var u) && (u.Host is "localhost" or "127.0.0.1")))
    .AllowAnyHeader().AllowAnyMethod().AllowCredentials()));
builder.Services.AddSingleton<IVinaCopilotTool, CheckAccountBalanceTool>();
builder.Services.AddSingleton<IVinaCopilotTool, GetFinancialKpiSummaryTool>();
builder.Services.AddSingleton<IVinaCopilotTool, CreateJournalEntryDraftTool>();
builder.Services.AddSingleton<IVinaCopilotTool, CheckPeriodCloseStatusTool>();
builder.Services.AddVinaCorePlatform(opts =>
{
    opts.ConnectionString = DbUtil.IsPostgres(conn) ? DbUtil.ToNpgsql(conn) : conn;
    opts.SystemCode = "MiniAccounting";
    opts.ReadOnlyPostPaths = ["/api/v1/export/table.xlsx", "/api/v1/export/table.pdf"]; // chỉ tính và xuất, không ghi dữ liệu
    opts.GeminiModel = Environment.GetEnvironmentVariable("GEMINI_MODEL") ?? VinaGeminiOpenAiClient.DefaultGeminiModel;
    opts.ResolveActor = AccountingCopilotHelper.ResolveActor;
    opts.Persona = new VinaCopilotPersona(
        BotName: "AccountingCopilot",
        SystemCode: "MiniAccounting",
        RoleTitle: "Kế toán tổng hợp, Kế toán trưởng & Admin",
        WelcomeMessage: "Xin chào! Tôi là AccountingCopilot (Gemini 3.5 Flash AI) — trợ lý Kế toán Tổng hợp TT133/TT200 theo luồng khóa sổ 7 bước. Tôi có thể kiểm tra số dư TK 111/112/131/331/511, tổng hợp KPI B02-DN/VAT, rà soát checklist khóa sổ 9 bước hoặc lập bút toán nháp (qua Thẻ Xác Nhận).",
        SuggestedPrompts:
        [
            "Kiểm tra số dư tài khoản 111 112 131 331 511",
            "Tổng hợp KPI tài chính B02-DN và thuế GTGT",
            "Kiểm tra checklist khóa sổ kỳ kế toán 9 bước",
            "Lập bút toán nháp Nợ TK 642 Có TK 111 số tiền 3 triệu"
        ],
        SystemInstruction: "Bạn là AccountingCopilot — trợ lý AI nghiệp vụ Kế toán Tổng hợp & Kế toán trưởng (MiniAccounting) vận hành trên mô hình Gemini 3.5 Flash. Luôn đối chiếu số liệu từ Bảng cân đối phát sinh, B02-DN, VAT và yêu cầu Thẻ Xác Nhận trước khi ghi bút toán nháp.");
});
builder.Services.AddFleetObs();
builder.Services.AddControllers(o =>
{
    o.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
    o.Filters.Add(new Microsoft.AspNetCore.Mvc.Authorization.AuthorizeFilter(securedPolicy));
});

var app = builder.Build();

if (DbUtil.IsPostgres(conn))
{
    app.Lifetime.ApplicationStarted.Register(() => _ = Task.Run(async () =>
    {
        try
        {
            await using var startupLock = await VinaCore.Core.Data.VinaSafeMigrator.LockStartupAsync(conn, "miniaccounting");
            using var scope = app.Services.CreateScope();
            await Seeder.SeedAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>());
        }
        catch (Exception ex) { Log.Error(ex, "Background Neon seed error"); }
    }));
}
else
{
    using var scope = app.Services.CreateScope();
    await Seeder.SeedAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>());
}

var fwdOptions = new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
};
fwdOptions.KnownNetworks.Clear();
fwdOptions.KnownProxies.Clear();
app.UseForwardedHeaders(fwdOptions);

app.UseFleetObs();
FleetObs.ReportLicense(ssoAuthority, "miniaccounting");
app.UseCors();
app.UseAuthentication();

// Multi-tenant: X-Api-Key -> OrgId (must run before authorization)
app.Use(async (ctx, next) =>
{
    var key = ctx.Request.Headers["X-Api-Key"].FirstOrDefault();
    if (!string.IsNullOrWhiteSpace(key))
    {
        using var lookup = app.Services.CreateScope();
        var ldb = lookup.ServiceProvider.GetRequiredService<AppDbContext>();
        // Khóa mẫu nằm trong mã nguồn công khai: ngoài Development từ chối, kể cả khi còn trong DB.
        var org = !app.Environment.IsDevelopment() && string.Equals(key.Trim(), TenantContext.DefaultApiKey, StringComparison.OrdinalIgnoreCase)
            ? null
            : await ldb.Orgs.AsNoTracking().FirstOrDefaultAsync(o => o.ApiKey == key);
        if (org != null)
        {
            ctx.RequestServices.GetRequiredService<ITenantContext>().OrgId = org.Id;
            ctx.Items["ApiKeyOrgVerified"] = true;
        }
        else if (ctx.Request.Path.StartsWithSegments("/api") && !IsAnonymousPath(ctx.Request.Path))
        {
            ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await ctx.Response.WriteAsJsonAsync(new { error = "Invalid X-Api-Key" });
            return;
        }
    }
    if (ctx.User.Identity?.IsAuthenticated == true)
        ctx.RequestServices.GetRequiredService<ITenantContext>().UserName =
            ctx.User.FindFirst("email")?.Value ?? ctx.User.FindFirst("sub")?.Value;
    await next();
});
app.UseAuthorization();
app.Use(MiniAccounting.Services.AccountGate.InvokeAsync);
app.Use(MiniAccounting.Services.SessionTenant.InvokeAsync);

app.Use(async (ctx, next) =>
{
    if (ctx.Request.Path.Equals("/index.html", StringComparison.OrdinalIgnoreCase))
    {
        ctx.Response.Redirect("/" + ctx.Request.QueryString.Value, permanent: true);
        return;
    }
    await next();
});
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapGet("/healthz", () => "ok");

app.MapPost("/api/orgs/register", async (RegisterOrgDto dto, AppDbContext db) =>
{
    if (string.IsNullOrWhiteSpace(dto.Name)) return Results.BadRequest(new { error = "Cần Name." });
    var apiKey = "acc_" + Guid.NewGuid().ToString("N");
    var org = new MiniAccounting.Models.Org { Name = dto.Name.Trim(), ApiKey = apiKey };
    db.Orgs.Add(org);
    await db.SaveChangesAsync();
    await Seeder.SeedChartForOrgAsync(db, org.Id);
    return Results.Ok(new { orgId = org.Id, apiKey, note = "Gửi header X-Api-Key khi gọi API để dữ liệu cô lập." });
});

app.MapPost("/api/post-sale", async (SaleDto dto, IAccountingService acc, ICache cache, ITenantContext tenant) =>
{
    if (dto.NetAmount <= 0) return Results.BadRequest(new { error = "netAmount phải > 0" });
    try
    {
        var id = await acc.PostSaleAsync(string.IsNullOrWhiteSpace(dto.Customer) ? "Khách lẻ" : dto.Customer!,
            dto.NetAmount, dto.VatAmount, dto.RefNo, "minidms");
        await cache.RemoveByPrefixAsync($"acc:dash:{tenant.OrgId}");
        var e = await acc.GetEntryAsync(id);
        return Results.Ok(new { id, entryNo = e?.EntryNo });
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});

app.MapControllers();
app.MapGet("/api/whoami", (ClaimsPrincipal u) => Results.Ok(new
{
    app = "miniaccounting",
    sub = u.FindFirst("sub")?.Value,
    name = u.Identity?.Name ?? u.FindFirst("name")?.Value,
    email = u.FindFirst("email")?.Value,
    tenant = u.FindFirst("tenant")?.Value,
    roles = u.FindAll("role").Select(c => c.Value)
})).RequireAuthorization();
app.MapVinaSsoAuthEndpoints(o =>
{
    o.Authority = ssoAuthority;
    if (!string.IsNullOrWhiteSpace(ssoClientSecret)) o.LegacyPasswordClientSecret = ssoClientSecret;
});
app.UseVinaCorePlatform();
app.MapFallbackToFile("index.html");

app.Run();

record SaleDto(string? Customer, decimal NetAmount, decimal VatAmount, string? RefNo);
record RegisterOrgDto(string Name);
