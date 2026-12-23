using NetArchTest.Rules;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using Xunit;

namespace TailorFit.Api.Tests.Architecture;

/// <summary>Guards the layer and module rules in docs/standards/01-aspnet-core.md.</summary>
public class ArchitectureTests
{
    private static readonly System.Reflection.Assembly Api = typeof(TailorFitDbContext).Assembly;

    private static readonly string[] ModuleNames = ["Identity", "Audit", "Measurement", "Notification", "Support", "Tailors", "Pricing", "Admin", "Compliance", "Orders", "Payments", "Riders", "Dispatch", "DesignIdeas", "Wishlists"];

    public static readonly TheoryData<string> Modules = new(ModuleNames);

    private static void AssertRule(TestResult result, string rule) =>
        Assert.True(result.IsSuccessful,
            $"{rule}. Offending types: {string.Join(", ", result.FailingTypeNames ?? Array.Empty<string>())}");

    [Theory]
    [MemberData(nameof(Modules))]
    public void Domain_depends_on_no_framework_or_outer_layer(string module)
    {
        var result = Types.InAssembly(Api)
            .That().ResideInNamespace($"TailorFit.Modules.{module}.Domain")
            .ShouldNot().HaveDependencyOnAny(
                "Microsoft.EntityFrameworkCore",
                "Microsoft.AspNetCore",
                $"TailorFit.Modules.{module}.Application",
                $"TailorFit.Modules.{module}.Infrastructure",
                $"TailorFit.Modules.{module}.Api",
                "TailorFit.BuildingBlocks.Infrastructure")
            .GetResult();

        AssertRule(result, $"{module}.Domain must stay pure");
    }

    [Theory]
    [MemberData(nameof(Modules))]
    public void Application_depends_on_no_infrastructure_or_web(string module)
    {
        var result = Types.InAssembly(Api)
            .That().ResideInNamespace($"TailorFit.Modules.{module}.Application")
            .ShouldNot().HaveDependencyOnAny(
                "Microsoft.EntityFrameworkCore",
                "Microsoft.AspNetCore",
                $"TailorFit.Modules.{module}.Infrastructure",
                $"TailorFit.Modules.{module}.Api",
                "TailorFit.BuildingBlocks.Infrastructure")
            .GetResult();

        AssertRule(result, $"{module}.Application must not reach infrastructure or the web layer");
    }

    [Theory]
    [MemberData(nameof(Modules))]
    public void Api_layer_does_not_touch_persistence(string module)
    {
        var result = Types.InAssembly(Api)
            .That().ResideInNamespace($"TailorFit.Modules.{module}.Api")
            .ShouldNot().HaveDependencyOnAny(
                "Microsoft.EntityFrameworkCore",
                $"TailorFit.Modules.{module}.Infrastructure",
                "TailorFit.BuildingBlocks.Infrastructure")
            .GetResult();

        AssertRule(result, $"{module}.Api must call application use cases, not the database");
    }

    [Theory]
    [MemberData(nameof(Modules))]
    public void Modules_use_each_other_only_through_contracts(string module)
    {
        var internals = ModuleNames
            .Where(other => other != module)
            .SelectMany(other => new[] { "Domain", "Application", "Infrastructure", "Api" }
                .Select(layer => $"TailorFit.Modules.{other}.{layer}"))
            .ToArray();

        var result = Types.InAssembly(Api)
            .That().ResideInNamespace($"TailorFit.Modules.{module}")
            .ShouldNot().HaveDependencyOnAny(internals)
            .GetResult();

        AssertRule(result, $"{module} may only use other modules' Contracts");
    }

    [Fact]
    public void Building_blocks_know_no_modules()
    {
        var result = Types.InAssembly(Api)
            .That().ResideInNamespace("TailorFit.BuildingBlocks")
            .ShouldNot().HaveDependencyOn("TailorFit.Modules")
            .GetResult();

        AssertRule(result, "BuildingBlocks must not depend on any module");
    }
}
