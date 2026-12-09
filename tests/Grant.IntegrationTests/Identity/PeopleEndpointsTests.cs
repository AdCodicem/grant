using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Grant.IntegrationTests.Identity;

public sealed class PeopleEndpointsTests(GrantApiFactory api) : IClassFixture<GrantApiFactory>, IAsyncLifetime
{
    private const string People = PeopleDirectory.People;
    private const string BobSubject = "8b5e3d6a-1f2c-4e7b-9a0d-3c4b5a6d7e8f";

    public async ValueTask InitializeAsync()
    {
        Assert.SkipUnless(api.IsAvailable, "Docker is not available or the PostgreSQL container did not start.");
        await api.ResetAsync();
        await PeopleDirectory.RecordAsync(api, "alice", "Alice Martin", "alice@example.com", "sales-dba");
        await PeopleDirectory.RecordAsync(api, BobSubject, "Bob Reader", "bob@example.org");
        await PeopleDirectory.RecordAsync(api, "carol", "Carol Martinez", null, "hr-dba");
        await PeopleDirectory.RecordAsync(api, "svc-batch", null, null);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task SearchPeople_should_find_people_by_part_of_their_name_case_aside()
    {
        using var client = api.CreateClient("dave");

        var people = await client.GetFromJsonAsync<JsonElement>($"{People}?search=MARTIN", TestContext.Current.CancellationToken);

        Subjects(people).Should().Equal("alice", "carol");
        people[0].GetProperty("name").GetString().Should().Be("Alice Martin");
        people[0].GetProperty("email").GetString().Should().Be("alice@example.com");
    }

    [Fact]
    public async Task SearchPeople_should_find_people_by_part_of_their_email()
    {
        using var client = api.CreateClient("dave");

        var people = await client.GetFromJsonAsync<JsonElement>($"{People}?search=example.ORG", TestContext.Current.CancellationToken);

        Subjects(people).Should().Equal(BobSubject);
    }

    [Theory]
    [InlineData("8B5E3D", BobSubject)]
    [InlineData("svc-", "svc-batch")]
    [InlineData("3d6a")]
    public async Task SearchPeople_should_find_people_by_the_start_of_their_subject(string search, params string[] expected)
    {
        using var client = api.CreateClient("dave");

        var people = await client.GetFromJsonAsync<JsonElement>($"{People}?search={search}", TestContext.Current.CancellationToken);

        Subjects(people).Should().Equal(expected);
    }

    [Fact]
    public async Task SearchPeople_should_match_like_wildcards_literally()
    {
        await PeopleDirectory.RecordAsync(api, "erin", "Erin_O'Neil", null);
        await PeopleDirectory.RecordAsync(api, "frank", "ErinXO'Neil", null);
        using var client = api.CreateClient("dave");

        var underscore = await client.GetFromJsonAsync<JsonElement>($"{People}?search=n_O", TestContext.Current.CancellationToken);
        var percent = await client.GetFromJsonAsync<JsonElement>($"{People}?search=%25", TestContext.Current.CancellationToken);

        Subjects(underscore).Should().Equal("erin");
        Subjects(percent).Should().BeEmpty();
    }

    [Fact]
    public async Task SearchPeople_should_return_at_most_20_people_by_name()
    {
        await RecordManyAsync(25);
        using var client = api.CreateClient("dave");

        var people = await client.GetFromJsonAsync<JsonElement>($"{People}?search=member", TestContext.Current.CancellationToken);

        Subjects(people).Should().HaveCount(20).And.StartWith("member-01").And.EndWith("member-20");
    }

    [Fact]
    public async Task SearchPeople_should_resolve_the_subjects_given_by_name_with_null_for_what_is_unknown()
    {
        using var client = api.CreateClient("dave");

        var people = await client.GetFromJsonAsync<JsonElement>(
            $"{People}?subject=svc-batch&subject=carol&subject=alice&subject=never-signed-in",
            TestContext.Current.CancellationToken);

        Subjects(people).Should().Equal("alice", "carol", "svc-batch");
        people[1].GetProperty("email").ValueKind.Should().Be(JsonValueKind.Null);
        people[2].GetProperty("name").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task SearchPeople_should_search_among_the_subjects_when_both_are_given()
    {
        using var client = api.CreateClient("dave");

        var people = await client.GetFromJsonAsync<JsonElement>(
            $"{People}?search=martin&subject=alice&subject={BobSubject}",
            TestContext.Current.CancellationToken);

        Subjects(people).Should().Equal("alice");
    }

    public static TheoryData<string> InvalidQueries() =>
    [
        string.Empty,
        "?search=",
        "?search=%20%20",
        $"?search={new string('x', 101)}",
        "?subject=with%20space",
        $"?{string.Join('&', Enumerable.Range(0, 101).Select(index => $"subject=user-{index}"))}",
    ];

    [Theory]
    [MemberData(nameof(InvalidQueries))]
    public async Task SearchPeople_should_return_bad_request_when_the_query_is_invalid(string query)
    {
        using var client = api.CreateClient("dave");

        var response = await client.GetAsync($"{People}{query}", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
    }

    [Fact]
    public async Task SearchPeople_should_return_unauthorized_when_anonymous()
    {
        using var client = api.CreateClient(subject: null);

        var response = await client.GetAsync($"{People}?search=alice", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    private async Task RecordManyAsync(int count)
    {
        foreach (var index in Enumerable.Range(1, count))
        {
            await PeopleDirectory.RecordAsync(api, $"member-{index:00}", $"Member {index:00}", null);
        }
    }

    private static string?[] Subjects(JsonElement people)
        => [.. people.EnumerateArray().Select(person => person.GetProperty("subject").GetString())];
}
