using Microsoft.EntityFrameworkCore;
using MiniAccounting.Data;
using MiniAccounting.Services;

// Npgsql: DateTime (Kind Local/Unspecified) '' timestamp without time zone (khong phai timestamptz)
AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

var builder = WebApplication.CreateBuilder(args);

var port = Environment.GetEnvironmentVariable("PORT") ?? "8080";
builder.WebHost.UseUrls($"http://0.0.0.0:{port}");

var conn = Environment.GetEnvironmentVariable("CONNECTION_STRING")
    ?? builder.Configuration.GetConnectionString("DefaultConnection") ?? "Data Source=miniacc.db";
builder.Services.AddDbContext<AppDbContext>(o =>
{
    if (DbUtil.IsPostgres(conn)) o.UseNpgsql(DbUtil.ToNpgsql(conn));
    else o.UseSqlite(conn);
});
builder.Services.AddScoped<IAccountingService, AccountingService>();
builder.Services.AddControllersWithViews();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
    await Seeder.SeedAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>());

app.UseStaticFiles();
app.MapGet("/healthz", () => "ok");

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

app.Run();

record SaleDto(string? Customer, decimal NetAmount, decimal VatAmount, string? RefNo);
