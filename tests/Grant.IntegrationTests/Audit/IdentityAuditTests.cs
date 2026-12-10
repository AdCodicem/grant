using Grant.Identity.Features.RecordPerson;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Identity;
using Mediator;
using Microsoft.Extensions.DependencyInjection;

namespace Grant.IntegrationTests.Audit;

/// <summary>The people directory's changes reach the audit trail.</summary>
public sealed class IdentityAuditTests(GrantApiFactory api) : IClassFixture<GrantApiFactory>, IAsyncLifetime
{
    public async ValueTask InitializeAsync()
    {
        Assert.SkipUnless(api.IsAvailable, "Docker is not available or the PostgreSQL container did not start.");
        await api.ResetAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task A_first_sign_in_should_record_the_person_and_a_change_of_groups_only_when_they_change()
    {
        var issued = api.Clock.GetUtcNow();
        await RecordAsync("dave", ["sales-dba"], issued);
        await RecordAsync("dave", ["sales-dba"], issued.AddMinutes(5));
        await RecordAsync("dave", ["hr-dba", "sales-dba"], issued.AddMinutes(10));

        var recorded = await api.SingleAuditRecordAsync("identity.person.recorded");
        var changed = await api.SingleAuditRecordAsync("identity.person.groups-changed");

        Assert.Equal("dave", recorded.Actor.Value);
        Assert.Equal(AuditCategory.Change, recorded.Category);
        Assert.Equal(["person:dave"], AuditApi.TargetsOf(recorded));
        Assert.Equal(["sales-dba"], AuditApi.DetailsOf(recorded)["groups"]!.AsArray().Select(group => (string?)group));
        var details = AuditApi.DetailsOf(changed);
        Assert.Equal(["sales-dba"], details["previousGroups"]!.AsArray().Select(group => (string?)group));
        Assert.Equal(["hr-dba", "sales-dba"], details["groups"]!.AsArray().Select(group => (string?)group));
    }

    [Fact]
    public async Task Older_claims_saved_late_should_record_no_change()
    {
        var issued = api.Clock.GetUtcNow();
        await RecordAsync("erin", ["sales-dba"], issued);
        await RecordAsync("erin", ["hr-dba"], issued.AddMinutes(-5));

        Assert.Empty(await api.AuditRecordsAsync("identity.person.groups-changed"));
    }

    private async Task RecordAsync(string subject, string[] groups, DateTimeOffset issuedAt)
    {
        await using var scope = api.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ISender>().Send(
            new RecordPerson(UserId.Create(subject), null, null, [.. groups.Select(GroupName.Create)], issuedAt),
            TestContext.Current.CancellationToken);
    }
}
