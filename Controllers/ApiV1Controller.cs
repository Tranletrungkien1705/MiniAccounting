using Microsoft.AspNetCore.Authorization;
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
[Authorize]
[Route("api/v1")]
[Produces("application/json")]
public class ApiV1Controller : ControllerBase
{
    private readonly IAccountingService acc;
    private readonly IEnterpriseModulesService? ent;
    private readonly IExportService export;
    private readonly ICache cache;
    private readonly ITenantContext tenant;

    public ApiV1Controller(IAccountingService acc, IExportService export, ICache cache, ITenantContext tenant)
        : this(acc, null, export, cache, tenant) { }

    [Microsoft.Extensions.DependencyInjection.ActivatorUtilitiesConstructor]
    public ApiV1Controller(IAccountingService acc, IEnterpriseModulesService? ent, IExportService export, ICache cache, ITenantContext tenant)
    {
        this.acc = acc;
        this.ent = ent;
        this.export = export;
        this.cache = cache;
        this.tenant = tenant;
    }

    private IEnterpriseModulesService Ent => ent ?? throw new InvalidOperationException("EnterpriseModulesService is not configured.");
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

    [HttpGet("workflow-summary")]
    public async Task<IActionResult> WorkflowSummary()
        => Ok(await acc.GetWorkflowSummaryAsync());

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
        var detail = await acc.GetEntryDetailAsync(id);
        if (detail == null) return NotFound(new { error = "Không tìm thấy bút toán." });
        var e = detail.Entry;
        return Ok(new
        {
            e.Id, e.EntryNo, e.Date, e.Description, e.RefNo, e.CreatedBy, e.CreatedAt,
            e.FiscalPeriodId,
            fiscalPeriod = detail.FiscalPeriod == null ? null : new
            {
                detail.FiscalPeriod.Id, detail.FiscalPeriod.PeriodCode, detail.FiscalPeriod.PeriodName,
                detail.FiscalPeriod.StartDate, detail.FiscalPeriod.EndDate, detail.FiscalPeriod.Status
            },
            e.Status, e.EntryType, e.ApprovedBy, e.ApprovedAt, e.PostedAt, e.RejectReason,
            e.ReversalOfEntryId, e.ReversedByEntryId,
            totalDebit = e.TotalDebit, totalCredit = e.TotalCredit, isBalanced = e.IsBalanced,
            lines = e.Lines.Select(l => new
            {
                l.Id, l.OrgId, l.JournalEntryId, l.AccountCode, l.Debit, l.Credit, l.Note,
                l.PartnerId, l.CostCenterId, l.BankAccountId, l.TaxCode,
                l.CurrencyCode, l.ExchangeRate, l.DueDate
            }),
            linkedInvoices = detail.LinkedInvoices.Select(i => new
            {
                i.Id, i.InvoiceNo, i.InvoiceKind, i.PartnerName, i.InvoiceDate, i.DueDate,
                i.TotalAmount, i.PaidAmount, remainingAmount = i.RemainingAmount, i.Status
            }),
            linkedAllocations = detail.LinkedAllocations.Select(a => new
            {
                a.Id, a.AllocationNo, a.PaymentDate, a.InvoiceId, a.InvoiceNo, a.PaymentKind,
                a.Amount, a.PaymentMethod, a.BankRef, a.Notes
            }),
            linkedBankLines = detail.LinkedBankLines.Select(b => new
            {
                b.Id, b.BankAccountCode, b.TxnDate, b.RefNo, b.CounterpartyName,
                b.Description, b.Inflow, b.Outflow, b.MatchStatus
            }),
            audits = detail.Audits.Select(a => new
            {
                a.Id, a.Action, a.EntityType, a.EntityId, a.Actor, a.Details, a.CreatedAt
            })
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
    public async Task<IActionResult> Ledger(string code, [FromQuery] DateTime? from, [FromQuery] DateTime? to,
        [FromQuery] int? partnerId = null, [FromQuery] int? costCenterId = null, [FromQuery] int? fiscalPeriodId = null)
    {
        var res = await acc.LedgerFilteredAsync(code, from, to, partnerId, costCenterId, fiscalPeriodId);
        if (res == null) return NotFound(new { error = "Không tìm thấy tài khoản." });
        var (a, opening, rows) = res.Value;
        var totalDebit = rows.Sum(r => r.Debit);
        var totalCredit = rows.Sum(r => r.Credit);
        var closing = rows.Count > 0 ? rows[^1].Running : opening;
        return Ok(new
        {
            account = new
            {
                a.Code, a.Name, a.EnglishName, type = a.Type.ToString(), a.Nature,
                a.Regime, a.RequirePartner, a.RequireCostCenter, a.IsDebitNormal
            },
            openingBalance = opening,
            totalDebit,
            totalCredit,
            closingBalance = closing,
            rows = rows.Select(r => new
            {
                r.EntryId, r.Date, r.EntryNo, r.RefNo, r.Description, r.Note,
                r.PartnerId, r.CostCenterId, r.CurrencyCode, r.ExchangeRate,
                r.Debit, r.Credit, r.Running
            })
        });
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

    [HttpGet("ar-ap/invoices/{id:int}")]
    public async Task<IActionResult> InvoiceDetail(int id)
    {
        var detail = await acc.GetInvoiceDetailAsync(id);
        if (detail == null) return NotFound(new { error = "Không tìm thấy hóa đơn công nợ." });
        var i = detail.Invoice;
        return Ok(new
        {
            invoice = new
            {
                i.Id, i.OrgId, i.InvoiceNo, i.InvoiceKind, i.PartnerId, i.PartnerCode, i.PartnerName,
                i.PartnerTaxCode, i.InvoiceDate, i.DueDate, i.Subtotal, i.VatRate, i.VatAmount,
                i.TotalAmount, i.PaidAmount, remainingAmount = i.RemainingAmount,
                i.PaymentMethod, i.VatEligible, i.CostCenterId, i.CostCenterCode, i.Status,
                i.JournalEntryId, i.CqtCode, i.HiloSyncStatus, i.HiloSyncedAt, i.Notes, i.CreatedAt
            },
            partner = detail.Partner == null ? null : new
            {
                detail.Partner.Id, detail.Partner.PartnerCode, detail.Partner.PartnerName,
                detail.Partner.TaxCode, detail.Partner.PartnerGroup, detail.Partner.ChannelTag,
                detail.Partner.Phone, detail.Partner.Email, detail.Partner.Address,
                detail.Partner.CreditLimit, detail.Partner.PaymentTermDays,
                detail.Partner.DefaultAccountCode, detail.Partner.BankName,
                detail.Partner.BankAccountNo, detail.Partner.TaxRiskStatus
            },
            allocations = detail.Allocations.Select(a => new
            {
                a.Id, a.AllocationNo, a.PaymentDate, a.InvoiceId, a.InvoiceNo, a.PartnerId,
                a.PaymentKind, a.Amount, a.PaymentMethod, a.BankRef, a.JournalEntryId, a.Notes, a.CreatedAt
            }),
            linkedEntries = detail.LinkedEntries.Select(e => new
            {
                e.Id, e.EntryNo, e.Date, e.Description, e.RefNo, e.EntryType, e.Status,
                e.CreatedBy, e.ApprovedBy, totalDebit = e.TotalDebit, totalCredit = e.TotalCredit,
                lines = e.Lines.Select(l => new
                {
                    l.Id, l.AccountCode, l.Debit, l.Credit, l.Note, l.PartnerId, l.CostCenterId,
                    l.BankAccountId, l.TaxCode, l.CurrencyCode, l.ExchangeRate, l.DueDate
                })
            })
        });
    }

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

    // ==================== Wave 2 & 3: Treasury S07/S08, Bank Feed & Cash Flow B03-DN ====================

    [HttpGet("bank-accounts")]
    public async Task<IActionResult> ListBankAccounts([FromQuery] string? kind, [FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 15)
        => Ok(await Ent.QueryBankAccountsAsync(kind, search, page, pageSize));

    [HttpPost("bank-accounts")]
    public async Task<IActionResult> CreateBankAccount([FromBody] BankAccount input)
    {
        try { return Ok(await Ent.SaveBankAccountAsync(input)); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpPut("bank-accounts/{id:int}")]
    public async Task<IActionResult> UpdateBankAccount(int id, [FromBody] BankAccount input)
    {
        try { input.Id = id; return Ok(await Ent.SaveBankAccountAsync(input)); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpDelete("bank-accounts/{id:int}")]
    public async Task<IActionResult> DeleteBankAccount(int id)
    {
        try { await Ent.DeleteBankAccountAsync(id); return Ok(new { ok = true }); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpGet("treasury/cash-bank-book")]
    public async Task<IActionResult> CashBankBook([FromQuery] int? bankAccountId, [FromQuery] DateTime? from, [FromQuery] DateTime? to)
        => Ok(await Ent.GetCashBankBookAsync(bankAccountId, from, to));

    [HttpPost("treasury/bank-feed/import")]
    public async Task<IActionResult> ImportBankFeed([FromBody] BankFeedImportReq r)
    {
        try { return Ok(await Ent.ImportBankFeedAsync(r.BankAccountId, r.Rows ?? new(), r.Actor ?? "cashier")); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpPost("treasury/bank-feed/{id:int}/match")]
    public async Task<IActionResult> MatchBankFeed(int id, [FromBody] MatchBankFeedReq? r)
    {
        try
        {
            var res = await Ent.MatchBankFeedLineAsync(id, r?.InvoiceId, r?.Actor ?? "cashier");
            await cache.RemoveByPrefixAsync($"acc:dash:{tenant.OrgId}");
            return Ok(res);
        }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpGet("reports/cash-flow")]
    public async Task<IActionResult> CashFlowReport([FromQuery] DateTime? from, [FromQuery] DateTime? to)
        => Ok(await Ent.GetCashFlowStatementAsync(from, to));

    [HttpGet("export/cash-bank.xlsx")]
    public async Task<IActionResult> ExportCashBankXlsx([FromQuery] int? bankAccountId, [FromQuery] DateTime? from, [FromQuery] DateTime? to)
        => File(await export.BuildCashBankWorkbookAsync(bankAccountId, from, to), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "so-quy-tien-gui-s07-s08.xlsx");

    [HttpGet("export/cash-bank.pdf")]
    public async Task<IActionResult> ExportCashBankPdf([FromQuery] int? bankAccountId, [FromQuery] DateTime? from, [FromQuery] DateTime? to)
        => File(await export.BuildCashBankPdfAsync(bankAccountId, from, to), "application/pdf", "so-quy-tien-gui-s07-s08.pdf");

    [HttpGet("export/cash-flow.xlsx")]
    public async Task<IActionResult> ExportCashFlowXlsx([FromQuery] DateTime? from, [FromQuery] DateTime? to)
        => File(await export.BuildCashFlowWorkbookAsync(from, to), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "luu-chuyen-tien-te-b03.xlsx");

    [HttpGet("export/cash-flow.pdf")]
    public async Task<IActionResult> ExportCashFlowPdf([FromQuery] DateTime? from, [FromQuery] DateTime? to)
        => File(await export.BuildCashFlowPdfAsync(from, to), "application/pdf", "luu-chuyen-tien-te-b03.pdf");

    // ==================== Wave 2 & 3: Fixed Assets TSCĐ TT45 ====================

    [HttpGet("fixed-assets")]
    public async Task<IActionResult> ListFixedAssets([FromQuery] string? group, [FromQuery] string? status, [FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 15)
        => Ok(await Ent.QueryFixedAssetsAsync(group, status, search, page, pageSize));

    [HttpPost("fixed-assets")]
    public async Task<IActionResult> CreateFixedAsset([FromBody] FixedAsset input)
    {
        try { return Ok(await Ent.SaveFixedAssetAsync(input)); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpPut("fixed-assets/{id:int}")]
    public async Task<IActionResult> UpdateFixedAsset(int id, [FromBody] FixedAsset input)
    {
        try { input.Id = id; return Ok(await Ent.SaveFixedAssetAsync(input)); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpDelete("fixed-assets/{id:int}")]
    public async Task<IActionResult> DeleteFixedAsset(int id)
    {
        try { await Ent.DeleteFixedAssetAsync(id); return Ok(new { ok = true }); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpPost("fixed-assets/{id:int}/dispose")]
    public async Task<IActionResult> DisposeFixedAsset(int id, [FromBody] DisposeAssetReq r)
    {
        try
        {
            var res = await Ent.DisposeFixedAssetAsync(id, r.Proceeds, r.DisposeDate, r.Actor ?? "chief_acc");
            await cache.RemoveByPrefixAsync($"acc:dash:{tenant.OrgId}");
            return Ok(res);
        }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpGet("depreciation-runs")]
    public async Task<IActionResult> ListDepreciationRuns() => Ok(await Ent.GetDepreciationRunsAsync());

    [HttpPost("depreciation-runs/execute")]
    public async Task<IActionResult> RunDepreciation([FromBody] PeriodRunReq r)
    {
        try
        {
            var run = await Ent.ExecuteMonthlyDepreciationAsync(r.PeriodCode ?? DateTime.Today.ToString("yyyy-MM"), r.Actor ?? "chief_acc");
            await cache.RemoveByPrefixAsync($"acc:dash:{tenant.OrgId}");
            return Ok(run);
        }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpGet("export/fixed-assets.xlsx")]
    public async Task<IActionResult> ExportFixedAssetsXlsx()
        => File(await export.BuildFixedAssetsWorkbookAsync(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "tscd-khau-hao-tt45.xlsx");

    [HttpGet("export/fixed-assets.pdf")]
    public async Task<IActionResult> ExportFixedAssetsPdf()
        => File(await export.BuildFixedAssetsPdfAsync(), "application/pdf", "tscd-khau-hao-tt45.pdf");

    // ==================== Wave 2 & 3: Multi-Currency FX 413 & Cost Center Budget BI ====================

    [HttpGet("currencies")]
    public async Task<IActionResult> ListCurrencies([FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 15)
        => Ok(await Ent.QueryCurrencyRatesAsync(search, page, pageSize));

    [HttpPost("currencies")]
    public async Task<IActionResult> CreateCurrency([FromBody] CurrencyRate input)
    {
        try { return Ok(await Ent.SaveCurrencyRateAsync(input)); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpPut("currencies/{id:int}")]
    public async Task<IActionResult> UpdateCurrency(int id, [FromBody] CurrencyRate input)
    {
        try { input.Id = id; return Ok(await Ent.SaveCurrencyRateAsync(input)); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpDelete("currencies/{id:int}")]
    public async Task<IActionResult> DeleteCurrency(int id)
    {
        try { await Ent.DeleteCurrencyRateAsync(id); return Ok(new { ok = true }); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpGet("fx/revaluation")]
    public async Task<IActionResult> FxRevaluationPreview([FromQuery] string? periodCode)
        => Ok(await Ent.GetFxRevaluationPreviewAsync(periodCode));

    [HttpPost("fx/revaluate")]
    public async Task<IActionResult> ExecuteFxRevaluation([FromBody] PeriodRunReq r)
    {
        try
        {
            var entry = await Ent.ExecuteFxRevaluationAsync(r.PeriodCode ?? DateTime.Today.ToString("yyyy-MM"), r.Actor ?? "chief_acc");
            await cache.RemoveByPrefixAsync($"acc:dash:{tenant.OrgId}");
            return Ok(new { entry.Id, entry.EntryNo, amount = entry.TotalDebit });
        }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpGet("export/fx.xlsx")]
    public async Task<IActionResult> ExportFxXlsx([FromQuery] string? periodCode)
        => File(await export.BuildFxRevalWorkbookAsync(periodCode), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "danh-gia-ty-gia-tk413.xlsx");

    [HttpGet("export/fx.pdf")]
    public async Task<IActionResult> ExportFxPdf([FromQuery] string? periodCode)
        => File(await export.BuildFxRevalPdfAsync(periodCode), "application/pdf", "danh-gia-ty-gia-tk413.pdf");

    [HttpGet("bi/cost-center-budget")]
    public async Task<IActionResult> CostCenterBudgetBi([FromQuery] DateTime? from, [FromQuery] DateTime? to)
        => Ok(await Ent.GetCostCenterBudgetBiAsync(from, to));

    [HttpGet("export/channel-pnl.xlsx")]
    public async Task<IActionResult> ExportChannelPnlXlsx([FromQuery] DateTime? from, [FromQuery] DateTime? to)
        => File(await export.BuildChannelPnlWorkbookAsync(from, to), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "lai-lo-ngan-sach-cost-center.xlsx");

    [HttpGet("export/channel-pnl.pdf")]
    public async Task<IActionResult> ExportChannelPnlPdf([FromQuery] DateTime? from, [FromQuery] DateTime? to)
        => File(await export.BuildChannelPnlPdfAsync(from, to), "application/pdf", "lai-lo-ngan-sach-cost-center.pdf");

    // ==================== Wave 2 & 3: Tax 01/GTGT, Masters & Control Tower ====================

    [HttpGet("tax-codes")]
    public async Task<IActionResult> ListTaxCodes([FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 15)
        => Ok(await Ent.QueryTaxCodesAsync(search, page, pageSize));

    [HttpPost("tax-codes")]
    public async Task<IActionResult> CreateTaxCode([FromBody] TaxCodeConfig input)
    {
        try { return Ok(await Ent.SaveTaxCodeAsync(input)); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpPut("tax-codes/{id:int}")]
    public async Task<IActionResult> UpdateTaxCode(int id, [FromBody] TaxCodeConfig input)
    {
        try { input.Id = id; return Ok(await Ent.SaveTaxCodeAsync(input)); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpDelete("tax-codes/{id:int}")]
    public async Task<IActionResult> DeleteTaxCode(int id)
    {
        try { await Ent.DeleteTaxCodeAsync(id); return Ok(new { ok = true }); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpGet("tax/declarations")]
    public async Task<IActionResult> ListTaxDeclarations() => Ok(await Ent.GetTaxDeclarationsAsync());

    [HttpPost("tax/declarations/generate")]
    public async Task<IActionResult> GenerateTaxDeclaration([FromBody] TaxDeclReq r)
    {
        try { return Ok(await Ent.GenerateTaxDeclarationAsync(r.FormCode ?? "01/GTGT", r.PeriodCode ?? DateTime.Today.ToString("yyyy-MM"), r.CarryForwardPrev22, r.Actor ?? "tax_acc")); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpPost("tax/declarations/{id:int}/submit")]
    public async Task<IActionResult> SubmitTaxDeclaration(int id, [FromBody] ActorReq? r)
    {
        try { return Ok(await Ent.SubmitTaxDeclarationAsync(id, r?.Actor ?? "tax_acc")); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpGet("export/tax-01gtgt.xlsx")]
    public async Task<IActionResult> ExportTax01GtgtXlsx([FromQuery] DateTime? from, [FromQuery] DateTime? to)
        => File(await export.BuildTax01GtgtWorkbookAsync(from, to), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "to-khai-01-gtgt-tt78.xlsx");

    [HttpGet("export/tax-01gtgt.pdf")]
    public async Task<IActionResult> ExportTax01GtgtPdf([FromQuery] DateTime? from, [FromQuery] DateTime? to)
        => File(await export.BuildTax01GtgtPdfAsync(from, to), "application/pdf", "to-khai-01-gtgt-tt78.pdf");

    [HttpPost("export/table.xlsx")]
    public IActionResult ExportTableXlsx([FromBody] ExportTableRequest req)
    {
        if (req.Columns is null || req.Columns.Count == 0)
            return BadRequest(new { error = "Cần danh sách Columns." });
        var fname = string.IsNullOrWhiteSpace(req.FileName) ? "du-lieu-ke-toan.xlsx" : (req.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase) ? req.FileName : req.FileName + ".xlsx");
        return File(export.ExportTableExcel(req), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fname);
    }

    [HttpPost("export/table.pdf")]
    public IActionResult ExportTablePdf([FromBody] ExportTableRequest req)
    {
        if (req.Columns is null || req.Columns.Count == 0)
            return BadRequest(new { error = "Cần danh sách Columns." });
        var fname = string.IsNullOrWhiteSpace(req.FileName) ? "du-lieu-ke-toan.pdf" : (req.FileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ? req.FileName : req.FileName + ".pdf");
        return File(export.ExportTablePdf(req), "application/pdf", fname);
    }

    [HttpGet("opening-balances")]
    public async Task<IActionResult> ListOpeningBalances([FromQuery] int? year, [FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 15)
        => Ok(await Ent.QueryOpeningBalancesAsync(year, search, page, pageSize));

    [HttpPost("opening-balances")]
    public async Task<IActionResult> SaveOpeningBalance([FromBody] OpeningBalance input)
    {
        try { return Ok(await Ent.SaveOpeningBalanceAsync(input)); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpDelete("opening-balances/{id:int}")]
    public async Task<IActionResult> DeleteOpeningBalance(int id)
    {
        try { await Ent.DeleteOpeningBalanceAsync(id); return Ok(new { ok = true }); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpGet("items")]
    public async Task<IActionResult> ListItems([FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 15)
        => Ok(await Ent.QueryItemsAsync(search, page, pageSize));

    [HttpPost("items")]
    public async Task<IActionResult> CreateItem([FromBody] AccountingItem input)
    {
        try { return Ok(await Ent.SaveItemAsync(input)); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpPut("items/{id:int}")]
    public async Task<IActionResult> UpdateItem(int id, [FromBody] AccountingItem input)
    {
        try { input.Id = id; return Ok(await Ent.SaveItemAsync(input)); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpDelete("items/{id:int}")]
    public async Task<IActionResult> DeleteItem(int id)
    {
        try { await Ent.DeleteItemAsync(id); return Ok(new { ok = true }); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpGet("posting-templates")]
    public async Task<IActionResult> ListPostingTemplates([FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 15)
        => Ok(await Ent.QueryPostingTemplatesAsync(search, page, pageSize));

    [HttpPost("posting-templates")]
    public async Task<IActionResult> SavePostingTemplate([FromBody] PostingTemplate input)
    {
        try { return Ok(await Ent.SavePostingTemplateAsync(input)); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpDelete("posting-templates/{id:int}")]
    public async Task<IActionResult> DeletePostingTemplate(int id)
    {
        try { await Ent.DeletePostingTemplateAsync(id); return Ok(new { ok = true }); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpGet("control-tower")]
    public async Task<IActionResult> ControlTower() => Ok(await Ent.GetControlTowerAsync());

    [HttpPost("integrations/events")]
    public async Task<IActionResult> ReceiveIntegrationEvent([FromBody] IntegrationInboxEvent input)
    {
        try
        {
            var res = await Ent.IngestIntegrationEventAsync(input);
            await cache.RemoveByPrefixAsync($"acc:dash:{tenant.OrgId}");
            return Ok(res);
        }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    // ==================== Bank Auto-Clearing Rules & VietQR Webhook Gạch nợ 112/131 ====================

    [HttpGet("bank-clearing-rules")]
    public async Task<IActionResult> ListBankClearingRules([FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 15)
        => Ok(await Ent.QueryBankAutoClearingRulesAsync(search, page, pageSize));

    [HttpPost("bank-clearing-rules")]
    public async Task<IActionResult> SaveBankClearingRule([FromBody] BankAutoClearingRule input)
    {
        try { return Ok(await Ent.SaveBankAutoClearingRuleAsync(input)); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpPut("bank-clearing-rules/{id:int}")]
    public async Task<IActionResult> UpdateBankClearingRule(int id, [FromBody] BankAutoClearingRule input)
    {
        try { input.Id = id; return Ok(await Ent.SaveBankAutoClearingRuleAsync(input)); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpDelete("bank-clearing-rules/{id:int}")]
    public async Task<IActionResult> DeleteBankClearingRule(int id)
    {
        try { await Ent.DeleteBankAutoClearingRuleAsync(id); return Ok(new { ok = true }); }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpPost("webhooks/bank-credit-auto-clear")]
    public async Task<IActionResult> BankCreditAutoClear([FromBody] BankCreditWebhookReq req)
    {
        try
        {
            var actor = User.Identity?.Name ?? User.FindFirst("email")?.Value ?? "webhook-vietqr";
            var res = await Ent.ProcessBankCreditAutoClearAsync(req, actor);
            await cache.RemoveByPrefixAsync($"acc:dash:{tenant.OrgId}");
            return Ok(res);
        }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    // ==================== AR Aging Dunning Schedules & Dynamic VietQR Batch ====================

    [HttpGet("ar-aging/dunning-schedules")]
    public async Task<IActionResult> ListArDunningSchedules([FromQuery] string? bucket, [FromQuery] string? status, [FromQuery] string? search)
        => Ok(await Ent.GetArDunningSchedulesAsync(bucket, status, search));

    [HttpPost("ar-aging/send-dunning-batch")]
    public async Task<IActionResult> SendArDunningBatch([FromBody] ArDunningBatchReq? req)
    {
        try
        {
            var actor = User.Identity?.Name ?? User.FindFirst("email")?.Value ?? "arap_acc";
            var res = await Ent.SendArDunningBatchAsync(req ?? new ArDunningBatchReq(), actor);
            return Ok(res);
        }
        catch (Exception e) { return BadRequest(new { error = e.Message }); }
    }

    private static JournalEntry MapEntryReq(EntryReq r) => new()
    {
        Date = r.Date == default ? DateTime.Today : r.Date,
        Description = r.Description ?? "",
        RefNo = r.RefNo,
        EntryType = string.IsNullOrWhiteSpace(r.EntryType) ? "Standard" : r.EntryType.Trim(),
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
                CostCenterId = l.CostCenterId,
                BankAccountId = l.BankAccountId,
                TaxCode = string.IsNullOrWhiteSpace(l.TaxCode) ? null : l.TaxCode.Trim(),
                CurrencyCode = string.IsNullOrWhiteSpace(l.CurrencyCode) ? "VND" : l.CurrencyCode.Trim().ToUpperInvariant(),
                ExchangeRate = l.ExchangeRate is > 0 ? l.ExchangeRate.Value : 1m,
                DueDate = l.DueDate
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
public class LineReq
{
    public string? AccountCode { get; set; }
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
    public string? Note { get; set; }
    public int? PartnerId { get; set; }
    public int? CostCenterId { get; set; }
    public int? BankAccountId { get; set; }
    public string? TaxCode { get; set; }
    public string? CurrencyCode { get; set; }
    public decimal? ExchangeRate { get; set; }
    public DateTime? DueDate { get; set; }
}
public class EntryReq
{
    public DateTime Date { get; set; }
    public string? Description { get; set; }
    public string? RefNo { get; set; }
    public string? EntryType { get; set; }
    public string? CreatedBy { get; set; }
    public bool SaveAsDraft { get; set; }
    public bool SubmitForApproval { get; set; }
    public List<LineReq>? Lines { get; set; }
}
public class SaleReq { public string? Customer { get; set; } public decimal NetAmount { get; set; } public decimal VatAmount { get; set; } public string? RefNo { get; set; } }
public class ActorReq { public string? Actor { get; set; } }
public class ReasonReq { public string? Actor { get; set; } public string? Reason { get; set; } }
public class MatchPaymentReq { public decimal Amount { get; set; } public string? PaymentMethod { get; set; } public string? BankRef { get; set; } public DateTime? PaymentDate { get; set; } public string? Actor { get; set; } public string? Notes { get; set; } }
public class VatDeductReq { public DateTime? From { get; set; } public DateTime? To { get; set; } public string? Actor { get; set; } }
public class BankFeedImportReq { public int BankAccountId { get; set; } public string? Actor { get; set; } public List<BankFeedRowInput>? Rows { get; set; } }
public class MatchBankFeedReq { public int? InvoiceId { get; set; } public string? Actor { get; set; } }
public class DisposeAssetReq { public decimal Proceeds { get; set; } public DateTime? DisposeDate { get; set; } public string? Actor { get; set; } }
public class PeriodRunReq { public string? PeriodCode { get; set; } public string? Actor { get; set; } }
public class TaxDeclReq { public string? FormCode { get; set; } public string? PeriodCode { get; set; } public decimal CarryForwardPrev22 { get; set; } public string? Actor { get; set; } }
