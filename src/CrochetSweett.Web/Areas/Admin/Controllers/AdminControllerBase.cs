using CrochetSweett.Application.Common;
using CrochetSweett.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CrochetSweett.Web.Areas.Admin.Controllers;

/// <summary>
/// Tüm admin controller'larının tabanı. Varsayılan olarak sadece Admin rolüne açıktır;
/// herkese açık bir admin action'ı (ör. giriş) gerekiyorsa [AllowAnonymous] açıkça yazılır.
/// </summary>
[Area("Admin")]
[Authorize(Roles = AdminSeeder.AdminRole)]
public abstract class AdminControllerBase : Controller
{
    public const string FlashKey = "Flash";

    /// <summary>
    /// Servis sonucunu ModelState'e aktarır. Başarılıysa true. Alan adı eşleşen hatalar alanın yanında,
    /// diğerleri ($notfound, $concurrency, form geneli) özet kutusunda görünür.
    /// </summary>
    protected bool Apply(OperationResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Succeeded)
        {
            return true;
        }

        foreach (var (field, message) in result.Errors)
        {
            ModelState.AddModelError(field.StartsWith('$') ? string.Empty : field, message);
        }

        return false;
    }

    /// <summary>Bir sonraki sayfada gösterilecek kısa başarı mesajı (PRG deseni).</summary>
    protected void Flash(string message) => TempData[FlashKey] = message;
}
