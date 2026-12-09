using Grant.Identity.Contracts;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Identity;

namespace Grant.IntegrationTests.Identity;

/// <summary>The contract queries other modules ask the people directory (Access, from M02 slice 6).</summary>
public sealed class PeopleQueriesTests(GrantApiFactory api) : IClassFixture<GrantApiFactory>, IAsyncLifetime
{
    public async ValueTask InitializeAsync()
    {
        Assert.SkipUnless(api.IsAvailable, "Docker is not available or the PostgreSQL container did not start.");
        await api.ResetAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task FindPeople_should_resolve_the_people_who_signed_in()
    {
        await PeopleDirectory.RecordAsync(api, "alice", "Alice Martin", "alice@example.com");
        await PeopleDirectory.RecordAsync(api, "bob", "Bob Reader", null);

        var people = await PeopleDirectory.QueryAsync(api, new FindPeople([UserId.Create("bob"), UserId.Create("alice"), UserId.Create("nobody")]));

        people.Should().Equal(
            new PersonSummary(UserId.Create("alice"), PersonName.Create("Alice Martin"), EmailAddress.Create("alice@example.com")),
            new PersonSummary(UserId.Create("bob"), PersonName.Create("Bob Reader"), null));
    }

    [Fact]
    public async Task FindGroupMembers_should_return_the_people_seen_within_the_period_with_one_of_the_groups()
    {
        await PeopleDirectory.RecordAsync(api, "dave", "Dave Former", null, "sales-dba");
        api.Clock.Advance(TimeSpan.FromDays(31));
        await PeopleDirectory.RecordAsync(api, "alice", "Alice Martin", null, "sales-dba", "hr-dba");
        await PeopleDirectory.RecordAsync(api, "bob", "Bob Reader", null, "hr-dba");
        await PeopleDirectory.RecordAsync(api, "carol", "Carol Martinez", null);

        var sales = await PeopleDirectory.QueryAsync(api, new FindGroupMembers([GroupName.Create("sales-dba")], FindGroupMembers.DefaultWindow));
        var either = await PeopleDirectory.QueryAsync(
            api,
            new FindGroupMembers([GroupName.Create("sales-dba"), GroupName.Create("hr-dba")], FindGroupMembers.DefaultWindow));

        sales.Select(person => person.Subject.Value).Should().Equal("alice");
        either.Select(person => person.Subject.Value).Should().Equal("alice", "bob");
    }

    [Fact]
    public async Task FindGroupMembers_should_follow_the_groups_of_the_last_sign_in()
    {
        await PeopleDirectory.RecordAsync(api, "alice", "Alice Martin", null, "sales-dba");
        api.Clock.Advance(TimeSpan.FromMinutes(5));
        await PeopleDirectory.RecordAsync(api, "alice", "Alice Martin", null, "hr-dba");

        var sales = await PeopleDirectory.QueryAsync(api, new FindGroupMembers([GroupName.Create("sales-dba")], FindGroupMembers.DefaultWindow));

        sales.Should().BeEmpty();
    }
}
