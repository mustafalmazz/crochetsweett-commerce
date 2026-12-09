using System.Globalization;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;

namespace CrochetSweett.Web.Localization;

/// <summary>
/// Model binding'in kendi hata mesajları (ör. sayı alanına harf yazılması) varsayılan olarak İngilizcedir.
/// Admin her zaman TR, vitrin TR/EN olduğu için mesaj o anki dile göre seçilir.
/// </summary>
internal static class ModelBindingMessages
{
    public static void Configure(DefaultModelBindingMessageProvider provider)
    {
        provider.SetValueMustNotBeNullAccessor(_ => Pick("Bu alan boş bırakılamaz.", "This field is required."));
        provider.SetMissingBindRequiredValueAccessor(_ => Pick("Bu alan boş bırakılamaz.", "This field is required."));
        provider.SetMissingKeyOrValueAccessor(() => Pick("Bu alan boş bırakılamaz.", "This field is required."));
        provider.SetMissingRequestBodyRequiredValueAccessor(() => Pick("İstek boş geldi.", "The request was empty."));
        provider.SetAttemptedValueIsInvalidAccessor((value, _) => Pick($"\"{value}\" geçerli bir değer değil.", $"\"{value}\" is not a valid value."));
        provider.SetNonPropertyAttemptedValueIsInvalidAccessor(value => Pick($"\"{value}\" geçerli bir değer değil.", $"\"{value}\" is not a valid value."));
        provider.SetUnknownValueIsInvalidAccessor(_ => Pick("Girilen değer geçerli değil.", "The value is not valid."));
        provider.SetNonPropertyUnknownValueIsInvalidAccessor(() => Pick("Girilen değer geçerli değil.", "The value is not valid."));
        provider.SetValueIsInvalidAccessor(value => Pick($"\"{value}\" geçerli bir değer değil.", $"\"{value}\" is not a valid value."));
        provider.SetValueMustBeANumberAccessor(_ => Pick("Bu alana sayı girilmelidir.", "Please enter a number."));
        provider.SetNonPropertyValueMustBeANumberAccessor(() => Pick("Bu alana sayı girilmelidir.", "Please enter a number."));
    }

    private static string Pick(string turkish, string english) =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == SiteCultures.Turkish ? turkish : english;
}
