using Grant.Identity.Contracts;
using Grant.Identity.Domain;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Identity;

namespace Grant.UnitTests.Identity;

public sealed class PersonTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Record_should_keep_what_the_sign_in_said()
    {
        var person = Person.Record(
            UserId.Create("alice"),
            PersonName.Create("Alice Martin"),
            EmailAddress.Create("alice@example.com"),
            [GroupName.Create("sales-dba"), GroupName.Create("hr-dba"), GroupName.Create(" sales-dba ")],
            Now);

        person.Subject.Should().Be(UserId.Create("alice"));
        person.Name.Should().Be(PersonName.Create("Alice Martin"));
        person.Email.Should().Be(EmailAddress.Create("alice@example.com"));
        person.Groups.Should().Equal(GroupName.Create("hr-dba"), GroupName.Create("sales-dba"));
        person.LastSeenAt.Should().Be(Now);
    }

    [Fact]
    public void See_should_replace_the_name_email_and_groups_when_the_sighting_is_newer()
    {
        var person = Person.Record(UserId.Create("alice"), PersonName.Create("Alice"), EmailAddress.Create("alice@example.com"), [GroupName.Create("sales-dba")], Now);

        person.See(null, null, [GroupName.Create("hr-dba")], Now.AddMinutes(5));

        person.Name.Should().BeNull();
        person.Email.Should().BeNull();
        person.Groups.Should().Equal(GroupName.Create("hr-dba"));
        person.LastSeenAt.Should().Be(Now.AddMinutes(5));
    }

    [Fact]
    public void See_should_change_nothing_when_the_sighting_is_older_than_the_last_one()
    {
        var person = Person.Record(UserId.Create("alice"), PersonName.Create("Alice"), null, [GroupName.Create("hr-dba")], Now);

        person.See(PersonName.Create("Old Alice"), null, [GroupName.Create("sales-dba")], Now.AddSeconds(-1));

        person.Name.Should().Be(PersonName.Create("Alice"));
        person.Groups.Should().Equal(GroupName.Create("hr-dba"));
        person.LastSeenAt.Should().Be(Now);
    }
}
