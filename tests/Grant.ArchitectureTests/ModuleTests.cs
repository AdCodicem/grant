using ArchUnitNET.Domain;
using ArchUnitNET.Loader;
using ArchUnitNET.xUnitV3;
using static ArchUnitNET.Fluent.ArchRuleDefinition;

namespace Grant.ArchitectureTests;

/// <summary>The modular monolith's rules: see docs/architecture.md.</summary>
public sealed class ModuleTests
{
    private static readonly string[] Modules = ["Inventory", "Access", "Audit", "Credentials", "Identity"];

    private static readonly Architecture Architecture = new ArchLoader()
        .LoadAssemblies(
            // Both hosts declare a top-level Program: load them by name.
            System.Reflection.Assembly.Load("Grant.Host"),
            System.Reflection.Assembly.Load("Grant.MigrationService"),
            typeof(Grant.SharedKernel.Auditing.UserId).Assembly,
            typeof(Grant.Inventory.InventoryModule).Assembly,
            typeof(Grant.Inventory.Contracts.DatabaseId).Assembly,
            typeof(Grant.Access.AccessModule).Assembly,
            typeof(Grant.Audit.AuditModule).Assembly,
            typeof(Grant.Credentials.CredentialsModule).Assembly,
            typeof(Grant.Identity.IdentityModule).Assembly,
            typeof(Grant.Identity.Contracts.EmailAddress).Assembly)
        .Build();

    public static TheoryData<string, string> ModulePairs()
    {
        var pairs = new TheoryData<string, string>();
        foreach (var module in Modules)
        {
            foreach (var other in Modules.Where(other => other != module))
            {
                pairs.Add(module, other);
            }
        }

        return pairs;
    }

    [Theory]
    [MemberData(nameof(ModulePairs))]
    public void Module_should_not_depend_on_the_internals_of_another_module(string module, string other)
        => Types().That().ResideInNamespaceMatching($@"^Grant\.{module}(\..*)?$")
            .Should().NotDependOnAny(Types().That().ResideInNamespaceMatching($@"^Grant\.{other}(?!\.Contracts)(\..*)?$"))
            .Because("modules talk through each other's Contracts only, so each can change its internals or become a service")
            .Check(Architecture);

    [Fact]
    public void SharedKernel_should_not_depend_on_any_module()
        => Types().That().ResideInNamespaceMatching(@"^Grant\.SharedKernel(\..*)?$")
            .Should().NotDependOnAny(Types().That().ResideInNamespaceMatching(@"^Grant\.(Inventory|Access|Audit|Credentials|Identity)(\..*)?$"))
            .Because("every module depends on the shared kernel; the reverse would tie the modules together")
            .Check(Architecture);

    [Fact]
    public void Contracts_should_not_depend_on_entity_framework()
        => Types().That().ResideInNamespaceMatching(@"^Grant\.\w+\.Contracts(\..*)?$")
            .Should().NotDependOnAny(Types().That().ResideInNamespaceMatching(@"^Microsoft\.EntityFrameworkCore(\..*)?$"))
            .Because("contracts are what other modules see: no persistence detail leaks through them")
            .Check(Architecture);

    [Fact]
    public void Domain_should_not_depend_on_persistence_or_http()
        => Types().That().ResideInNamespaceMatching(@"^Grant\.\w+\.Domain(\..*)?$")
            .Should().NotDependOnAny(Types().That().ResideInNamespaceMatching(@"^(Microsoft\.EntityFrameworkCore|Microsoft\.AspNetCore|Grant\.\w+\.Persistence)(\..*)?$"))
            .Because("the domain holds the business rules and knows neither the database nor HTTP")
            .Check(Architecture);

    [Fact]
    public void Endpoints_should_not_use_a_DbContext()
        => Classes().That().HaveNameEndingWith("Endpoint")
            .Should().NotDependOnAny(Types().That().ResideInNamespaceMatching(@"^Grant\.\w+\.Persistence(\..*)?$"))
            .Because("endpoints send commands and queries; handlers own the data access")
            .Check(Architecture);

    [Fact]
    public void Handlers_should_be_sealed()
        => Classes().That().HaveNameEndingWith("Handler").And().ResideInNamespaceMatching(@"^Grant\.\w+\.Features(\..*)?$")
            .Should().BeSealed()
            .Because("handlers are leaves: behavior is shared through composition, not inheritance")
            .Check(Architecture);
}
