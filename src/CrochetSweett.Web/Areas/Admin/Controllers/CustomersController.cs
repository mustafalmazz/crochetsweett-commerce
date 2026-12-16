using CrochetSweett.Application.Engagement;
using Microsoft.AspNetCore.Mvc;

namespace CrochetSweett.Web.Areas.Admin.Controllers;

/// <summary>"Müşteriler" giriş sayfası: mesajlar, özel sipariş talepleri ve yorumlar tek yerden; her biri kendi ekranına gider.</summary>
public sealed class CustomersController(IEngagementAdminService engagement) : AdminControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken) =>
        View(await engagement.CountsAsync(cancellationToken));
}
