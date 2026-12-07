using Microsoft.AspNetCore.Mvc;
using MiniAccounting.Data;
using MiniAccounting.Models;
using MiniAccounting.Services;

namespace MiniAccounting.Controllers;

/// <summary>
/// API JSON cho SPA React. DTO phẳng. Dashboard cache Redis 20s theo tenant (X-Cache).
/// Kế toán kép TT133: định khoản Nợ=Có, sổ cái, bảng cân đối phát sinh, KQKD (B02), CĐKT (B01 tự cân), kết chuyển 911→421.
/// </summary>
[ApiController]
[Route("api/v1")]
[Produces("application/json")]
public class ApiV1Controller(IAccountingService acc, IExportService export, ICache cache, ITenantContext tenant) : ControllerBase
{
    [HttpGet("dashboard")]
    public async Task<IActionResult> Dashboard()
    {
        var key = $"acc:dash:{tenant.OrgId}";
        var hit = await cache.GetAsync<DashDto>(key);
        if (hit != null) { Response.Headers["X-Cache"] = "HIT"; return Ok(hit); }
        var (revenue, expense, cash, receivable, entries) = await acc.DashboardAsync();
        var dto = new DashDto(revenue, expense, revenue - expense, cash, receivable, entries);
        await cache.SetAsync(key, dto, TimeSpan.FromSeconds(20));
        Response.Headers["X-Cache"] = "MISS";
        return Ok(dto);
    }

    [HttpGet("accounts")]
    public async Task<IActionResult> Accounts()
        => Ok((await acc.GetAccountsAsync()).Select(a => new { a.Code, a.Name, type = a.Type.ToString() }));

    [HttpGet("entries")]
    public async Task<IActionResult> Entries([FromQuery] DateTime? from, [FromQuery] DateTime? to)
        => Ok((await acc.GetEntriesAsync(from, to)).Select(e => new
        {
            e.Id, e.EntryNo, e.Date, e.Description, e.RefNo, e.CreatedBy, totalDebit = e.TotalDebit, lines = e.Lines.Count
        }));

    [HttpGet("entries/{id:int}")]
    public async Task<IActionResult> Entry(int id)
    {
        var e = await acc.GetEntryAsync(id);
        if (e == null) return NotFound(new { error = "Không tìm thấy bút toán." });
        return Ok(new
        {
            e.Id, e.EntryNo, e.Date, e.Description, e.RefNo, e.CreatedBy, totalDebit = e.TotalDebit, totalCredit = e.TotalCredit,
            lines = e.Lines.Select(l => new { l.AccountCode, l.Debit, l.Credit, l.Note })
        });
    }

    [HttpPost("entries")]
    public async Task<IActionResult> Post([FromBody] EntryReq r)
    {
        var entry = new JournalEntry
        {
            Date = r.Date == default ? DateTime.Today : r.Date, Description = r.Description ?? "", RefNo = r.RefNo, CreatedBy = "api",
            Lines = (r.Lines ?? new()).Where(l => !string.IsNullOrWhiteSpace(l.AccountCode)).Select(l => new JournalLine { AccountCode = l.AccountCode!, Debit = l.Debit, Credit = l.Credit, Note = l.Note }).ToList()
        };
        try
        {
            var id = await acc.PostAsync(entry);
            await cache.RemoveByPrefixAsync($"acc:dash:{tenant.OrgId}");
            return Ok(new { id });
        }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpPost("post-sale")]
    public async Task<IActionResult> PostSale([FromBody] SaleReq r)
    {
        try
        {
            var id = await acc.PostSaleAsync(r.Customer ?? "Khách lẻ", r.NetAmount, r.VatAmount, r.RefNo, "api");
            await cache.RemoveByPrefixAsync($"acc:dash:{tenant.OrgId}");
            return Ok(new { id });
        }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpGet("trial-balance")]
    public async Task<IActionResult> TrialBalance([FromQuery] DateTime? from, [FromQuery] DateTime? to)
        => Ok((await acc.TrialBalanceAsync(from, to)).Select(t => new { t.Code, t.Name, type = t.Type.ToString(), t.Debit, t.Credit, t.Balance }));

    [HttpGet("ledger/{code}")]
    public async Task<IActionResult> Ledger(string code, [FromQuery] DateTime? from, [FromQuery] DateTime? to)
    {
        var res = await acc.LedgerAsync(code, from, to);
        if (res == null) return NotFound(new { error = "Không tìm thấy tài khoản." });
        var (a, rows) = res.Value;
        return Ok(new { account = new { a.Code, a.Name }, rows = rows.Select(r => new { r.Date, r.EntryNo, r.Description, r.Debit, r.Credit, r.Running }) });
    }

    [HttpGet("income-statement")]
    public async Task<IActionResult> Income([FromQuery] DateTime? from, [FromQuery] DateTime? to)
    {
        var s = await acc.IncomeStatementAsync(from, to);
        return Ok(new { s.Revenue, s.Cogs, s.GrossProfit, s.FinRevenue, s.FinExpense, s.AdminExpense, s.NetProfit });
    }

    [HttpGet("balance-sheet")]
    public async Task<IActionResult> BalanceSheet([FromQuery] DateTime? asOf)
    {
        var b = await acc.BalanceSheetAsync(asOf);
        return Ok(new
        {
            assets = b.Assets.Select(x => new { x.Code, x.Name, x.Amount }), totalAssets = b.TotalAssets,
            liabilities = b.Liabilities.Select(x => new { x.Code, x.Name, x.Amount }), totalLiab = b.TotalLiab,
            equity = b.Equity.Select(x => new { x.Code, x.Name, x.Amount }), totalEquity = b.TotalEquity
        });
    }

    [HttpPost("closing")]
    public async Task<IActionResult> Closing()
    {
        try
        {
            var id = await acc.PostClosingAsync("api");
            await cache.RemoveByPrefixAsync($"acc:dash:{tenant.OrgId}");
            return Ok(new { id });
        }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpGet("export/ledger.xlsx")]
    [Produces("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")]
    public async Task<IActionResult> ExportLedgerXlsx([FromQuery] DateTime? from, [FromQuery] DateTime? to)
    {
        var bytes = await export.BuildLedgerWorkbookAsync(from, to);
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "so-ke-toan-tt133.xlsx");
    }

    [HttpGet("export/reports.pdf")]
    [Produces("application/pdf")]
    public async Task<IActionResult> ExportReportsPdf([FromQuery] DateTime? from, [FromQuery] DateTime? to)
    {
        var bytes = await export.BuildReportsPdfAsync(from, to);
        return File(bytes, "application/pdf", "bao-cao-tai-chinh-tt133.pdf");
    }

    [HttpGet("export/entries/{id:int}/voucher.pdf")]
    [Produces("application/pdf")]
    public async Task<IActionResult> ExportVoucherPdf(int id)
    {
        var bytes = await export.BuildVoucherPdfAsync(id);
        if (bytes == null) return NotFound(new { error = "Không tìm thấy bút toán." });
        return File(bytes, "application/pdf", $"phieu-ke-toan-{id}.pdf");
    }
}

public record DashDto(decimal Revenue, decimal Expense, decimal Profit, decimal Cash, decimal Receivable, int Entries);

public class LineReq { public string? AccountCode { get; set; } public decimal Debit { get; set; } public decimal Credit { get; set; } public string? Note { get; set; } }
public class EntryReq { public DateTime Date { get; set; } public string? Description { get; set; } public string? RefNo { get; set; } public List<LineReq>? Lines { get; set; } }
public class SaleReq { public string? Customer { get; set; } public decimal NetAmount { get; set; } public decimal VatAmount { get; set; } public string? RefNo { get; set; } }
