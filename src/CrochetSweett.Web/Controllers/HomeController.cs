using Microsoft.AspNetCore.Mvc;

namespace CrochetSweett.Web.Controllers;

public sealed class HomeController : Controller
{
    public IActionResult Index() => View();
}
