using Microsoft.EntityFrameworkCore;

namespace Grant.ArchitectureTests;

/// <summary>Each module owns one PostgreSQL schema: see docs/architecture.md.</summary>
public sealed class SchemaTests
{
    private static readonly Type[] ModuleContexts =
    [
        .. new[]
        {
            typeof(Grant.Inventory.InventoryModule).Assembly,
            typeof(Grant.Access.AccessModule).Assembly,
            typeof(Grant.Audit.AuditModule).Assembly,
            typeof(Grant.Credentials.CredentialsModule).Assembly,
            typeof(Grant.Identity.IdentityModule).Assembly,
        }
        .SelectMany(assembly => assembly.GetTypes())
        .Where(type => type is { IsClass: true, IsAbstract: false } && type.IsSubclassOf(typeof(DbContext))),
    ];

    public static TheoryData<string> ContextNames() => [.. ModuleContexts.Select(type => type.FullName!)];

    [Theory]
    [MemberData(nameof(ContextNames))]
    public void Module_context_should_map_every_entity_to_one_schema(string contextName)
    {
        using var context = Create(ModuleContexts.Single(type => type.FullName == contextName));

        context.Model.GetEntityTypes()
            .Select(entity => entity.GetSchema())
            .Distinct()
            .Should().ContainSingle()
            .Which.Should().NotBeNullOrEmpty("a module's tables live in its own schema, never in public");
    }

    [Fact]
    public void Module_contexts_should_not_share_a_schema()
        => ModuleContexts
            .Select(type =>
            {
                using var context = Create(type);
                return context.Model.GetDefaultSchema();
            })
            .Should().OnlyHaveUniqueItems("no two modules read or write the same schema");

    // The model is built from the configuration alone: no connection is opened.
    private static DbContext Create(Type contextType)
    {
        var options = (DbContextOptions)Activator.CreateInstance(typeof(DbContextOptions<>).MakeGenericType(contextType))!;
        var builder = new DbContextOptionsBuilder(options).UseNpgsql("Host=localhost;Database=model-only");
        return (DbContext)Activator.CreateInstance(contextType, builder.Options)!;
    }
}
