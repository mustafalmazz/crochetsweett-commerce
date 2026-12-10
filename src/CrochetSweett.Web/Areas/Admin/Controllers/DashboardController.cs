using CrochetSweett.Application.Ordering;
using Microsoft.AspNetCore.Mvc;

namespace CrochetSweett.Web.Areas.Admin.Controllers;

public sealed class DashboardController(IOrderAdminService orders) : AdminControllerBase
{
    public async Task<IActionResult> Index(CancellationToken cancellationToken) =>
        View(await orders.CountsAsync(cancellationToken));
}
