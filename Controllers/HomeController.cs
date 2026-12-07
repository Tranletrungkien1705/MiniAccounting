using Microsoft.AspNetCore.Mvc;
using MiniAccounting.Services;

namespace MiniAccounting.Controllers;

public class HomeController : Controller
{
    public IActionResult Index([FromServices] IWebHostEnvironment env)
        => PhysicalFile(Path.Combine(env.WebRootPath, "index.html"), "text/html; charset=utf-8");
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
