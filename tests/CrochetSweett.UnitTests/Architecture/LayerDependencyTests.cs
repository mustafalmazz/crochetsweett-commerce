using System.Reflection;
using NetArchTest.Rules;

namespace CrochetSweett.UnitTests.Architecture;

/// <summary>
/// Katman kuralları. Bu testler kırılıyorsa bağımlılık yanlış yöne gidiyor demektir;
/// testi gevşetmek yerine kodu doğru katmana taşı.
///   Web → Infrastructure → Application → Domain
/// </summary>
public sealed class LayerDependencyTests
{
    private const string Domain = "CrochetSweett.Domain";
    private const string Application = "CrochetSweett.Application";
    private const string Infrastructure = "CrochetSweett.Infrastructure";
    private const string Web = "CrochetSweett.Web";

    private static readonly Assembly DomainAssembly = typeof(CrochetSweett.Domain.AssemblyMarker).Assembly;
    private static readonly Assembly ApplicationAssembly = typeof(CrochetSweett.Application.AssemblyMarker).Assembly;
    private static readonly Assembly InfrastructureAssembly = typeof(CrochetSweett.Infrastructure.AssemblyMarker).Assembly;

    [Fact]
    public void Domain_depends_on_nothing_else_in_the_solution_or_on_frameworks()
    {
        var result = Types.InAssembly(DomainAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(Application, Infrastructure, Web, "Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore")
            .GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    [Fact]
    public void Application_does_not_depend_on_infrastructure_or_web()
    {
        var result = Types.InAssembly(ApplicationAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(Infrastructure, Web, "Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore")
            .GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    [Fact]
    public void Infrastructure_does_not_depend_on_web()
    {
        var result = Types.InAssembly(InfrastructureAssembly)
            .ShouldNot()
            .HaveDependencyOn(Web)
            .GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    [Fact]
    public void Admin_controllers_inherit_the_authorized_base()
    {
        var result = Types.InAssembly(typeof(Program).Assembly)
            .That().ResideInNamespace("CrochetSweett.Web.Areas.Admin.Controllers")
            .And().Inherit(typeof(Microsoft.AspNetCore.Mvc.ControllerBase))
            .And().AreNotAbstract()
            .Should().Inherit(typeof(CrochetSweett.Web.Areas.Admin.Controllers.AdminControllerBase))
            .GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    private static string Describe(TestResult result) =>
        "Kural ihlali: " + string.Join(", ", result.FailingTypeNames ?? []);
}
