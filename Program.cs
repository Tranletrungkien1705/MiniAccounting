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
builder.Services.AddScoped<IExportService, ExportService>();
builder.Services.AddHttpClient();
var ssoAuthority = Environment.GetEnvironmentVariable("SSO_AUTHORITY") ?? "https://minisso.onrender.com";
var ssoClientSecret = Environment.GetEnvironmentVariable("SSO_CLIENT_SECRET") ?? "service-secret-demo";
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
builder.Services.AddAuthorization();
builder.Services.AddSingleton<IVinaCopilotTool, CheckAccountBalanceTool>();
builder.Services.AddSingleton<IVinaCopilotTool, GetFinancialKpiSummaryTool>();
builder.Services.AddSingleton<IVinaCopilotTool, CreateJournalEntryDraftTool>();
builder.Services.AddSingleton<IVinaCopilotTool, CheckPeriodCloseStatusTool>();
builder.Services.AddVinaCorePlatform(opts =>
{
    opts.ConnectionString = DbUtil.IsPostgres(conn) ? DbUtil.ToNpgsql(conn) : conn;
    opts.SystemCode = "MiniAccounting";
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
builder.Services.AddControllers();

var app = builder.Build();

if (DbUtil.IsPostgres(conn))
{
    app.Lifetime.ApplicationStarted.Register(() => _ = Task.Run(async () =>
    {
        try
        {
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
app.UseAuthentication();
app.UseAuthorization();

// Multi-tenant: X-Api-Key -> OrgId
app.Use(async (ctx, next) =>
{
    var key = ctx.Request.Headers["X-Api-Key"].FirstOrDefault();
    if (!string.IsNullOrWhiteSpace(key))
    {
        using var lookup = app.Services.CreateScope();
        var ldb = lookup.ServiceProvider.GetRequiredService<AppDbContext>();
        var org = await ldb.Orgs.FirstOrDefaultAsync(o => o.ApiKey == key);
        if (org != null) ctx.RequestServices.GetRequiredService<ITenantContext>().OrgId = org.Id;
    }
    await next();
});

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

app.MapPost("/api/post-sale", async (SaleDto dto, IAccountingService acc) =>
{
    if (dto.NetAmount <= 0) return Results.BadRequest(new { error = "netAmount phải > 0" });
    var id = await acc.PostSaleAsync(string.IsNullOrWhiteSpace(dto.Customer) ? "Khách lẻ" : dto.Customer!,
        dto.NetAmount, dto.VatAmount, dto.RefNo, "minidms");
    var e = await acc.GetEntryAsync(id);
    return Results.Ok(new { id, entryNo = e?.EntryNo });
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
    o.LegacyPasswordClientSecret = ssoClientSecret;
});
app.UseVinaCorePlatform();
app.MapFallbackToFile("index.html");

app.Run();

record SaleDto(string? Customer, decimal NetAmount, decimal VatAmount, string? RefNo);
record RegisterOrgDto(string Name);
