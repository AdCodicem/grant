using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Grant.IntegrationTests;

public sealed class SessionEndpointsTests(GrantApiFactory api) : IClassFixture<GrantApiFactory>, IAsyncLifetime
{
    public ValueTask InitializeAsync()
    {
        Assert.SkipUnless(api.IsAvailable, "Docker is not available or the PostgreSQL container did not start.");
        return ValueTask.CompletedTask;
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task User_should_return_the_roles_and_groups_of_the_signed_in_user()
    {
        using var client = api.CreateClient("bob", "reader");
        client.DefaultRequestHeaders.Add(TestAuthenticationHandler.GroupsHeader, "sales-dba,hr-dba");

        var user = await client.GetFromJsonAsync<JsonElement>("/bff/user", TestContext.Current.CancellationToken);

        user.GetProperty("subject").GetString().Should().Be("bob");
        user.GetProperty("roles").EnumerateArray().Select(role => role.GetString()).Should().Equal("reader");
        user.GetProperty("groups").EnumerateArray().Select(group => group.GetString()).Should().Equal("sales-dba", "hr-dba");
    }

    [Fact]
    public async Task User_should_return_unauthorized_when_anonymous()
    {
        using var client = api.CreateClient(subject: null);

        var response = await client.GetAsync("/bff/user", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
