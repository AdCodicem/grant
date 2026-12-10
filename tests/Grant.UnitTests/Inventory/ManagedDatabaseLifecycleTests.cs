using Grant.Inventory.Contracts;
using Grant.Inventory.Domain;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Networking;
using Grant.SharedKernel.Secrets;

namespace Grant.UnitTests.Inventory;

public sealed class ManagedDatabaseLifecycleTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 9, 0, 0, TimeSpan.Zero);
    private static readonly InventoryChange Change = new(UserId.Create("alice"), Now);
    private static readonly DeploymentEnvironment Production = DeploymentEnvironment.Define(EnvironmentName.Create("production"), EnvironmentKind.Production, Change);
    private static readonly DeploymentEnvironment Staging = DeploymentEnvironment.Define(EnvironmentName.Create("staging"), EnvironmentKind.NonProduction, Change);

    [Fact]
    public void Edit_should_change_every_attribute_but_the_engine()
    {
        var database = Sales();

        database.Edit(
            DatabaseName.Create("Sales (EU)"),
            Production,
            Staging,
            DatabaseHosting.AmazonRds,
            HostName.Create("sales.cluster.eu-west-1.rds.amazonaws.com"),
            PortNumber.Create(5433),
            CatalogName.Create("sales_eu"),
            SecretName.Create("sales-eu"),
            Change);

        database.Name.Should().Be(DatabaseName.Create("Sales (EU)"));
        database.Environment.Should().Be(EnvironmentName.Create("staging"));
        database.Hosting.Should().Be(DatabaseHosting.AmazonRds);
        database.Host.Should().Be(HostName.Create("sales.cluster.eu-west-1.rds.amazonaws.com"));
        database.Port.Should().Be(PortNumber.Create(5433));
        database.Catalog.Should().Be(CatalogName.Create("sales_eu"));
        database.ConnectionSecret.Should().Be(SecretName.Create("sales-eu"));
        database.Engine.Should().Be(DatabaseEngine.PostgreSql);
    }

    [Fact]
    public void Edit_should_throw_when_hosting_is_unknown()
    {
        var database = Sales();

        var edit = () => database.Edit(database.Name, Production, Production, (DatabaseHosting)9, database.Host, database.Port, database.Catalog, null, Change);

        edit.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("hosting");
    }

    [Fact]
    public void Retire_should_record_when()
    {
        var database = Sales();

        database.Retire(Change);

        database.IsRetired.Should().BeTrue();
        database.RetiredAt.Should().Be(Now);
    }

    [Fact]
    public void Register_should_create_a_governed_database()
    {
        var database = Sales();

        database.IsRetired.Should().BeFalse();
        database.RetiredAt.Should().BeNull();
    }

    [Fact]
    public void Edit_should_throw_when_database_is_retired()
    {
        var database = Sales();
        database.Retire(Change);

        var edit = () => database.Edit(DatabaseName.Create("Other"), Production, Production, database.Hosting, database.Host, database.Port, database.Catalog, null, Change);

        edit.Should().Throw<InvalidOperationException>();
        database.Name.Should().Be(DatabaseName.Create("Sales"));
    }

    [Fact]
    public void ChangeOwners_should_throw_when_database_is_retired()
    {
        var database = Sales();
        database.Retire(Change);

        var change = () => database.ChangeOwners(DatabaseOwners.Create([UserId.Create("mallory")], []), Change);

        change.Should().Throw<InvalidOperationException>();
        database.Owners.IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void ChangeProfiles_should_throw_when_database_is_retired()
    {
        var database = Sales();
        database.Retire(Change);

        var change = () => database.ChangeProfiles(OfferedProfiles.Create([AccessProfile.Admin]), Change);

        change.Should().Throw<InvalidOperationException>();
        database.Profiles.Should().Equal(AccessProfile.Read);
    }

    [Fact]
    public void Retire_should_throw_when_database_is_already_retired()
    {
        var database = Sales();
        database.Retire(Change);

        var retire = () => database.Retire(Change with { At = Now.AddDays(1) });

        retire.Should().Throw<InvalidOperationException>();
        database.RetiredAt.Should().Be(Now);
    }

    private static ManagedDatabase Sales() => ManagedDatabase.Register(
        DatabaseId.New(Now),
        DatabaseName.Create("Sales"),
        DatabaseEngine.PostgreSql,
        Production,
        DatabaseHosting.SelfManaged,
        HostName.Create("sales-db.internal.example"),
        PortNumber.Create(5432),
        CatalogName.Create("sales"),
        connectionSecret: null,
        DatabaseOwners.None,
        OfferedProfiles.Create([AccessProfile.Read]),
        Change);
}
