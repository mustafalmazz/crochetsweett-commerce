using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CrochetSweett.Web.Controllers;

/// <summary>
/// Hata sayfaları. UseExceptionHandler ve UseStatusCodePagesWithReExecute buraya yönlendirir.
/// Ayrıntı (stack trace vb.) asla ziyaretçiye gösterilmez; loglara yazılır.
/// </summary>
[AllowAnonymous]
[IgnoreAntiforgeryToken]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class ErrorController : Controller
{
    [Route("error/{statusCode:int}")]
    public IActionResult Index(int statusCode)
    {
        var code = statusCode is >= 400 and <= 599 ? statusCode : 500;
        Response.StatusCode = code;
        return View("Error", code);
    }
}
