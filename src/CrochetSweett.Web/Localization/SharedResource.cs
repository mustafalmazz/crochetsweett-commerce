namespace CrochetSweett.Web.Localization;

/// <summary>
/// Ortak çeviri kaynağı. Metinler Resources/Localization/SharedResource.{en,tr}.resx dosyalarındadır.
/// View'larda: <c>@inject IStringLocalizer&lt;SharedResource&gt; T</c> ve <c>@T["Key"]</c>.
/// Anahtarlar İngilizce ve noktalı ad alanı biçimindedir (ör. "Nav.Shop").
/// </summary>
#pragma warning disable CA1052 // IStringLocalizer<T> için tip parametresi olarak kullanılır, örneklenmez.
public sealed class SharedResource
#pragma warning restore CA1052
{
    private SharedResource()
    {
    }
}
