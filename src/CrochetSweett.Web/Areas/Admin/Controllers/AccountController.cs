using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CrochetSweett.Web.Areas.Admin.Controllers;

[AllowAnonymous]
public sealed class AccountController(SignInManager<IdentityUser> signInManager) : AdminControllerBase
{
    public const string LoginRateLimitPolicy = "admin-login";

    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToLocal(returnUrl);
        }

        return View(new LoginInput { ReturnUrl = returnUrl });
    }

    [HttpPost]
    [EnableRateLimiting(LoginRateLimitPolicy)]
    public async Task<IActionResult> Login(LoginInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (!ModelState.IsValid)
        {
            return View(input);
        }

        var result = await signInManager.PasswordSignInAsync(input.Email, input.Password, input.RememberMe, lockoutOnFailure: true);
        if (result.Succeeded)
        {
            return RedirectToLocal(input.ReturnUrl);
        }

        if (result.RequiresTwoFactor)
        {
            // Şifre doğru; Identity kısa ömürlü "2FA bekleniyor" çerezini yazdı. Kod adımına geç.
            return RedirectToAction(nameof(LoginTwoFactor), new { returnUrl = input.ReturnUrl, rememberMe = input.RememberMe });
        }

        // Hangi bilginin yanlış olduğu söylenmez (kullanıcı adı tahminine karşı).
        ModelState.AddModelError(string.Empty, result.IsLockedOut
            ? "Çok fazla hatalı deneme. Lütfen 15 dakika sonra tekrar deneyin."
            : "E-posta veya şifre hatalı.");
        return View(input);
    }

    [HttpGet]
    public async Task<IActionResult> LoginTwoFactor(string? returnUrl = null, bool rememberMe = false)
    {
        if (await signInManager.GetTwoFactorAuthenticationUserAsync() is null)
        {
            return RedirectToAction(nameof(Login), new { returnUrl });
        }

        return View(new TwoFactorLoginInput { ReturnUrl = returnUrl, RememberMe = rememberMe });
    }

    [HttpPost]
    [EnableRateLimiting(LoginRateLimitPolicy)]
    public async Task<IActionResult> LoginTwoFactor(TwoFactorLoginInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (await signInManager.GetTwoFactorAuthenticationUserAsync() is null)
        {
            // Bekleme çerezi yok ya da süresi doldu: baştan giriş.
            return RedirectToAction(nameof(Login), new { returnUrl = input.ReturnUrl });
        }

        if (!ModelState.IsValid)
        {
            return View(input);
        }

        var code = TwoFactorCodes.Normalize(input.Code);
        var result = input.UseRecoveryCode
            ? await signInManager.TwoFactorRecoveryCodeSignInAsync(code)
            : await signInManager.TwoFactorAuthenticatorSignInAsync(code, input.RememberMe, input.RememberMachine);

        if (result.Succeeded)
        {
            return RedirectToLocal(input.ReturnUrl);
        }

        ModelState.AddModelError(string.Empty, result.IsLockedOut
            ? "Çok fazla hatalı deneme. Lütfen 15 dakika sonra tekrar deneyin."
            : "Kod hatalı. Uygulamadaki güncel kodu girin.");
        return View(input);
    }

    [HttpPost]
    public async Task<IActionResult> Logout()
    {
        await signInManager.SignOutAsync();
        return RedirectToAction(nameof(Login));
    }

    private IActionResult RedirectToLocal(string? returnUrl) =>
        Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction(nameof(DashboardController.Index), "Dashboard");
}

public sealed class LoginInput
{
    [Required(ErrorMessage = "E-posta gerekli.")]
    [EmailAddress(ErrorMessage = "Geçerli bir e-posta girin.")]
    [Display(Name = "E-posta")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Şifre gerekli.")]
    [DataType(DataType.Password)]
    [Display(Name = "Şifre")]
    public string Password { get; set; } = string.Empty;

    [Display(Name = "Beni hatırla")]
    public bool RememberMe { get; set; }

    public string? ReturnUrl { get; set; }
}

public sealed class TwoFactorLoginInput
{
    [Required(ErrorMessage = "Kod gerekli.")]
    [StringLength(20, ErrorMessage = "Kod çok uzun.")]
    [Display(Name = "Doğrulama kodu")]
    public string Code { get; set; } = string.Empty;

    /// <summary>Authenticator yerine tek kullanımlık kurtarma kodu (telefon kaybolursa).</summary>
    [Display(Name = "Kurtarma kodu kullanıyorum")]
    public bool UseRecoveryCode { get; set; }

    [Display(Name = "Bu tarayıcıda 30 gün kod sorma")]
    public bool RememberMachine { get; set; }

    public bool RememberMe { get; set; }

    public string? ReturnUrl { get; set; }
}

internal static class TwoFactorCodes
{
    /// <summary>Kullanıcının kopyalarken eklediği boşluk ve tireleri kaldırır.</summary>
    public static string Normalize(string? code) =>
        (code ?? string.Empty).Replace(" ", string.Empty, StringComparison.Ordinal).Replace("-", string.Empty, StringComparison.Ordinal).Trim();
}
