using Microsoft.AspNetCore.Mvc;
using MiniAccounting.Services;

namespace MiniAccounting.Controllers;

public class HomeController : Controller
{
    public IActionResult Index() => Redirect("/index.html");   // SPA React ở "/"
}

public class LegacyController(IAccountingService acc) : Controller
{
    public async Task<IActionResult> Index()
    {
        ViewBag.Dash = await acc.DashboardAsync();
        ViewBag.Recent = (await acc.GetEntriesAsync()).Take(6).ToList();
        return View("~/Views/Home/Index.cshtml");
    }
}
