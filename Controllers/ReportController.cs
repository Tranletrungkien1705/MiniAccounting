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
}
