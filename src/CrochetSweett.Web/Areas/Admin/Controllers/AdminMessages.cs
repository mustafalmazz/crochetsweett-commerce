using CrochetSweett.Application.Common;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrochetSweett.Web.Areas.Admin.Controllers;

/// <summary>Birden çok admin ekranında ortak kısa metinler ve yardımcılar.</summary>
internal static class AdminMessages
{
    public const string StaleTab = "Bu sayfa başka bir sekmede değiştirildi, yenileyip tekrar deneyin.";

    /// <summary>
    /// Servis sonucunu ModelState'e aktarır (AdminControllerBase.Apply gibi); eşzamanlılık çakışmasında
    /// servisin genel mesajı yerine "başka sekmede değiştirildi" mesajı eklenir. Başarılıysa true.
    /// </summary>
    public static bool Apply(ModelStateDictionary modelState, OperationResult result)
    {
        ArgumentNullException.ThrowIfNull(modelState);
        ArgumentNullException.ThrowIfNull(result);
        if (result.Succeeded)
        {
            return true;
        }

        if (result.IsConcurrencyConflict)
        {
            modelState.AddModelError(string.Empty, StaleTab);
            return false;
        }

        foreach (var (field, message) in result.Errors)
        {
            modelState.AddModelError(field.StartsWith('$') ? string.Empty : field, message);
        }

        return false;
    }
}
