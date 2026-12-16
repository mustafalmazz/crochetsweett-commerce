using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text;
using CrochetSweett.Application.Activity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace CrochetSweett.Web.Areas.Admin.Controllers;

/// <summary>
/// İki adımlı doğrulama (authenticator uygulaması: Google Authenticator, Microsoft Authenticator vb.).
/// Kurtarma kodları sadece üretildiği anda bir kez gösterilir; sayfa önbelleğe alınmaz.
/// </summary>
public sealed class SecurityController(UserManager<IdentityUser> users, SignInManager<IdentityUser> signInManager, IActivityLog activity) : AdminControllerBase
{
    private const int RecoveryCodeCount = 10;
    private const string Issuer = "CrochetSweett";

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var user = await CurrentUserAsync();
        return View(new SecurityStatus(
            await users.GetTwoFactorEnabledAsync(user),
            await users.CountRecoveryCodesAsync(user)));
    }

    [HttpGet]
    public async Task<IActionResult> Setup()
    {
        var user = await CurrentUserAsync();
        if (await users.GetTwoFactorEnabledAsync(user))
        {
            return RedirectToAction(nameof(Index));
        }

        return View(await BuildSetupAsync(user, new CodeInput()));
    }

    [HttpPost]
    public async Task<IActionResult> Setup(CodeInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var user = await CurrentUserAsync();

        if (!ModelState.IsValid || !await IsValidCodeAsync(user, input.Code))
        {
            ModelState.AddModelError(nameof(CodeInput.Code), "Kod doğrulanamadı. Uygulamadaki güncel 6 haneli kodu girin.");
            return View(await BuildSetupAsync(user, input));
        }

        await users.SetTwoFactorEnabledAsync(user, enabled: true);
        var codes = await users.GenerateNewTwoFactorRecoveryCodesAsync(user, RecoveryCodeCount) ?? [];
        await signInManager.RefreshSignInAsync(user); // güvenlik damgası değişti; oturum kopmasın
        await NoteAsync(ActivityLevel.Info, "İki adımlı doğrulama açıldı");
        return RecoveryCodes(codes);
    }

    [HttpPost]
    public async Task<IActionResult> RegenerateCodes(CodeInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var user = await CurrentUserAsync();
        if (!await users.GetTwoFactorEnabledAsync(user) || !await IsValidCodeAsync(user, input.Code))
        {
            await NoteAsync(ActivityLevel.Warning, "Kurtarma kodları yenilenmek istendi ama kod hatalıydı");
            Flash("Kod doğrulanamadı; kurtarma kodları değiştirilmedi.");
            return RedirectToAction(nameof(Index));
        }

        var codes = await users.GenerateNewTwoFactorRecoveryCodesAsync(user, RecoveryCodeCount) ?? [];
        await NoteAsync(ActivityLevel.Warning, "Kurtarma kodları yenilendi");
        return RecoveryCodes(codes);
    }

    [HttpPost]
    public async Task<IActionResult> Disable(CodeInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var user = await CurrentUserAsync();
        if (!await IsValidCodeAsync(user, input.Code))
        {
            await NoteAsync(ActivityLevel.Warning, "İki adımlı doğrulama kapatılmak istendi ama kod hatalıydı");
            Flash("Kod doğrulanamadı; iki adımlı doğrulama açık kaldı.");
            return RedirectToAction(nameof(Index));
        }

        await users.SetTwoFactorEnabledAsync(user, enabled: false);
        await users.ResetAuthenticatorKeyAsync(user); // eski telefon kaydı bir daha işe yaramasın
        await signInManager.ForgetTwoFactorClientAsync();
        await signInManager.RefreshSignInAsync(user);
        await NoteAsync(ActivityLevel.Warning, "İki adımlı doğrulama kapatıldı");
        Flash("İki adımlı doğrulama kapatıldı.");
        return RedirectToAction(nameof(Index));
    }

    private Task NoteAsync(ActivityLevel level, string summary) =>
        activity.WriteAsync(new ActivityEntry(ActivityCategory.Security, level, summary));

    private ViewResult RecoveryCodes(IEnumerable<string> codes)
    {
        Response.Headers.CacheControl = "no-store";
        return View(nameof(RecoveryCodes), codes.ToList());
    }

    private async Task<IdentityUser> CurrentUserAsync() =>
        await users.GetUserAsync(User) ?? throw new InvalidOperationException("Oturumdaki kullanıcı bulunamadı.");

    private Task<bool> IsValidCodeAsync(IdentityUser user, string? code) =>
        users.VerifyTwoFactorTokenAsync(user, users.Options.Tokens.AuthenticatorTokenProvider, TwoFactorCodes.Normalize(code));

    private async Task<SetupView> BuildSetupAsync(IdentityUser user, CodeInput input)
    {
        var key = await users.GetAuthenticatorKeyAsync(user);
        if (string.IsNullOrEmpty(key))
        {
            await users.ResetAuthenticatorKeyAsync(user);
            key = await users.GetAuthenticatorKeyAsync(user) ?? throw new InvalidOperationException("Doğrulama anahtarı üretilemedi.");
        }

        Response.Headers.CacheControl = "no-store"; // sayfa gizli anahtarı içeriyor

        var email = await users.GetEmailAsync(user) ?? string.Empty;
        var uri = string.Create(
            CultureInfo.InvariantCulture,
            $"otpauth://totp/{Uri.EscapeDataString(Issuer)}:{Uri.EscapeDataString(email)}?secret={key}&issuer={Uri.EscapeDataString(Issuer)}&digits=6");
        return new SetupView(FormatKey(key), uri, input);
    }

    /// <summary>Elle yazmayı kolaylaştırmak için 4'lü gruplar: "ABCD EFGH ...".</summary>
    private static string FormatKey(string key)
    {
        var builder = new StringBuilder();
        for (var i = 0; i < key.Length; i++)
        {
            if (i > 0 && i % 4 == 0)
            {
                builder.Append(' ');
            }

            builder.Append(char.ToUpperInvariant(key[i]));
        }

        return builder.ToString();
    }
}

public sealed record SecurityStatus(bool TwoFactorEnabled, int RecoveryCodesLeft);

public sealed record SetupView(string FormattedKey, string AuthenticatorUri, CodeInput Input);

public sealed class CodeInput
{
    [Required(ErrorMessage = "Kod gerekli.")]
    [StringLength(20, ErrorMessage = "Kod çok uzun.")]
    [Display(Name = "Doğrulama kodu")]
    public string Code { get; set; } = string.Empty;
}
