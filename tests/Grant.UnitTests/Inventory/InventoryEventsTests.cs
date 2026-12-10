using System.Text.Json.Nodes;
using Grant.Inventory.Contracts;
using Grant.Inventory.Domain;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Identity;
using Grant.SharedKernel.Messaging;
using Grant.SharedKernel.Networking;
using Grant.SharedKernel.Secrets;

namespace Grant.UnitTests.Inventory;

public sealed class InventoryEventsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);
    private static readonly InventoryChange Change = new(UserId.Create("alice"), Now);

    [Fact]
    public void Define_should_raise_environment_defined()
    {
        var environment = DeploymentEnvironment.Define(EnvironmentName.Create("staging-eu"), EnvironmentKind.NonProduction, Change);

        var defined = environment.DequeueEvents().Should().ContainSingle().Which.Should().BeOfType<EnvironmentDefinedEvent>().Subject;
        defined.Name.Should().Be("staging-eu");
        defined.Kind.Should().Be(EnvironmentKind.NonProduction);
        defined.Actor.Should().Be(UserId.Create("alice"));
        defined.OccurredAt.Should().Be(Now);
        defined.Id.Version.Should().Be(7);
        defined.Targets.Should().Equal(new AuditTarget(AuditTarget.Environment, "staging-eu"));
    }

    [Fact]
    public void Classify_should_raise_environment_reclassified_with_both_kinds()
    {
        var environment = Defined("demo", EnvironmentKind.NonProduction);

        environment.Classify(EnvironmentKind.Production, Change);

        var reclassified = environment.DequeueEvents().Should().ContainSingle().Which.Should().BeOfType<EnvironmentReclassifiedEvent>().Subject;
        reclassified.Name.Should().Be("demo");
        reclassified.PreviousKind.Should().Be(EnvironmentKind.NonProduction);
        reclassified.Kind.Should().Be(EnvironmentKind.Production);
    }

    [Fact]
    public void Classify_should_raise_nothing_when_kind_is_unchanged()
    {
        var environment = Defined("demo", EnvironmentKind.NonProduction);

        environment.Classify(EnvironmentKind.NonProduction, Change);

        environment.DequeueEvents().Should().BeEmpty();
    }

    [Fact]
    public void DequeueEvents_should_forget_the_events_handed_over()
    {
        var environment = DeploymentEnvironment.Define(EnvironmentName.Create("demo"), EnvironmentKind.NonProduction, Change);

        environment.DequeueEvents();

        environment.DequeueEvents().Should().BeEmpty();
    }

    [Fact]
    public void Register_should_raise_database_registered_with_its_attributes()
    {
        var database = ManagedDatabase.Register(
            DatabaseId.New(Now),
            DatabaseName.Create("Sales"),
            DatabaseEngine.PostgreSql,
            Defined("production", EnvironmentKind.Production),
            DatabaseHosting.SelfManaged,
            HostName.Create("sales-db.internal.example"),
            PortNumber.Create(5432),
            CatalogName.Create("sales"),
            SecretName.Create("sales-production"),
            DatabaseOwners.Create([UserId.Create("carol")], [GroupName.Create("sales-dba")]),
            OfferedProfiles.Create([AccessProfile.Read]),
            Change);

        var registered = database.DequeueEvents().Should().ContainSingle().Which.Should().BeOfType<DatabaseRegisteredEvent>().Subject;
        registered.DatabaseId.Should().Be(database.Id);
        registered.Name.Should().Be("Sales");
        registered.Environment.Should().Be("production");
        registered.EnvironmentKind.Should().Be(EnvironmentKind.Production);
        registered.ConnectionSecret.Should().Be(SecretName.Create("sales-production"));
        registered.OwnerUsers.Should().Equal(UserId.Create("carol"));
        registered.OwnerGroups.Should().Equal(GroupName.Create("sales-dba"));
        registered.Profiles.Should().Equal(AccessProfile.Read);
        registered.Targets.Should().Equal(
            new AuditTarget(AuditTarget.Database, database.Id.ToString()),
            new AuditTarget(AuditTarget.Environment, "production"));
    }

    [Fact]
    public void Edit_should_raise_only_the_fields_that_changed()
    {
        var database = Sales(out var production);

        database.Edit(
            DatabaseName.Create("Sales (EU)"),
            production,
            production,
            DatabaseHosting.SelfManaged,
            database.Host,
            PortNumber.Create(5433),
            database.Catalog,
            SecretName.Create("sales-eu"),
            Change);

        var edited = database.DequeueEvents().Should().ContainSingle().Which.Should().BeOfType<DatabaseEditedEvent>().Subject;
        edited.Name.Should().Be(new ValueChange<string>("Sales", "Sales (EU)"));
        edited.Port.Should().Be(new ValueChange<PortNumber>(PortNumber.Create(5432), PortNumber.Create(5433)));
        edited.ConnectionSecret.Should().Be(new ValueChange<SecretName?>(null, SecretName.Create("sales-eu")));
        edited.Hosting.Should().BeNull();
        edited.Host.Should().BeNull();
        edited.Catalog.Should().BeNull();
        edited.PreviousEnvironment.Should().BeNull();
        edited.Environment.Should().Be("production");
    }

    [Fact]
    public void Edit_should_raise_database_moved_when_the_environment_changes()
    {
        var database = Sales(out var production);
        var staging = Defined("staging", EnvironmentKind.NonProduction);

        database.Edit(database.Name, production, staging, database.Hosting, database.Host, database.Port, database.Catalog, null, Change);

        var events = database.DequeueEvents();
        events.Should().HaveCount(2);
        var edited = events[0].Should().BeOfType<DatabaseEditedEvent>().Subject;
        edited.PreviousEnvironment.Should().Be("production");
        edited.Environment.Should().Be("staging");
        edited.Name.Should().BeNull();
        var moved = events[1].Should().BeOfType<DatabaseMovedEvent>().Subject;
        moved.DatabaseId.Should().Be(database.Id);
        moved.PreviousEnvironment.Should().Be("production");
        moved.PreviousKind.Should().Be(EnvironmentKind.Production);
        moved.Environment.Should().Be("staging");
        moved.Kind.Should().Be(EnvironmentKind.NonProduction);
        moved.KindChanged.Should().BeTrue();
        moved.Id.Should().NotBe(edited.Id);
    }

    [Fact]
    public void Edit_should_raise_nothing_when_nothing_changes()
    {
        var database = Sales(out var production);

        database.Edit(database.Name, production, production, database.Hosting, database.Host, database.Port, database.Catalog, null, Change);

        database.DequeueEvents().Should().BeEmpty();
    }

    [Fact]
    public void Edit_should_throw_when_current_environment_is_not_the_database_s()
    {
        var database = Sales(out _);
        var staging = Defined("staging", EnvironmentKind.NonProduction);

        var edit = () => database.Edit(database.Name, staging, staging, database.Hosting, database.Host, database.Port, database.Catalog, null, Change);

        edit.Should().Throw<ArgumentException>().WithParameterName("currentEnvironment");
        database.DequeueEvents().Should().BeEmpty();
    }

    [Fact]
    public void ChangeOwners_should_raise_the_previous_and_new_owners()
    {
        var database = Sales(out _);

        database.ChangeOwners(DatabaseOwners.Create([UserId.Create("dave")], [GroupName.Create("sales-dba")]), Change);

        var changed = database.DequeueEvents().Should().ContainSingle().Which.Should().BeOfType<DatabaseOwnersChangedEvent>().Subject;
        changed.PreviousOwnerUsers.Should().Equal(UserId.Create("carol"));
        changed.PreviousOwnerGroups.Should().BeEmpty();
        changed.OwnerUsers.Should().Equal(UserId.Create("dave"));
        changed.OwnerGroups.Should().Equal(GroupName.Create("sales-dba"));
    }

    [Fact]
    public void ChangeOwners_should_raise_nothing_when_owners_are_unchanged()
    {
        var database = Sales(out _);

        database.ChangeOwners(DatabaseOwners.Create([UserId.Create("carol")], []), Change);

        database.DequeueEvents().Should().BeEmpty();
    }

    [Fact]
    public void ChangeProfiles_should_raise_the_previous_and_new_profiles()
    {
        var database = Sales(out _);

        database.ChangeProfiles(OfferedProfiles.Create([AccessProfile.Write, AccessProfile.Read]), Change);

        var changed = database.DequeueEvents().Should().ContainSingle().Which.Should().BeOfType<DatabaseProfilesChangedEvent>().Subject;
        changed.PreviousProfiles.Should().Equal(AccessProfile.Read);
        changed.Profiles.Should().Equal(AccessProfile.Read, AccessProfile.Write);
    }

    [Fact]
    public void ChangeProfiles_should_raise_nothing_when_profiles_are_unchanged()
    {
        var database = Sales(out _);

        database.ChangeProfiles(OfferedProfiles.Create([AccessProfile.Read]), Change);

        database.DequeueEvents().Should().BeEmpty();
    }

    [Fact]
    public void Retire_should_raise_database_retired()
    {
        var database = Sales(out _);

        database.Retire(Change);

        var retired = database.DequeueEvents().Should().ContainSingle().Which.Should().BeOfType<DatabaseRetiredEvent>().Subject;
        retired.DatabaseId.Should().Be(database.Id);
        retired.Name.Should().Be("Sales");
        retired.Environment.Should().Be("production");
        retired.OccurredAt.Should().Be(Now);
    }

    [Theory]
    [InlineData(ConnectionCheckOutcome.Succeeded, AuditOutcome.Succeeded)]
    [InlineData(ConnectionCheckOutcome.Unreachable, AuditOutcome.Failed)]
    [InlineData(ConnectionCheckOutcome.SecretNotConfigured, AuditOutcome.Failed)]
    public void Connection_checked_should_be_a_privileged_use_with_its_outcome(ConnectionCheckOutcome result, AuditOutcome outcome)
    {
        var id = DatabaseId.New(Now);
        var checkedEvent = new DatabaseConnectionCheckedEvent(
            id, DatabaseEngine.PostgreSql, HostName.Create("sales-db.internal.example"), PortNumber.Create(5432), "sales", null, result, null)
        {
            Id = Change.NewEventId(),
            Actor = Change.Actor,
            OccurredAt = Now,
        };

        checkedEvent.Category.Should().Be(AuditCategory.Privileged);
        checkedEvent.Outcome.Should().Be(outcome);
        checkedEvent.Targets.Should().Equal(new AuditTarget(AuditTarget.Database, id.ToString()));
    }

    [Fact]
    public void Inventory_events_should_round_trip_through_the_outbox_form()
    {
        var types = new IntegrationEventTypes();
        types.AddFrom(typeof(DatabaseId).Assembly);
        var edited = new DatabaseEditedEvent
        {
            Id = Change.NewEventId(),
            Actor = Change.Actor,
            OccurredAt = Now,
            DatabaseId = DatabaseId.New(Now),
            Environment = "production",
            Port = new ValueChange<PortNumber>(PortNumber.Create(5432), PortNumber.Create(5433)),
            ConnectionSecret = new ValueChange<SecretName?>(SecretName.Create("sales"), null),
        };

        var payload = IntegrationEventTypes.Serialize(edited);
        var read = types.Deserialize(types.NameOf(typeof(DatabaseEditedEvent)), payload);

        types.NameOf(typeof(DatabaseEditedEvent)).Should().Be("inventory.database.edited");
        read.Should().BeEquivalentTo(edited);
        var json = JsonNode.Parse(payload)!.AsObject();
        json.ContainsKey("name").Should().BeFalse();
        json["port"]!["previous"]!.GetValue<int>().Should().Be(5432);
        json["connectionSecret"]!["current"].Should().BeNull();
    }

    private static DeploymentEnvironment Defined(string name, EnvironmentKind kind)
    {
        var environment = DeploymentEnvironment.Define(EnvironmentName.Create(name), kind, Change);
        environment.DequeueEvents();
        return environment;
    }

    private static ManagedDatabase Sales(out DeploymentEnvironment production)
    {
        production = Defined("production", EnvironmentKind.Production);
        var database = ManagedDatabase.Register(
            DatabaseId.New(Now),
            DatabaseName.Create("Sales"),
            DatabaseEngine.PostgreSql,
            production,
            DatabaseHosting.SelfManaged,
            HostName.Create("sales-db.internal.example"),
            PortNumber.Create(5432),
            CatalogName.Create("sales"),
            connectionSecret: null,
            DatabaseOwners.Create([UserId.Create("carol")], []),
            OfferedProfiles.Create([AccessProfile.Read]),
            Change);
        database.DequeueEvents();
        return database;
    }
}
