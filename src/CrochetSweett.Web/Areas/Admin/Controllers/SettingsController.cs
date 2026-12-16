using Microsoft.AspNetCore.Mvc;

namespace CrochetSweett.Web.Areas.Admin.Controllers;

/// <summary>"Ayarlar" giriş sayfası: mağaza ayarları ekranlarına büyük kartlarla gider.</summary>
public sealed class SettingsController : AdminControllerBase
{
    [HttpGet]
    public IActionResult Index() => View();
}
