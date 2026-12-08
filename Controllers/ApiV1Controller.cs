using Microsoft.AspNetCore.Mvc;
using MiniAccounting.Data;
using MiniAccounting.Models;
using MiniAccounting.Services;

namespace MiniAccounting.Controllers;

/// <summary>
/// API JSON cho SPA React. DTO phẳng. Dashboard cache Redis 20s theo tenant (X-Cache).
/// Kế toán kép TT133 / TT200 / TT88: Draft -> Posted -> Reversed, AR/AP Matching &amp; Aging,
/// Bảng kê VAT 1331/3331, Khóa sổ kỳ kế toán, BCTC 6 cột CĐPS / B02-DN / B01-DN &amp; XML TT78/Hilo.
/// </summary>
[ApiController]
[Route("api/v1")]
[Produces("application/json")]
public class ApiV1Controller(IAccountingService acc, IExportService export, ICache cache, ITenantContext tenant) : ControllerBase
{
    [HttpGet("org")]
    public async Task<IActionResult> OrgInfo()
    {
        var org = await acc.GetCurrentOrgAsync();
        return Ok(org == null
            ? new { name = "VinaCore Accounting", taxCode = "0101234567", accountingRegime = "TT133", nonCashVatThreshold = 5_000_000m }
            : new { org.Id, org.Name, org.TaxCode, org.Address, org.AccountingRegime, org.NonCashVatThreshold });
    }

    [HttpPut("org/regime")]
    public async Task<IActionResult> UpdateRegime([FromBody] RegimeReq r)
    {
        try
        {
            var org = await acc.UpdateOrgRegimeAsync(r.AccountingRegime ?? "TT133", r.NonCashVatThreshold);
            return Ok(new { org.AccountingRegime, org.NonCashVatThreshold });
        }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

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

    // ==================== Chart of Accounts (TT133/TT200/TT88) ====================

    [HttpGet("accounts")]
    public async Task<IActionResult> Accounts()
        => Ok((await acc.GetAccountsAsync()).Select(a => new
        {
            a.Id, a.Code, a.Name, a.EnglishName, type = a.Type.ToString(),
            a.Nature, a.ParentCode, a.Level, a.AllowDirectPosting, a.RequirePartner, a.RequireCostCenter, a.Regime, a.IsActive
        }));

    [HttpPost("accounts")]
    public async Task<IActionResult> CreateAccount([FromBody] AccountReq r)
    {
        try
        {
            if (!Enum.TryParse<AccountType>(r.Type, true, out var accType))
                accType = AccountType.Asset;
            var created = await acc.CreateAccountAsync(new Account
            {
                Code = r.Code ?? "", Name = r.Name ?? "", EnglishName = r.EnglishName,
                Type = accType, Nature = r.Nature ?? "", ParentCode = r.ParentCode,
                Level = r.Level, AllowDirectPosting = r.AllowDirectPosting ?? true,
                RequirePartner = r.RequirePartner ?? false, RequireCostCenter = r.RequireCostCenter ?? false,
                Regime = r.Regime ?? "TT133", IsActive = r.IsActive ?? true
            });
            return Ok(created);
        }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpPut("accounts/{code}")]
    public async Task<IActionResult> UpdateAccount(string code, [FromBody] AccountReq r)
    {
        try
        {
            Enum.TryParse<AccountType>(r.Type, true, out var accType);
            var updated = await acc.UpdateAccountAsync(code, new Account
            {
                Name = r.Name ?? "", EnglishName = r.EnglishName,
                Type = accType, Nature = r.Nature ?? "", ParentCode = r.ParentCode,
                Level = r.Level, AllowDirectPosting = r.AllowDirectPosting ?? true,
                RequirePartner = r.RequirePartner ?? false, RequireCostCenter = r.RequireCostCenter ?? false,
                Regime = r.Regime ?? "TT133", IsActive = r.IsActive ?? true
            });
            return Ok(updated);
        }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpDelete("accounts/{code}")]
    public async Task<IActionResult> DeleteAccount(string code)
    {
        try { await acc.DeleteAccountAsync(code); return Ok(new { ok = true }); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    // ==================== Journal Entries & Approval Workflow ====================

    [HttpGet("entries")]
    public async Task<IActionResult> Entries([FromQuery] DateTime? from, [FromQuery] DateTime? to)
        => Ok((await acc.GetEntriesAsync(from, to)).Select(e => new
        {
            e.Id, e.EntryNo, e.Date, e.Description, e.RefNo, e.CreatedBy,
            e.Status, e.EntryType, e.ApprovedBy, e.ApprovedAt, e.ReversalOfEntryId, e.ReversedByEntryId,
            totalDebit = e.TotalDebit, lines = e.Lines.Count
        }));

    [HttpGet("entries/paged")]
    public async Task<IActionResult> EntriesPaged([FromQuery] DateTime? from, [FromQuery] DateTime? to,
        [FromQuery] string? status, [FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 15)
    {
        var paged = await acc.QueryEntriesAsync(from, to, status, search, page, pageSize);
        return Ok(new
        {
            paged.Total, paged.Page, paged.PageSize,
            items = paged.Items.Select(e => new
            {
                e.Id, e.EntryNo, e.Date, e.Description, e.RefNo, e.CreatedBy,
                e.Status, e.EntryType, e.ApprovedBy, e.ApprovedAt, e.ReversalOfEntryId, e.ReversedByEntryId,
                totalDebit = e.TotalDebit, lines = e.Lines.Count
            })
        });
    }

    [HttpGet("entries/{id:int}")]
    public async Task<IActionResult> Entry(int id)
    {
        var e = await acc.GetEntryAsync(id);
        if (e == null) return NotFound(new { error = "Không tìm thấy bút toán." });
        return Ok(new
        {
            e.Id, e.EntryNo, e.Date, e.Description, e.RefNo, e.CreatedBy,
            e.Status, e.EntryType, e.ApprovedBy, e.ApprovedAt, e.PostedAt, e.RejectReason,
            e.ReversalOfEntryId, e.ReversedByEntryId,
            totalDebit = e.TotalDebit, totalCredit = e.TotalCredit,
            lines = e.Lines.Select(l => new { l.AccountCode, l.Debit, l.Credit, l.Note, l.PartnerId, l.CostCenterId })
        });
    }

    [HttpPost("entries")]
    public async Task<IActionResult> Post([FromBody] EntryReq r)
    {
        var entry = MapEntryReq(r);
        try
        {
            if (r.SaveAsDraft)
            {
                var draft = await acc.CreateDraftAsync(entry, r.SubmitForApproval);
                return Ok(new { id = draft.Id, entryNo = draft.EntryNo, status = draft.Status });
            }
            var id = await acc.PostAsync(entry);
            await cache.RemoveByPrefixAsync($"acc:dash:{tenant.OrgId}");
            return Ok(new { id });
        }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpPost("entries/draft")]
    public async Task<IActionResult> CreateDraft([FromBody] EntryReq r)
    {
        try
        {
            var draft = await acc.CreateDraftAsync(MapEntryReq(r), r.SubmitForApproval);
            return Ok(new { id = draft.Id, entryNo = draft.EntryNo, status = draft.Status });
        }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpPost("entries/{id:int}/submit")]
    public async Task<IActionResult> SubmitEntry(int id, [FromBody] ActorReq? r)
    {
        try
        {
            var e = await acc.SubmitEntryAsync(id, r?.Actor ?? "general_acc");
            return Ok(new { e.Id, e.EntryNo, e.Status });
        }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpPost("entries/{id:int}/approve")]
    public async Task<IActionResult> ApproveEntry(int id, [FromBody] ActorReq? r)
    {
        try
        {
            var e = await acc.ApproveEntryAsync(id, r?.Actor ?? "chief_acc");
            await cache.RemoveByPrefixAsync($"acc:dash:{tenant.OrgId}");
            return Ok(new { e.Id, e.EntryNo, e.Status, e.ApprovedBy });
        }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpPost("entries/{id:int}/reject")]
    public async Task<IActionResult> RejectEntry(int id, [FromBody] ReasonReq? r)
    {
        try
        {
            var e = await acc.RejectEntryAsync(id, r?.Actor ?? "chief_acc", r?.Reason ?? "");
            return Ok(new { e.Id, e.EntryNo, e.Status, e.RejectReason });
        }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpPost("entries/{id:int}/reverse")]
    public async Task<IActionResult> ReverseEntry(int id, [FromBody] ReasonReq? r)
    {
        try
        {
            var rev = await acc.ReverseEntryAsync(id, r?.Actor ?? "chief_acc", r?.Reason);
            await cache.RemoveByPrefixAsync($"acc:dash:{tenant.OrgId}");
            return Ok(new { reversalId = rev.Id, reversalEntryNo = rev.EntryNo });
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

    // ==================== Reports & Financial Statements ====================

    [HttpGet("trial-balance")]
    public async Task<IActionResult> TrialBalance([FromQuery] DateTime? from, [FromQuery] DateTime? to)
        => Ok((await acc.TrialBalanceAsync(from, to)).Select(t => new
        {
            t.Code, t.Name, type = t.Type.ToString(), t.Debit, t.Credit, t.Balance,
            t.OpeningDebit, t.OpeningCredit, t.ClosingDebit, t.ClosingCredit
        }));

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
        return Ok(new
        {
            s.Revenue, s.Deductions, s.NetRevenue, s.Cogs, s.GrossProfit,
            s.FinRevenue, s.FinExpense, s.SellingExpense, s.AdminExpense,
            s.OperatingProfit, s.OtherIncome, s.OtherExpense, s.ProfitBeforeTax,
            s.CitExpense, s.NetProfit
        });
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
    public async Task<IActionResult> Closing([FromQuery] int? fiscalPeriodId = null)
    {
        try
        {
            var id = await acc.PostClosingAsync("chief_acc", fiscalPeriodId);
            await cache.RemoveByPrefixAsync($"acc:dash:{tenant.OrgId}");
            return Ok(new { id });
        }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    // ==================== Master Data: Partners, Cost Centers, Fiscal Periods ====================

    [HttpGet("partners")]
    public async Task<IActionResult> ListPartners([FromQuery] string? group, [FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 15)
        => Ok(await acc.QueryPartnersAsync(group, search, page, pageSize));

    [HttpPost("partners")]
    public async Task<IActionResult> CreatePartner([FromBody] Partner input)
    {
        try { return Ok(await acc.SavePartnerAsync(input)); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpPut("partners/{id:int}")]
    public async Task<IActionResult> UpdatePartner(int id, [FromBody] Partner input)
    {
        try { input.Id = id; return Ok(await acc.SavePartnerAsync(input)); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpDelete("partners/{id:int}")]
    public async Task<IActionResult> DeletePartner(int id)
    {
        try { await acc.DeletePartnerAsync(id); return Ok(new { ok = true }); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpGet("cost-centers")]
    public async Task<IActionResult> ListCostCenters([FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 15)
        => Ok(await acc.QueryCostCentersAsync(search, page, pageSize));

    [HttpPost("cost-centers")]
    public async Task<IActionResult> CreateCostCenter([FromBody] CostCenter input)
    {
        try { return Ok(await acc.SaveCostCenterAsync(input)); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpPut("cost-centers/{id:int}")]
    public async Task<IActionResult> UpdateCostCenter(int id, [FromBody] CostCenter input)
    {
        try { input.Id = id; return Ok(await acc.SaveCostCenterAsync(input)); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpDelete("cost-centers/{id:int}")]
    public async Task<IActionResult> DeleteCostCenter(int id)
    {
        try { await acc.DeleteCostCenterAsync(id); return Ok(new { ok = true }); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpGet("fiscal-periods")]
    public async Task<IActionResult> ListFiscalPeriods([FromQuery] int? year, [FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 15)
        => Ok(await acc.QueryFiscalPeriodsAsync(year, search, page, pageSize));

    [HttpPost("fiscal-periods")]
    public async Task<IActionResult> CreateFiscalPeriod([FromBody] FiscalPeriod input)
    {
        try { return Ok(await acc.SaveFiscalPeriodAsync(input)); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpPut("fiscal-periods/{id:int}")]
    public async Task<IActionResult> UpdateFiscalPeriod(int id, [FromBody] FiscalPeriod input)
    {
        try { input.Id = id; return Ok(await acc.SaveFiscalPeriodAsync(input)); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpDelete("fiscal-periods/{id:int}")]
    public async Task<IActionResult> DeleteFiscalPeriod(int id)
    {
        try { await acc.DeleteFiscalPeriodAsync(id); return Ok(new { ok = true }); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpGet("fiscal-periods/{id:int}/checklist")]
    public async Task<IActionResult> PeriodChecklist(int id)
    {
        try { return Ok(await acc.GetPeriodChecklistAsync(id)); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpPost("fiscal-periods/{id:int}/soft-lock")]
    public async Task<IActionResult> SoftLockPeriod(int id, [FromBody] ActorReq? r)
    {
        try { return Ok(await acc.SoftLockPeriodAsync(id, r?.Actor ?? "chief_acc")); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpPost("fiscal-periods/{id:int}/hard-lock")]
    public async Task<IActionResult> HardLockPeriod(int id, [FromBody] ActorReq? r)
    {
        try { return Ok(await acc.HardLockPeriodAsync(id, r?.Actor ?? "chief_acc")); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpPost("fiscal-periods/{id:int}/unlock")]
    public async Task<IActionResult> UnlockPeriod(int id, [FromBody] ReasonReq? r)
    {
        try { return Ok(await acc.UnlockPeriodAsync(id, r?.Actor ?? "director", r?.Reason ?? "")); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    // ==================== AR/AP Invoices, Matching, Aging & XML TT78/Hilo ====================

    [HttpGet("ar-ap/invoices")]
    public async Task<IActionResult> ListInvoices([FromQuery] string? kind, [FromQuery] string? status,
        [FromQuery] int? partnerId, [FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 15)
        => Ok(await acc.QueryInvoicesAsync(kind, status, partnerId, search, page, pageSize));

    [HttpPost("ar-ap/invoices")]
    public async Task<IActionResult> CreateInvoice([FromBody] ArApInvoice input)
    {
        try { return Ok(await acc.CreateInvoiceAsync(input)); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpPost("ar-ap/invoices/{id:int}/issue")]
    public async Task<IActionResult> IssueInvoice(int id, [FromBody] ActorReq? r)
    {
        try
        {
            var res = await acc.IssueInvoiceAsync(id, r?.Actor ?? "arap_acc");
            await cache.RemoveByPrefixAsync($"acc:dash:{tenant.OrgId}");
            return Ok(res);
        }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpPost("ar-ap/invoices/{id:int}/match-payment")]
    public async Task<IActionResult> MatchPayment(int id, [FromBody] MatchPaymentReq r)
    {
        try
        {
            var (inv, alloc) = await acc.MatchPaymentAsync(id, r.Amount, r.PaymentMethod ?? "BankTransfer", r.BankRef, r.PaymentDate, r.Actor ?? "cashier", r.Notes);
            await cache.RemoveByPrefixAsync($"acc:dash:{tenant.OrgId}");
            return Ok(new { invoice = inv, allocation = alloc });
        }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpGet("ar-ap/aging")]
    public async Task<IActionResult> Aging([FromQuery] string kind = "AR", [FromQuery] DateTime? asOf = null)
        => Ok(await acc.GetAgingReportAsync(kind, asOf));

    [HttpGet("ar-ap/invoices/{id:int}/xml-tt78")]
    public async Task<IActionResult> InvoiceTt78Xml(int id)
    {
        try { return Ok(await acc.ValidateInvoiceTt78Async(id)); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpPost("ar-ap/invoices/{id:int}/push-hilo")]
    public async Task<IActionResult> PushHilo(int id, [FromBody] ActorReq? r)
    {
        try { return Ok(await acc.PushInvoiceHiloAsync(id, r?.Actor ?? "tax_acc")); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    // ==================== Monthly VAT Worksheet (1331 vs 3331) ====================

    [HttpGet("tax/vat-worksheet")]
    public async Task<IActionResult> VatWorksheet([FromQuery] DateTime? from, [FromQuery] DateTime? to)
        => Ok(await acc.GetVatWorksheetAsync(from, to));

    [HttpPost("tax/vat-deduction")]
    public async Task<IActionResult> PostVatDeduction([FromBody] VatDeductReq? r)
    {
        try
        {
            var entry = await acc.PostVatDeductionAsync(r?.From, r?.To, r?.Actor ?? "tax_acc");
            await cache.RemoveByPrefixAsync($"acc:dash:{tenant.OrgId}");
            return Ok(new { entry.Id, entry.EntryNo, amount = entry.TotalDebit });
        }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpGet("audit-logs")]
    public async Task<IActionResult> AuditLogs([FromQuery] int take = 50)
        => Ok(await acc.GetAuditLogsAsync(take));

    // ==================== Binary Exports (XLSX & PDF) ====================

    [HttpGet("export/ledger.xlsx")]
    [Produces("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")]
    public async Task<IActionResult> ExportLedgerXlsx([FromQuery] DateTime? from, [FromQuery] DateTime? to)
        => File(await export.BuildLedgerWorkbookAsync(from, to), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "so-ke-toan-tt133.xlsx");

    [HttpGet("export/reports.pdf")]
    [Produces("application/pdf")]
    public async Task<IActionResult> ExportReportsPdf([FromQuery] DateTime? from, [FromQuery] DateTime? to)
        => File(await export.BuildReportsPdfAsync(from, to), "application/pdf", "bao-cao-tai-chinh-tt133.pdf");

    [HttpGet("export/entries/{id:int}/voucher.pdf")]
    [Produces("application/pdf")]
    public async Task<IActionResult> ExportVoucherPdf(int id)
    {
        var bytes = await export.BuildVoucherPdfAsync(id);
        if (bytes == null) return NotFound(new { error = "Không tìm thấy bút toán." });
        return File(bytes, "application/pdf", $"phieu-ke-toan-{id}.pdf");
    }

    [HttpGet("export/partners.xlsx")]
    public async Task<IActionResult> ExportPartnersXlsx()
        => File(await export.BuildPartnersWorkbookAsync(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "doi-tac-cong-no.xlsx");

    [HttpGet("export/partners.pdf")]
    public async Task<IActionResult> ExportPartnersPdf()
        => File(await export.BuildPartnersPdfAsync(), "application/pdf", "doi-tac-cong-no.pdf");

    [HttpGet("export/aging.xlsx")]
    public async Task<IActionResult> ExportAgingXlsx([FromQuery] string kind = "AR", [FromQuery] DateTime? asOf = null)
        => File(await export.BuildAgingWorkbookAsync(kind, asOf), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"tuoi-no-{kind.ToLowerInvariant()}.xlsx");

    [HttpGet("export/aging.pdf")]
    public async Task<IActionResult> ExportAgingPdf([FromQuery] string kind = "AR", [FromQuery] DateTime? asOf = null)
        => File(await export.BuildAgingPdfAsync(kind, asOf), "application/pdf", $"tuoi-no-{kind.ToLowerInvariant()}.pdf");

    [HttpGet("export/vat.xlsx")]
    public async Task<IActionResult> ExportVatXlsx([FromQuery] DateTime? from, [FromQuery] DateTime? to)
        => File(await export.BuildVatWorkbookAsync(from, to), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "bang-ke-thue-gtgt.xlsx");

    [HttpGet("export/vat.pdf")]
    public async Task<IActionResult> ExportVatPdf([FromQuery] DateTime? from, [FromQuery] DateTime? to)
        => File(await export.BuildVatPdfAsync(from, to), "application/pdf", "bang-ke-thue-gtgt.pdf");

    private static JournalEntry MapEntryReq(EntryReq r) => new()
    {
        Date = r.Date == default ? DateTime.Today : r.Date,
        Description = r.Description ?? "",
        RefNo = r.RefNo,
        CreatedBy = string.IsNullOrWhiteSpace(r.CreatedBy) ? "api" : r.CreatedBy.Trim(),
        Lines = (r.Lines ?? new())
            .Where(l => !string.IsNullOrWhiteSpace(l.AccountCode))
            .Select(l => new JournalLine
            {
                AccountCode = l.AccountCode!,
                Debit = l.Debit,
                Credit = l.Credit,
                Note = l.Note,
                PartnerId = l.PartnerId,
                CostCenterId = l.CostCenterId
            }).ToList()
    };
}

public record DashDto(decimal Revenue, decimal Expense, decimal Profit, decimal Cash, decimal Receivable, int Entries);
public class RegimeReq { public string? AccountingRegime { get; set; } public decimal? NonCashVatThreshold { get; set; } }
public class AccountReq
{
    public string? Code { get; set; }
    public string? Name { get; set; }
    public string? EnglishName { get; set; }
    public string? Type { get; set; }
    public string? Nature { get; set; }
    public string? ParentCode { get; set; }
    public int Level { get; set; }
    public bool? AllowDirectPosting { get; set; }
    public bool? RequirePartner { get; set; }
    public bool? RequireCostCenter { get; set; }
    public string? Regime { get; set; }
    public bool? IsActive { get; set; }
}
public class LineReq { public string? AccountCode { get; set; } public decimal Debit { get; set; } public decimal Credit { get; set; } public string? Note { get; set; } public int? PartnerId { get; set; } public int? CostCenterId { get; set; } }
public class EntryReq { public DateTime Date { get; set; } public string? Description { get; set; } public string? RefNo { get; set; } public string? CreatedBy { get; set; } public bool SaveAsDraft { get; set; } public bool SubmitForApproval { get; set; } public List<LineReq>? Lines { get; set; } }
public class SaleReq { public string? Customer { get; set; } public decimal NetAmount { get; set; } public decimal VatAmount { get; set; } public string? RefNo { get; set; } }
public class ActorReq { public string? Actor { get; set; } }
public class ReasonReq { public string? Actor { get; set; } public string? Reason { get; set; } }
public class MatchPaymentReq { public decimal Amount { get; set; } public string? PaymentMethod { get; set; } public string? BankRef { get; set; } public DateTime? PaymentDate { get; set; } public string? Actor { get; set; } public string? Notes { get; set; } }
public class VatDeductReq { public DateTime? From { get; set; } public DateTime? To { get; set; } public string? Actor { get; set; } }
