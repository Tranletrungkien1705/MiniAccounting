using Microsoft.AspNetCore.Mvc;
using MiniAccounting.Services;

namespace MiniAccounting.Controllers;

public class AccountController(IAccountingService acc) : Controller
{
    // Hệ thống tài khoản
    public async Task<IActionResult> Index() => View(await acc.GetAccountsAsync());
}
