using CrochetSweett.Application.Activity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CrochetSweett.Infrastructure.Identity;

/// <summary>Hiç kullanıcı yoksa yapılandırmadaki bilgilerle tek admin hesabını oluşturur.</summary>
public sealed partial class AdminSeeder(
    UserManager<IdentityUser> userManager,
    RoleManager<IdentityRole> roleManager,
    IOptions<AdminOptions> options,
    IActivityLog activity,
    ILogger<AdminSeeder> logger)
{
    public const string AdminRole = "Admin";

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        if (!await roleManager.RoleExistsAsync(AdminRole))
        {
            EnsureSucceeded(await roleManager.CreateAsync(new IdentityRole(AdminRole)), "Admin rolü oluşturulamadı");
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (await userManager.Users.AnyAsync(cancellationToken))
        {
            return;
        }

        var email = options.Value.Email;
        var password = options.Value.InitialPassword;
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            LogAdminNotConfigured(logger);
            return;
        }

        var user = new IdentityUser { UserName = email, Email = email, EmailConfirmed = true };
        EnsureSucceeded(await userManager.CreateAsync(user, password), "Admin kullanıcısı oluşturulamadı");
        EnsureSucceeded(await userManager.AddToRoleAsync(user, AdminRole), "Admin rolü atanamadı");
        LogAdminCreated(logger);
        await activity.WriteAsync(new ActivityEntry(ActivityCategory.Security, ActivityLevel.Info, "İlk yönetici hesabı oluşturuldu") { Subject = email });
    }

    private static void EnsureSucceeded(IdentityResult result, string message)
    {
        if (!result.Succeeded)
        {
            var errors = string.Join("; ", result.Errors.Select(e => e.Description));
            throw new InvalidOperationException($"{message}: {errors}");
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Hiç kullanıcı yok ve Admin:Email / Admin:InitialPassword ayarlanmamış; admin oluşturulmadı.")]
    private static partial void LogAdminNotConfigured(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "İlk admin hesabı oluşturuldu.")]
    private static partial void LogAdminCreated(ILogger logger);
}
