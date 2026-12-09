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
public abstract class AdminControllerBase : Controller;
