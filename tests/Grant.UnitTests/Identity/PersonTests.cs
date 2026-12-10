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
            Now.AddSeconds(-2),
            Now);

        person.Subject.Should().Be(UserId.Create("alice"));
        person.Name.Should().Be(PersonName.Create("Alice Martin"));
        person.Email.Should().Be(EmailAddress.Create("alice@example.com"));
        person.Groups.Should().Equal(GroupName.Create("hr-dba"), GroupName.Create("sales-dba"));
        person.ClaimsIssuedAt.Should().Be(Now.AddSeconds(-2));
        person.LastSeenAt.Should().Be(Now);
    }

    [Fact]
    public void See_should_replace_the_name_email_and_groups_when_the_claims_were_issued_later()
    {
        var person = Person.Record(UserId.Create("alice"), PersonName.Create("Alice"), EmailAddress.Create("alice@example.com"), [GroupName.Create("sales-dba")], Now, Now);

        person.See(null, null, [GroupName.Create("hr-dba")], Now.AddMinutes(5), Now.AddMinutes(5));

        person.Name.Should().BeNull();
        person.Email.Should().BeNull();
        person.Groups.Should().Equal(GroupName.Create("hr-dba"));
        person.ClaimsIssuedAt.Should().Be(Now.AddMinutes(5));
        person.LastSeenAt.Should().Be(Now.AddMinutes(5));
    }

    [Fact]
    public void See_should_keep_the_claims_but_note_the_sighting_when_they_were_issued_before_the_kept_ones()
    {
        var person = Person.Record(UserId.Create("alice"), PersonName.Create("Alice"), null, [GroupName.Create("hr-dba")], Now, Now);

        // A refresh handled later, whose claims the provider issued before those kept.
        person.See(PersonName.Create("Old Alice"), null, [GroupName.Create("sales-dba")], Now.AddSeconds(-1), Now.AddSeconds(3));

        person.Name.Should().Be(PersonName.Create("Alice"));
        person.Groups.Should().Equal(GroupName.Create("hr-dba"));
        person.ClaimsIssuedAt.Should().Be(Now);
        person.LastSeenAt.Should().Be(Now.AddSeconds(3));
    }

    [Fact]
    public void See_should_replace_the_claims_when_they_were_issued_later_though_handled_before_the_last_sighting()
    {
        var person = Person.Record(UserId.Create("alice"), PersonName.Create("Alice"), null, [GroupName.Create("sales-dba")], Now, Now.AddSeconds(5));

        person.See(PersonName.Create("Alice Durand"), null, [GroupName.Create("hr-dba")], Now.AddSeconds(1), Now.AddSeconds(4));

        person.Name.Should().Be(PersonName.Create("Alice Durand"));
        person.Groups.Should().Equal(GroupName.Create("hr-dba"));
        person.ClaimsIssuedAt.Should().Be(Now.AddSeconds(1));
        person.LastSeenAt.Should().Be(Now.AddSeconds(5), "the last sighting stays the latest one handled");
    }
}
