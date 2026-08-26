using Microsoft.AspNetCore.Mvc;
using MiniAccounting.Services;

namespace MiniAccounting.Controllers;

public class ReportController(IAccountingService acc) : Controller
{
    // Bảng cân đối số phát sinh
    public async Task<IActionResult> TrialBalance(DateTime? from, DateTime? to)
    {
        ViewBag.From = from; ViewBag.To = to;
        return View(await acc.TrialBalanceAsync(from, to));
    }

    // Sổ cái theo tài khoản
    public async Task<IActionResult> Ledger(string? code, DateTime? from, DateTime? to)
    {
        ViewBag.Accounts = await acc.GetAccountsAsync();
        ViewBag.Code = code; ViewBag.From = from; ViewBag.To = to;
        if (string.IsNullOrWhiteSpace(code)) return View((object?)null);
        var result = await acc.LedgerAsync(code, from, to);
        return View(result);
    }

    // Báo cáo kết quả kinh doanh (KQKD)
    public async Task<IActionResult> IncomeStatement(DateTime? from, DateTime? to)
    {
        ViewBag.From = from; ViewBag.To = to;
        return View(await acc.IncomeStatementAsync(from, to));
    }

    // Bảng cân đối kế toán (CĐKT)
    public async Task<IActionResult> BalanceSheet(DateTime? asOf)
    {
        ViewBag.AsOf = asOf;
        return View(await acc.BalanceSheetAsync(asOf));
    }

    // Kết chuyển cuối kỳ qua 911
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Closing()
    {
        try { await acc.PostClosingAsync("web"); TempData["Success"] = "Đã kết chuyển cuối kỳ qua TK 911 (doanh thu/chi phí → 911, lãi/lỗ → 421)."; }
        catch (Exception ex) { TempData["Error"] = ex.Message; }
        return RedirectToAction(nameof(IncomeStatement));
    }
}
