using System.Reflection;
using NetArchTest.Rules;
using Treasury.Application.Accounts;
using Treasury.Domain;
using Treasury.Infrastructure.Bootstrap;
using Treasury.Infrastructure.Persistence;

namespace Treasury.ArchitectureTests;

/// <summary>Las reglas de capas de la constitución (principio 10), comprobadas en cada build.</summary>
public class LayerTests
{
    private static readonly Assembly Domain = typeof(Account).Assembly;
    private static readonly Assembly Application = typeof(GetAccountQuery).Assembly;
    private static readonly Assembly Infrastructure = typeof(TreasuryDbContext).Assembly;
    private static readonly Assembly Bootstrap = typeof(TreasuryInitializer).Assembly;
    private static readonly Assembly Api = typeof(Program).Assembly;

    [Fact]
    public void Domain_depends_only_on_the_base_class_library()
    {
        // Lista de lo permitido y no de lo prohibido: una dependencia nueva falla aunque nadie la haya previsto.
        Assert.All(ReferencesOf(Domain), name => Assert.StartsWith("System.", name, StringComparison.Ordinal));
    }

    [Fact]
    public void Application_does_not_know_persistence_web_or_telemetry_libraries() =>
        AssertNoDependency(
            Application,
            "Microsoft.EntityFrameworkCore", "Npgsql", "Microsoft.AspNetCore", "OpenTelemetry", "Treasury.Infrastructure", "Treasury.Api");

    [Fact]
    public void Infrastructure_does_not_know_the_api_or_the_composition_root() =>
        AssertNoDependency(Infrastructure, "Treasury.Api", "Treasury.Infrastructure.Bootstrap", "Microsoft.AspNetCore");

    [Fact]
    public void Api_does_not_know_infrastructure()
    {
        // Se mira la referencia exacta: por prefijo, "Treasury.Infrastructure" también coincidiría con Bootstrap, que sí se permite.
        Assert.DoesNotContain("Treasury.Infrastructure", ReferencesOf(Api));
        AssertNoDependency(Api, "Microsoft.EntityFrameworkCore", "Npgsql", "OpenTelemetry");
    }

    [Fact]
    public void Only_bootstrap_references_infrastructure()
    {
        Assembly[] all = [Domain, Application, Infrastructure, Bootstrap, Api];

        Assert.Equal([Bootstrap], all.Where(a => ReferencesOf(a).Contains("Treasury.Infrastructure")));
    }

    private static string[] ReferencesOf(Assembly assembly) =>
        [.. assembly.GetReferencedAssemblies().Select(reference => reference.Name!)];

    private static void AssertNoDependency(Assembly assembly, params string[] forbidden)
    {
        var result = Types.InAssembly(assembly).ShouldNot().HaveDependencyOnAny(forbidden).GetResult();

        Assert.True(result.IsSuccessful, "Types breaking the rule: " + string.Join(", ", result.FailingTypeNames ?? []));
    }
}
