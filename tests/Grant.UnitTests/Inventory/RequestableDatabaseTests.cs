using Grant.Inventory.Contracts;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Identity;

namespace Grant.UnitTests.Inventory;

public sealed class RequestableDatabaseTests
{
    private static readonly DatabaseId Id = DatabaseId.New(new DateTimeOffset(2026, 12, 9, 9, 0, 0, TimeSpan.Zero));

    [Fact]
    public void IsRequestable_should_be_true_when_governed_owned_and_offering_a_profile()
        => Database().IsRequestable.Should().BeTrue();

    [Fact]
    public void IsRequestable_should_be_false_when_retired()
        => Database(retired: true).IsRequestable.Should().BeFalse();

    [Fact]
    public void IsRequestable_should_be_false_without_an_owner()
        => Database(users: [], groups: []).IsRequestable.Should().BeFalse();

    [Fact]
    public void IsOwnedBy_should_recognize_a_user_and_a_group_member()
    {
        var database = Database();

        database.IsOwnedBy(UserId.Create("carol"), []).Should().BeTrue();
        database.IsOwnedBy(UserId.Create("bob"), [GroupName.Create("sales-dba")]).Should().BeTrue();
        database.IsOwnedBy(UserId.Create("mallory"), [GroupName.Create("support")]).Should().BeFalse();
    }

    private static RequestableDatabase Database(UserId[]? users = null, GroupName[]? groups = null, bool retired = false)
        => new(
            Id,
            "Sales",
            DatabaseEngine.PostgreSql,
            EnvironmentKind.Production,
            users ?? [UserId.Create("carol")],
            groups ?? [GroupName.Create("sales-dba")],
            [AccessProfile.Read],
            retired);
}
