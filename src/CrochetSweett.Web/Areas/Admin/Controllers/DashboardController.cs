using Microsoft.AspNetCore.Mvc;

namespace CrochetSweett.Web.Areas.Admin.Controllers;

public sealed class DashboardController : AdminControllerBase
{
    public IActionResult Index() => View();
}
