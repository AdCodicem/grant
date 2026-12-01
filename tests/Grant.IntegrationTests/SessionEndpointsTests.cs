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

    [Fact]
    public async Task Logout_should_answer_the_provider_end_session_url_and_delete_the_cookie()
    {
        using var client = api.CreateClient("bob");

        var response = await client.PostAsync("/bff/logout", content: null, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        body.GetProperty("location").GetString().Should().StartWith(GrantApiFactory.EndSessionEndpoint + "?")
            .And.Contain("post_logout_redirect_uri=");
        response.Headers.GetValues("Set-Cookie").Should().Contain(cookie => cookie.StartsWith("__Host-grant=;", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Logout_should_return_bad_request_when_the_anti_forgery_header_is_missing()
    {
        using var client = api.CreateClient("bob");
        client.DefaultRequestHeaders.Remove("X-CSRF");

        var response = await client.PostAsync("/bff/logout", content: null, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
