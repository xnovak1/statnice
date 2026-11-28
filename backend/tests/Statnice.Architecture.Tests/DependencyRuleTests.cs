using System.Reflection;
using NetArchTest.Rules;
using TestResult = NetArchTest.Rules.TestResult;

namespace Statnice.Architecture.Tests;

/// <summary>
/// Enforces the clean-architecture dependency rule (ADR-0006): dependencies point inwards only,
/// Api → Application → Domain and Infrastructure → Application → Domain.
/// </summary>
public sealed class DependencyRuleTests
{
    private const string Domain = "Statnice.Domain";
    private const string Application = "Statnice.Application";
    private const string Infrastructure = "Statnice.Infrastructure";
    private const string Api = "Statnice.Api";

    private static readonly string[] Frameworks =
    [
        "Microsoft.AspNetCore",
        "Microsoft.EntityFrameworkCore",
        "Npgsql",
        "Pgvector",
    ];

    [Fact]
    public void Domain_depends_on_no_other_layer_or_framework()
    {
        AssertNoDependency(Domain, [Application, Infrastructure, Api, .. Frameworks]);
    }

    [Fact]
    public void Application_depends_only_on_domain()
    {
        AssertNoDependency(Application, [Infrastructure, Api, .. Frameworks]);
    }

    [Fact]
    public void Infrastructure_does_not_depend_on_api()
    {
        AssertNoDependency(Infrastructure, [Api]);
    }

    [Fact]
    public void Api_uses_infrastructure_only_in_the_composition_root()
    {
        var result = Types.InAssembly(Load(Api))
            .That().DoNotResideInNamespace(CompositionRootNamespace)
            .And().DoNotHaveNameStartingWith("Program")
            .ShouldNot().HaveDependencyOnAny(Infrastructure)
            .GetResult();

        Assert.True(result.IsSuccessful, Describe(Api, result));
    }

    /// <summary>The namespace of the Api's DI composition root, the only place allowed to see Infrastructure.</summary>
    private const string CompositionRootNamespace = "Statnice.Api.Composition";

    private static void AssertNoDependency(string layer, string[] forbidden)
    {
        var result = Types.InAssembly(Load(layer))
            .ShouldNot().HaveDependencyOnAny(forbidden)
            .GetResult();

        Assert.True(result.IsSuccessful, Describe(layer, result));
    }

    private static Assembly Load(string name) => Assembly.Load(name);

    private static string Describe(string layer, TestResult result) =>
        $"{layer} breaks the dependency rule in: "
        + string.Join(", ", result.FailingTypeNames ?? []);
}
