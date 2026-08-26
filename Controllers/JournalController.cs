using Microsoft.AspNetCore.Mvc;
using MiniAccounting.Models;
using MiniAccounting.Services;

namespace MiniAccounting.Controllers;

public class JournalController(IAccountingService acc) : Controller
{
    public async Task<IActionResult> Index(DateTime? from, DateTime? to)
    {
        ViewBag.From = from; ViewBag.To = to;
        return View(await acc.GetEntriesAsync(from, to));
    }

    public async Task<IActionResult> Details(int id)
    {
        var e = await acc.GetEntryAsync(id);
        return e == null ? NotFound() : View(e);
    }

    public async Task<IActionResult> Create()
    {
        ViewBag.Accounts = await acc.GetAccountsAsync();
        return View();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(DateTime date, string description, string? refNo,
        string[] accountCode, decimal[] debit, decimal[] credit, string[] note)
    {
        var entry = new JournalEntry { Date = date == default ? DateTime.Today : date, Description = description ?? "", RefNo = refNo, CreatedBy = "web" };
        for (int i = 0; i < (accountCode?.Length ?? 0); i++)
        {
            var d = i < debit.Length ? debit[i] : 0;
            var c = i < credit.Length ? credit[i] : 0;
            if (string.IsNullOrWhiteSpace(accountCode![i]) || (d == 0 && c == 0)) continue;
            entry.Lines.Add(new JournalLine { AccountCode = accountCode[i].Trim(), Debit = d, Credit = c, Note = i < note.Length ? note[i] : null });
        }
        try
        {
            var id = await acc.PostAsync(entry);
            TempData["Success"] = $"Đã ghi sổ bút toán {entry.EntryNo}.";
            return RedirectToAction(nameof(Details), new { id });
        }
        catch (Exception ex)
        {
            TempData["Error"] = ex.Message;
            ViewBag.Accounts = await acc.GetAccountsAsync();
            return View(entry);
        }
    }

    // Ghi nhận doanh thu nhanh (tự sinh bút toán Nợ 131 / Có 511 + Có 3331)
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> PostSale(string customer, decimal netAmount, decimal vatRate, string? refNo)
    {
        try
        {
            var vat = Math.Round(netAmount * vatRate / 100m, 0);
            var id = await acc.PostSaleAsync(string.IsNullOrWhiteSpace(customer) ? "Khách lẻ" : customer, netAmount, vat, refNo, "web");
            TempData["Success"] = $"Đã ghi nhận doanh thu {netAmount:N0}đ + VAT {vat:N0}đ.";
            return RedirectToAction(nameof(Details), new { id });
        }
        catch (Exception ex) { TempData["Error"] = ex.Message; return RedirectToAction(nameof(Index)); }
    }
}
