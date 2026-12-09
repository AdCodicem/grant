using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Grant.IntegrationTests.Inventory;
using static Grant.IntegrationTests.Access.AccessApi;

namespace Grant.IntegrationTests.Access;

public sealed class RequestsEndpointsTests(GrantApiFactory api) : IClassFixture<GrantApiFactory>, IAsyncLifetime
{
    private const string AdminSubject = InventoryApi.Admin;
    private const string AdminRole = InventoryApi.AdminRole;

    // Sales (production) and Sales (staging) are owned by carol, by name, and the sales-dba group;
    // they offer read and write. bob requests, erin is in sales-dba, dave owns nothing.
    private const string Requester = "bob";
    private const string Owner = "carol";
    private const string GroupOwner = "erin";
    private const string OwnerGroup = "sales-dba";
    private const string Stranger = "dave";

    private string _production = "";
    private string _staging = "";

    public async ValueTask InitializeAsync()
    {
        Assert.SkipUnless(api.IsAvailable, "Docker is not available or the PostgreSQL container did not start.");
        await api.ResetAsync();
        using var admin = Admin();
        await InventoryApi.DefineEnvironmentAsync(admin, "production", "production");
        await InventoryApi.DefineEnvironmentAsync(admin, "staging", "non-production");
        _production = await InventoryApi.RegisterAsync(admin, InventoryApi.SalesProduction());
        _staging = await InventoryApi.RegisterAsync(admin, InventoryApi.SalesStaging(payload =>
        {
            payload["owners"] = new { users = new[] { Owner }, groups = new[] { OwnerGroup } };
            payload["profiles"] = new[] { "read", "write" };
        }));
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private HttpClient Admin() => api.Client(AdminSubject, roles: AdminRole);

    private HttpClient As(string subject, string? groups = null) => api.Client(subject, groups);

    [Fact]
    public async Task SubmitRequest_should_grant_at_once_when_the_policy_approves_reading_outside_production()
    {
        using var bob = As(Requester);

        using var response = await SubmitAsync(bob, _staging, profile: "read", duration: "01:00:00");

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var request = await BodyAsync(response);
        response.Headers.Location!.ToString().Should().Be($"{Requests}/{request.GetProperty("id").GetString()}");
        request.GetProperty("status").GetString().Should().Be("approved");
        request.GetProperty("grant").GetProperty("state").GetString().Should().Be("active");
        request.GetProperty("grant").GetProperty("end").GetDateTimeOffset().Should().Be(GrantApiFactory.Now.AddHours(1));
        request.GetProperty("policy").GetProperty("source").GetString().Should().Be("environment-kind");
        request.GetProperty("database").GetProperty("name").GetString().Should().Be("Sales (staging)");
        HistoryKinds(request).Should().Equal("submitted", "approved-by-policy");
        request.GetProperty("actions").EnumerateArray().Select(action => action.GetString()).Should().Equal("relinquish");
    }

    [Theory]
    [InlineData(Owner, null, false)]
    [InlineData(GroupOwner, OwnerGroup, false)]
    [InlineData(AdminSubject, null, true)]
    public async Task SubmitRequest_should_wait_for_another_owner_when_the_requester_may_change_the_policy(string subject, string? groups, bool administrator)
    {
        using var requester = administrator ? Admin() : As(subject, groups);

        using var response = await SubmitAsync(requester, _staging, profile: "read", duration: "01:00:00");

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var request = await BodyAsync(response);
        request.GetProperty("status").GetString().Should().Be("pending");
        request.GetProperty("policy").GetProperty("autoApproval").ValueKind.Should().Be(JsonValueKind.Null);
        HistoryKinds(request).Should().Equal("submitted");
    }

    [Fact]
    public async Task SubmitRequest_should_not_let_an_owner_approve_their_own_request_through_a_policy_they_wrote()
    {
        using var carol = As(Owner);
        using var erin = As(GroupOwner, OwnerGroup);
        using var loosened = await carol.PutAsJsonAsync(
            PolicyOf(_staging),
            new { approvals = 1, maxDuration = "90.00:00:00", autoApproval = new { upTo = "write", maxDuration = "90.00:00:00" } },
            Cancellation);
        loosened.StatusCode.Should().Be(HttpStatusCode.OK);

        var route = await SubmitOkAsync(carol, _staging, profile: "write", duration: "90.00:00:00");

        (await ReadAsync(carol, route)).GetProperty("status").GetString().Should().Be("pending");
        using var approved = await ActAsync(erin, route, "approve");
        approved.StatusCode.Should().Be(HttpStatusCode.OK);
        HistoryKinds(await BodyAsync(approved)).Should().Equal("submitted", "approved");
    }

    [Fact]
    public async Task SubmitRequest_should_return_conflict_when_a_sole_owner_asks_what_the_policy_would_approve_alone()
    {
        using var admin = Admin();
        var billing = await InventoryApi.RegisterAsync(admin, InventoryApi.SalesStaging(payload =>
        {
            payload["name"] = "Billing (staging)";
            payload["catalog"] = "billing";
            payload["owners"] = new { users = new[] { Owner }, groups = Array.Empty<string>() };
        }));
        using var carol = As(Owner);

        using var response = await SubmitAsync(carol, billing, profile: "read", duration: "01:00:00");

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task ApproveRequest_should_make_a_grant_that_expires_on_its_own_when_an_owner_approves_production_write_access()
    {
        using var bob = As(Requester);
        using var carol = As(Owner);
        var route = await SubmitOkAsync(bob, _production);
        (await ReadAsync(bob, route)).GetProperty("status").GetString().Should().Be("pending");

        using var approved = await ActAsync(carol, route, "approve", new { comment = "For INC-4211 only." });

        approved.StatusCode.Should().Be(HttpStatusCode.OK);
        var grant = (await BodyAsync(approved)).GetProperty("grant");
        grant.GetProperty("state").GetString().Should().Be("active");
        api.Clock.Advance(TimeSpan.FromHours(4));
        (await ReadAsync(bob, route)).GetProperty("grant").GetProperty("state").GetString().Should().Be("expired");
        (await api.SweepAsync()).Expired.Should().Be(1);
        var expired = await ReadAsync(bob, route);
        HistoryKinds(expired).Should().Equal("submitted", "approved", "expired");
        expired.GetProperty("history")[1].GetProperty("comment").GetString().Should().Be("For INC-4211 only.");
        expired.GetProperty("history")[1].GetProperty("actor").GetString().Should().Be(Owner);
    }

    [Fact]
    public async Task ApproveRequest_should_return_forbidden_when_the_owner_approves_their_own_request()
    {
        using var carol = As(Owner);
        var route = await SubmitOkAsync(carol, _production);

        using var response = await ActAsync(carol, route, "approve");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ApproveRequest_should_return_forbidden_when_an_administrator_does_not_own_the_database()
    {
        using var bob = As(Requester);
        using var admin = Admin();
        var route = await SubmitOkAsync(bob, _production);

        using var response = await ActAsync(admin, route, "approve");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ApproveRequest_should_return_not_found_when_the_caller_neither_owns_the_database_nor_asked()
    {
        using var bob = As(Requester);
        using var dave = As(Stranger);
        var route = await SubmitOkAsync(bob, _production);

        using var read = await dave.GetAsync(route, Cancellation);
        using var approve = await ActAsync(dave, route, "approve");

        read.StatusCode.Should().Be(HttpStatusCode.NotFound);
        approve.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ApproveRequest_should_need_two_different_owners_when_the_policy_asks_two_approvals()
    {
        using var admin = Admin();
        using var policy = await PutAsync(admin, PolicyOf(_production), new { approvals = 2, maxDuration = "08:00:00", autoApproval = (object?)null });
        policy.EnsureSuccessStatusCode();
        using var bob = As(Requester);
        using var carol = As(Owner);
        using var erin = As(GroupOwner, OwnerGroup);
        var route = await SubmitOkAsync(bob, _production);

        using var first = await ActAsync(carol, route, "approve");
        using var twice = await ActAsync(carol, route, "approve");
        using var second = await ActAsync(erin, route, "approve");

        (await BodyAsync(first)).GetProperty("status").GetString().Should().Be("pending");
        twice.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var approved = await BodyAsync(second);
        approved.GetProperty("status").GetString().Should().Be("approved");
        approved.GetProperty("approvalsReceived").GetInt32().Should().Be(2);
    }

    [Fact]
    public async Task ApproveRequest_should_keep_the_policy_of_the_submission_when_the_policy_changes_afterwards()
    {
        using var bob = As(Requester);
        using var carol = As(Owner);
        using var admin = Admin();
        var route = await SubmitOkAsync(bob, _production);
        using var stricter = await PutAsync(admin, $"{Policies}/production", new { approvals = 2, maxDuration = "02:00:00", autoApproval = (object?)null });
        stricter.EnsureSuccessStatusCode();

        using var approved = await ActAsync(carol, route, "approve");

        var request = await BodyAsync(approved);
        request.GetProperty("status").GetString().Should().Be("approved");
        request.GetProperty("policy").GetProperty("approvals").GetInt32().Should().Be(1);
        request.GetProperty("duration").GetString().Should().Be("04:00:00");
    }

    [Fact]
    public async Task ApproveRequest_should_stop_counting_a_group_the_approver_no_longer_has()
    {
        using var bob = As(Requester);
        using var erinWithoutGroup = As(GroupOwner);
        var route = await SubmitOkAsync(bob, _production);

        using var response = await ActAsync(erinWithoutGroup, route, "approve");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task RefuseRequest_should_need_a_comment_and_end_the_request()
    {
        using var bob = As(Requester);
        using var carol = As(Owner);
        var route = await SubmitOkAsync(bob, _production);

        using var withoutComment = await ActAsync(carol, route, "refuse");
        using var refused = await ActAsync(carol, route, "refuse", new { comment = "Use the replica." });
        using var approveAfter = await ActAsync(As(GroupOwner, OwnerGroup), route, "approve");

        withoutComment.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        refused.StatusCode.Should().Be(HttpStatusCode.OK);
        var request = await BodyAsync(refused);
        request.GetProperty("status").GetString().Should().Be("refused");
        request.GetProperty("grant").ValueKind.Should().Be(JsonValueKind.Null);
        approveAfter.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task CancelRequest_should_let_only_the_requester_cancel_a_pending_request()
    {
        using var bob = As(Requester);
        using var carol = As(Owner);
        var route = await SubmitOkAsync(bob, _production);

        using var byOwner = await ActAsync(carol, route, "cancel");
        using var cancelled = await ActAsync(bob, route, "cancel");
        using var again = await ActAsync(bob, route, "cancel");

        byOwner.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await BodyAsync(cancelled)).GetProperty("status").GetString().Should().Be("cancelled");
        again.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task SubmitRequest_should_lapse_when_no_one_decides_within_24_hours()
    {
        using var bob = As(Requester);
        using var carol = As(Owner);
        var route = await SubmitOkAsync(bob, _production);
        api.Clock.Advance(TimeSpan.FromHours(24));

        (await ReadAsync(bob, route)).GetProperty("status").GetString().Should().Be("lapsed");
        using var approve = await ActAsync(carol, route, "approve");
        approve.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ApprovalsOf(carol)).Should().BeEmpty();
        (await api.SweepAsync()).Lapsed.Should().Be(1);
        HistoryKinds(await ReadAsync(bob, route)).Should().Equal("submitted", "lapsed");
        using var again = await SubmitAsync(bob, _production);
        again.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task SubmitRequest_should_schedule_the_grant_when_the_request_names_a_start()
    {
        using var bob = As(Requester);
        using var carol = As(Owner);
        var start = GrantApiFactory.Now.AddDays(2);
        var route = await SubmitOkAsync(bob, _production, start: start);

        using var approved = await ActAsync(carol, route, "approve");

        var grant = (await BodyAsync(approved)).GetProperty("grant");
        grant.GetProperty("state").GetString().Should().Be("scheduled");
        grant.GetProperty("start").GetDateTimeOffset().Should().Be(start);
        api.Clock.Advance(TimeSpan.FromDays(2));
        (await ReadAsync(bob, route)).GetProperty("grant").GetProperty("state").GetString().Should().Be("active");
    }

    [Fact]
    public async Task SubmitRequest_should_keep_the_start_in_utc_when_the_request_names_it_with_another_offset()
    {
        using var bob = As(Requester);
        var start = GrantApiFactory.Now.AddDays(2).ToOffset(TimeSpan.FromHours(2));

        var route = await SubmitOkAsync(bob, _production, start: start);

        var stored = (await ReadAsync(bob, route)).GetProperty("start").GetDateTimeOffset();
        stored.Should().Be(start);
        stored.Offset.Should().Be(TimeSpan.Zero);
    }

    [Fact]
    public async Task GetRequest_should_answer_its_version_as_the_entity_tag()
    {
        using var bob = As(Requester);
        var route = await SubmitOkAsync(bob, _production);

        using var response = await bob.GetAsync(route, Cancellation);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var version = (await BodyAsync(response)).GetProperty("version").GetString();
        response.Headers.ETag.Should().NotBeNull();
        response.Headers.ETag!.Tag.Should().Be($"\"{version}\"");
    }

    [Fact]
    public async Task RelinquishGrant_should_let_only_the_requester_give_the_grant_up()
    {
        using var bob = As(Requester);
        using var carol = As(Owner);
        var route = await SubmitOkAsync(bob, _staging, profile: "read", duration: "01:00:00");

        using var byOwner = await ActAsync(carol, route, "relinquish");
        using var relinquished = await ActAsync(bob, route, "relinquish");
        using var again = await ActAsync(bob, route, "relinquish");

        byOwner.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await BodyAsync(relinquished)).GetProperty("grant").GetProperty("state").GetString().Should().Be("relinquished");
        again.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task RevokeGrant_should_let_an_owner_or_an_administrator_end_the_grant_with_a_reason()
    {
        using var bob = As(Requester);
        using var carol = As(Owner);
        using var admin = Admin();
        var first = await SubmitOkAsync(bob, _staging, profile: "read", duration: "01:00:00");

        using var byRequester = await ActAsync(bob, first, "revoke", new { reason = "Mine." });
        using var withoutReason = await ActAsync(carol, first, "revoke");
        using var revoked = await ActAsync(carol, first, "revoke", new { reason = "Left the team." });
        var second = await SubmitOkAsync(bob, _staging, profile: "read", duration: "01:00:00");
        using var byAdmin = await ActAsync(admin, second, "revoke", new { reason = "Incident." });

        byRequester.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        withoutReason.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var request = await BodyAsync(revoked);
        request.GetProperty("grant").GetProperty("state").GetString().Should().Be("revoked");
        request.GetProperty("history").EnumerateArray().Last().GetProperty("comment").GetString().Should().Be("Left the team.");
        byAdmin.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task SubmitRequest_should_return_conflict_while_the_requester_has_an_open_request_on_the_database()
    {
        using var bob = As(Requester);
        await SubmitOkAsync(bob, _staging, profile: "read", duration: "01:00:00");

        using var second = await SubmitAsync(bob, _staging, profile: "read", duration: "01:00:00");
        api.Clock.Advance(TimeSpan.FromHours(1));
        using var afterExpiry = await SubmitAsync(bob, _staging, profile: "read", duration: "01:00:00");

        second.StatusCode.Should().Be(HttpStatusCode.Conflict);
        afterExpiry.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task SubmitRequest_should_accept_only_one_of_two_concurrent_requests()
    {
        using var bob = As(Requester);

        var responses = await Task.WhenAll(
            SubmitAsync(bob, _production),
            SubmitAsync(bob, _production));

        responses.Select(response => response.StatusCode).Should().BeEquivalentTo([HttpStatusCode.Created, HttpStatusCode.Conflict]);
        foreach (var response in responses)
        {
            response.Dispose();
        }
    }

    [Theory]
    [InlineData("admin", "04:00:00", 0, "profile")]
    [InlineData("write", "09:00:00", 0, "duration")]
    [InlineData("write", "04:00:00", -60, "start")]
    [InlineData("write", "04:00:00", 31 * 24 * 60, "start")]
    public async Task SubmitRequest_should_return_bad_request_when_the_request_breaks_a_rule_of_the_database(string profile, string duration, int startInMinutes, string member)
    {
        using var bob = As(Requester);

        using var response = await SubmitAsync(bob, _production, profile, duration, start: startInMinutes == 0 ? null : GrantApiFactory.Now.AddMinutes(startInMinutes));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await BodyAsync(response)).GetProperty("errors").TryGetProperty(member, out _).Should().BeTrue();
    }

    [Fact]
    public async Task SubmitRequest_should_return_bad_request_when_the_reason_is_blank()
    {
        using var bob = As(Requester);

        using var response = await SubmitAsync(bob, _production, reason: "   ");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task SubmitRequest_should_return_conflict_when_no_one_but_the_requester_could_approve()
    {
        using var admin = Admin();
        var ownedByBobOnly = await InventoryApi.RegisterAsync(admin, InventoryApi.SalesProduction(payload =>
        {
            payload["name"] = "Billing (production)";
            payload["catalog"] = "billing";
            payload["owners"] = new { users = new[] { Requester }, groups = Array.Empty<string>() };
        }));
        var withoutOwner = await InventoryApi.RegisterAsync(admin, InventoryApi.SalesProduction(payload =>
        {
            payload["name"] = "HR (production)";
            payload["catalog"] = "hr";
            payload["owners"] = new { users = Array.Empty<string>(), groups = Array.Empty<string>() };
        }));
        using var bob = As(Requester);

        using var ownRequest = await SubmitAsync(bob, ownedByBobOnly);
        using var noOwner = await SubmitAsync(admin, withoutOwner);
        using var hidden = await SubmitAsync(bob, withoutOwner);

        ownRequest.StatusCode.Should().Be(HttpStatusCode.Conflict);
        noOwner.StatusCode.Should().Be(HttpStatusCode.Conflict);
        hidden.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task SubmitRequest_should_return_conflict_when_the_database_is_retired_and_decisions_too()
    {
        using var bob = As(Requester);
        using var carol = As(Owner);
        using var admin = Admin();
        var pending = await SubmitOkAsync(bob, _production);
        await InventoryApi.RetireAsync(admin, _production);

        using var submit = await SubmitAsync(As(GroupOwner), _production);
        using var approve = await ActAsync(carol, pending, "approve");
        using var cancel = await ActAsync(bob, pending, "cancel");

        submit.StatusCode.Should().Be(HttpStatusCode.NotFound);
        approve.StatusCode.Should().Be(HttpStatusCode.Conflict);
        cancel.StatusCode.Should().Be(HttpStatusCode.OK);
        using var byAdmin = await SubmitAsync(admin, _production);
        byAdmin.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task GetRequest_should_show_the_request_to_its_requester_the_owners_and_administrators()
    {
        using var bob = As(Requester);
        var route = await SubmitOkAsync(bob, _production);

        foreach (var client in new[] { bob, As(Owner), As(GroupOwner, OwnerGroup), Admin() })
        {
            using var response = await client.GetAsync(route, Cancellation);
            response.StatusCode.Should().Be(HttpStatusCode.OK);
        }
    }

    [Fact]
    public async Task ListApprovals_should_list_the_pending_requests_the_caller_may_decide()
    {
        using var bob = As(Requester);
        using var carol = As(Owner);
        var route = await SubmitOkAsync(bob, _production);
        await SubmitOkAsync(bob, _staging, profile: "read", duration: "01:00:00");

        var approvals = await ApprovalsOf(carol);

        approvals.Select(request => request.GetProperty("id").GetString()).Should().Equal(IdOf(route));
        approvals[0].GetProperty("actions").EnumerateArray().Select(action => action.GetString()).Should().Equal("approve", "refuse");
        (await ApprovalsOf(bob)).Should().BeEmpty();
        using var approved = await ActAsync(carol, route, "approve");
        (await ApprovalsOf(carol)).Should().BeEmpty();
    }

    [Fact]
    public async Task ListMyRequests_should_list_the_callers_requests_newest_first()
    {
        using var bob = As(Requester);
        var first = await SubmitOkAsync(bob, _production);
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        var second = await SubmitOkAsync(bob, _staging, profile: "read", duration: "01:00:00");

        var mine = await ReadAsync(bob, Requests);
        var carols = await ReadAsync(As(Owner), Requests);

        mine.EnumerateArray().Select(request => request.GetProperty("id").GetString()).Should().Equal(IdOf(second), IdOf(first));
        carols.GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task ListDatabaseGrants_should_list_the_open_grants_to_owners_and_administrators_only()
    {
        using var bob = As(Requester);
        await SubmitOkAsync(bob, _staging, profile: "read", duration: "01:00:00");

        var grants = await ReadAsync(As(Owner), GrantsOf(_staging));
        using var byAdmin = await Admin().GetAsync(GrantsOf(_staging), Cancellation);
        using var byRequester = await bob.GetAsync(GrantsOf(_staging), Cancellation);
        api.Clock.Advance(TimeSpan.FromHours(1));
        var afterExpiry = await ReadAsync(As(Owner), GrantsOf(_staging));

        grants.GetArrayLength().Should().Be(1);
        byAdmin.StatusCode.Should().Be(HttpStatusCode.OK);
        byRequester.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        afterExpiry.GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task SweepRequests_should_record_an_expiry_once_when_replicas_sweep_together()
    {
        using var bob = As(Requester);
        var route = await SubmitOkAsync(bob, _staging, profile: "read", duration: "01:00:00");
        api.Clock.Advance(TimeSpan.FromHours(2));

        var results = await Task.WhenAll(api.SweepAsync(), api.SweepAsync(), api.SweepAsync());

        results.Sum(result => result.Expired).Should().Be(1);
        HistoryKinds(await ReadAsync(bob, route)).Count(kind => kind == "expired").Should().Be(1);
    }

    [Fact]
    public async Task Requests_should_refuse_a_change_without_the_csrf_header()
    {
        using var client = api.CreateClient();
        client.DefaultRequestHeaders.Add(TestAuthenticationHandler.SubjectHeader, Requester);

        using var response = await SubmitAsync(client, _production);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadAsync(As(Requester), Requests)).GetArrayLength().Should().Be(0);
    }

    private static async Task<List<JsonElement>> ApprovalsOf(HttpClient client)
        => [.. (await ReadAsync(client, Approvals)).EnumerateArray()];
}
