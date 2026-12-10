using Grant.Inventory.Contracts;
using Grant.Inventory.Domain;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Identity;
using Grant.SharedKernel.Networking;

namespace Grant.UnitTests.Inventory;

public sealed class ManagedDatabaseTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 9, 0, 0, TimeSpan.Zero);
    private static readonly InventoryChange Change = new(UserId.Create("alice"), Now);
    private static readonly DeploymentEnvironment Production = DeploymentEnvironment.Define(EnvironmentName.Create("production"), EnvironmentKind.Production, Change);

    [Fact]
    public void Register_should_keep_the_given_values()
    {
        var id = DatabaseId.New(Now);

        var database = ManagedDatabase.Register(
            id,
            DatabaseName.Create("Sales"),
            DatabaseEngine.SqlServer,
            Production,
            DatabaseHosting.SelfManaged,
            HostName.Create("sales-db.internal.example"),
            PortNumber.Create(1433),
            CatalogName.Create("sales"),
            connectionSecret: null,
            DatabaseOwners.Create([UserId.Create("carol")], []),
            OfferedProfiles.Create([AccessProfile.Write, AccessProfile.Read]),
            Change);

        database.Id.Should().Be(id);
        database.Engine.Should().Be(DatabaseEngine.SqlServer);
        database.Hosting.Should().Be(DatabaseHosting.SelfManaged);
        database.Port.Should().Be(PortNumber.Create(1433));
        database.Owners.Users.Should().Equal(UserId.Create("carol"));
        database.Profiles.Should().Equal(AccessProfile.Read, AccessProfile.Write);
    }

    [Fact]
    public void ChangeProfiles_should_replace_the_profiles()
    {
        var database = Sales();

        database.ChangeProfiles(OfferedProfiles.Create([AccessProfile.Admin, AccessProfile.Write]), Change);

        database.Profiles.Should().Equal(AccessProfile.Write, AccessProfile.Admin);
        database.OfferedProfiles.Offers(AccessProfile.Read).Should().BeFalse();
    }

    [Fact]
    public void ChangeOwners_should_replace_the_owners()
    {
        var database = Sales();
        var owners = DatabaseOwners.Create([UserId.Create("dave")], [GroupName.Create("sales-dba")]);

        database.ChangeOwners(owners, Change);

        database.Owners.Should().Be(owners);
    }

    [Fact]
    public void Register_should_throw_when_engine_is_unknown()
    {
        var register = () => ManagedDatabase.Register(
            DatabaseId.New(Now),
            DatabaseName.Create("Sales"),
            (DatabaseEngine)42,
            Production,
            DatabaseHosting.SelfManaged,
            HostName.Create("sales-db.internal.example"),
            PortNumber.Create(5432),
            CatalogName.Create("sales"),
            connectionSecret: null,
            DatabaseOwners.None,
            OfferedProfiles.Create([AccessProfile.Read]),
            Change);

        register.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("engine");
    }

    [Fact]
    public void Register_should_throw_when_hosting_is_unknown()
    {
        var register = () => ManagedDatabase.Register(
            DatabaseId.New(Now),
            DatabaseName.Create("Sales"),
            DatabaseEngine.PostgreSql,
            Production,
            (DatabaseHosting)42,
            HostName.Create("sales-db.internal.example"),
            PortNumber.Create(5432),
            CatalogName.Create("sales"),
            connectionSecret: null,
            DatabaseOwners.None,
            OfferedProfiles.Create([AccessProfile.Read]),
            Change);

        register.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("hosting");
    }

    [Fact]
    public void New_should_order_identifiers_by_creation_time()
    {
        var first = DatabaseId.New(Now);
        var second = DatabaseId.New(Now.AddMilliseconds(1));

        first.Value.Version.Should().Be(7);
        first.Should().BeLessThan(second);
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
