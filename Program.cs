using Microsoft.EntityFrameworkCore;
using MiniAccounting.Data;
using MiniAccounting.Services;
using QuestPDF.Infrastructure;
using Serilog;

// Npgsql: DateTime (Kind Local/Unspecified) '' timestamp without time zone (khong phai timestamptz)
AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
QuestPDF.Settings.License = LicenseType.Community;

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
builder.Services.AddScoped<ITenantContext, TenantContext>();   // multi-tenant: ngữ cảnh org/request
builder.Services.AddScoped<IAccountingService, AccountingService>();
builder.Services.AddScoped<IExportService, ExportService>();
builder.Services.AddFleetObs();
builder.Services.AddControllersWithViews();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
    await Seeder.SeedAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>());

app.UseFleetObs();
FleetObs.ReportLicense(Environment.GetEnvironmentVariable("SSO_AUTHORITY") ?? "https://minisso.onrender.com", "miniaccounting");

// Multi-tenant: X-Api-Key → OrgId (đặt TRƯỚC khi AppDbContext của request được dựng, dùng scope tra cứu riêng).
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

app.UseDefaultFiles();
app.UseStaticFiles();
app.MapGet("/healthz", () => "ok");

// Đăng ký tổ chức mới (nhận khách): tạo Org + seed hệ thống TK riêng → dùng ngay, dữ liệu cô lập.
app.MapPost("/api/orgs/register", async (RegisterOrgDto dto, AppDbContext db) =>
{
    if (string.IsNullOrWhiteSpace(dto.Name)) return Results.BadRequest(new { error = "Cần Name." });
    var apiKey = "acc_" + Guid.NewGuid().ToString("N");
    var org = new MiniAccounting.Models.Org { Name = dto.Name.Trim(), ApiKey = apiKey };
    db.Orgs.Add(org);
    await db.SaveChangesAsync();
    await Seeder.SeedChartForOrgAsync(db, org.Id);   // hệ thống TK chuẩn cho tổ chức mới
    return Results.Ok(new { orgId = org.Id, apiKey, note = "Gửi header X-Api-Key khi gọi API để dữ liệu cô lập." });
});

// API nhận bút toán bán hàng từ hệ thống ngoài (MiniDMS) — tự sinh Nợ131/Có511/Có3331.
app.MapPost("/api/post-sale", async (SaleDto dto, IAccountingService acc) =>
{
    if (dto.NetAmount <= 0) return Results.BadRequest(new { error = "netAmount phải > 0" });
    var id = await acc.PostSaleAsync(string.IsNullOrWhiteSpace(dto.Customer) ? "Khách lẻ" : dto.Customer!,
        dto.NetAmount, dto.VatAmount, dto.RefNo, "minidms");
    var e = await acc.GetEntryAsync(id);
    return Results.Ok(new { id, entryNo = e?.EntryNo });
});

app.MapControllerRoute(name: "default", pattern: "{controller=Home}/{action=Index}/{id?}");
app.MapFallbackToFile("index.html");

app.Run();

record SaleDto(string? Customer, decimal NetAmount, decimal VatAmount, string? RefNo);
record RegisterOrgDto(string Name);
