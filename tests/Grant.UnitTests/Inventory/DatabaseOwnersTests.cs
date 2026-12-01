using Grant.Inventory.Domain;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Identity;

namespace Grant.UnitTests.Inventory;

public sealed class DatabaseOwnersTests
{
    [Fact]
    public void Create_should_remove_duplicates_and_order_the_owners()
    {
        var owners = DatabaseOwners.Create(
            [UserId.Create("carol"), UserId.Create("alice"), UserId.Create("carol")],
            [GroupName.Create("sales-dba"), GroupName.Create(" sales-dba ")]);

        owners.Users.Should().Equal(UserId.Create("alice"), UserId.Create("carol"));
        owners.Groups.Should().Equal(GroupName.Create("sales-dba"));
    }

    [Fact]
    public void Create_should_throw_when_there_are_too_many_users()
    {
        var create = () => DatabaseOwners.Create(
            Enumerable.Range(0, DatabaseOwners.MaxPerKind + 1).Select(index => UserId.Create($"user-{index}")),
            []);

        create.Should().Throw<ArgumentException>().WithParameterName("users");
    }

    [Fact]
    public void Create_should_throw_when_there_are_too_many_groups()
    {
        var create = () => DatabaseOwners.Create(
            [],
            Enumerable.Range(0, DatabaseOwners.MaxPerKind + 1).Select(index => GroupName.Create($"group-{index}")));

        create.Should().Throw<ArgumentException>().WithParameterName("groups");
    }

    [Fact]
    public void IsEmpty_should_be_true_only_without_users_and_groups()
    {
        DatabaseOwners.None.IsEmpty.Should().BeTrue();
        DatabaseOwners.Create([], [GroupName.Create("dba")]).IsEmpty.Should().BeFalse();
    }

    [Fact]
    public void Equals_should_compare_the_owners()
    {
        var first = DatabaseOwners.Create([UserId.Create("alice")], [GroupName.Create("dba")]);
        var second = DatabaseOwners.Create([UserId.Create("alice")], [GroupName.Create("dba")]);

        first.Should().Be(second);
        first.Should().NotBe(DatabaseOwners.None);
    }
}
