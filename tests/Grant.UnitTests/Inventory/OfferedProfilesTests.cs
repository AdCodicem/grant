using Grant.Inventory.Contracts;
using Grant.Inventory.Domain;

namespace Grant.UnitTests.Inventory;

public sealed class OfferedProfilesTests
{
    [Fact]
    public void Create_should_remove_duplicates_and_order_the_profiles()
    {
        var profiles = OfferedProfiles.Create([AccessProfile.Admin, AccessProfile.Read, AccessProfile.Admin]);

        profiles.Profiles.Should().Equal(AccessProfile.Read, AccessProfile.Admin);
        profiles.Offers(AccessProfile.Admin).Should().BeTrue();
        profiles.Offers(AccessProfile.Write).Should().BeFalse();
    }

    [Fact]
    public void Create_should_throw_when_there_is_no_profile()
    {
        var create = () => OfferedProfiles.Create([]);

        create.Should().Throw<ArgumentException>().WithParameterName("profiles");
    }

    [Fact]
    public void Create_should_throw_when_a_profile_is_unknown()
    {
        var create = () => OfferedProfiles.Create([AccessProfile.Read, (AccessProfile)42]);

        create.Should().Throw<ArgumentException>().WithParameterName("profiles");
    }

    [Fact]
    public void Equals_should_compare_the_profiles()
    {
        var first = OfferedProfiles.Create([AccessProfile.Write, AccessProfile.Read]);
        var second = OfferedProfiles.Create([AccessProfile.Read, AccessProfile.Write]);

        first.Should().Be(second);
        first.GetHashCode().Should().Be(second.GetHashCode());
        first.Should().NotBe(OfferedProfiles.Create([AccessProfile.Read]));
    }

    [Fact]
    public void AccessProfile_should_order_profiles_by_their_rights()
    {
        (AccessProfile.Read < AccessProfile.Write).Should().BeTrue();
        (AccessProfile.Write < AccessProfile.Admin).Should().BeTrue();
    }
}
