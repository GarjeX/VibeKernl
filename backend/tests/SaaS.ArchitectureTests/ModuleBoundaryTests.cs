using NetArchTest.Rules;
using SaaS.SharedKernel;
using Shouldly;

namespace SaaS.ArchitectureTests;

public sealed class ModuleBoundaryTests
{
    private static readonly string[] ModuleNames =
    [
        "Auth",
        "Users",
        "Organizations",
        "Memberships",
        "RBAC",
        "AuditLogs",
        "Billing",
        "Usage",
        "FeatureFlags",
        "Notifications"
    ];

    [Fact]
    public void SharedKernel_Should_Not_Depend_On_Api_Or_Infrastructure_Packages()
    {
        var result = Types.InAssembly(typeof(ITenantContext).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                "SaaS.Api",
                "Microsoft.AspNetCore",
                "Microsoft.EntityFrameworkCore",
                "Npgsql")
            .GetResult();

        result.IsSuccessful.ShouldBeTrue(
            $"SharedKernel must remain dependency-free. Failing types: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }

    [Fact]
    public void Module_Domain_Layers_Should_Not_Depend_On_Endpoints_Or_EntityFramework()
    {
        var result = Types.InAssembly(typeof(Program).Assembly)
            .That()
            .ResideInNamespaceContaining(".Domain")
            .ShouldNot()
            .HaveDependencyOnAny(
                "Microsoft.EntityFrameworkCore",
                "Microsoft.AspNetCore",
                "Npgsql")
            .GetResult();

        result.IsSuccessful.ShouldBeTrue(
            $"Domain layers must not depend on EF Core or ASP.NET Core. Failing types: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }

    [Fact]
    public void Modules_Should_Not_Reference_Other_Modules_Internal_Domain_Or_Infrastructure()
    {
        var apiAssembly = typeof(Program).Assembly;

        foreach (var sourceModule in ModuleNames)
        {
            var forbiddenNamespaces = ModuleNames
                .Where(target => target != sourceModule)
                .SelectMany(target => new[]
                {
                    $"SaaS.Api.Modules.{target}.Infrastructure",
                    $"SaaS.Api.Modules.{target}.Endpoints"
                })
                .ToArray();

            var result = Types.InAssembly(apiAssembly)
                .That()
                .ResideInNamespace($"SaaS.Api.Modules.{sourceModule}")
                .ShouldNot()
                .HaveDependencyOnAny(forbiddenNamespaces)
                .GetResult();

            result.IsSuccessful.ShouldBeTrue(
                $"Module '{sourceModule}' must not reference internal Infrastructure/Endpoints of other modules. Failing: {string.Join(", ", result.FailingTypeNames ?? [])}");
        }
    }
}
