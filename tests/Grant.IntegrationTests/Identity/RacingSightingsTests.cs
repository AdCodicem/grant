using AdCodicem.ValueObjects.EntityFrameworkCore;
using Grant.Identity.Contracts;
using Grant.Identity.Features.RecordPerson;
using Grant.Identity.Persistence;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Identity;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Grant.IntegrationTests.Identity;

/// <summary>
/// Two refreshes of the same person saved at once: the directory keeps the groups of the claims the
/// provider issued last, whichever save comes first (#96).
/// </summary>
public sealed class RacingSightingsTests(GrantApiFactory api) : IClassFixture<GrantApiFactory>, IAsyncLifetime
{
    private static readonly UserId Alice = UserId.Create("alice");

    public async ValueTask InitializeAsync()
    {
        Assert.SkipUnless(api.IsAvailable, "Docker is not available or the PostgreSQL container did not start.");
        await api.ResetAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task RecordPerson_should_keep_the_newer_groups_when_a_refresh_of_newer_claims_saves_in_the_middle_of_an_older_one()
    {
        var signIn = GrantApiFactory.Now;
        await SendAsync(Refresh(signIn, "sales-dba"));
        var older = Refresh(signIn.AddMinutes(5), "sales-dba", "finance-dba");
        var newer = Refresh(signIn.AddMinutes(5).AddSeconds(1), "hr-dba");

        // The older refresh reads the row, then the newer one saves before it does.
        await RecordRacingAsync(older, rival: newer);

        (await GroupsOfAliceAsync()).Should().Equal("hr-dba");
    }

    [Fact]
    public async Task RecordPerson_should_keep_the_newer_groups_when_a_refresh_of_older_claims_saves_in_the_middle_of_a_newer_one()
    {
        var signIn = GrantApiFactory.Now;
        await SendAsync(Refresh(signIn, "sales-dba"));
        var older = Refresh(signIn.AddMinutes(5), "finance-dba");
        var newer = Refresh(signIn.AddMinutes(5).AddSeconds(1), "hr-dba");

        await RecordRacingAsync(newer, rival: older);

        (await GroupsOfAliceAsync()).Should().Equal("hr-dba");
    }

    [Fact]
    public async Task RecordPerson_should_keep_the_newer_groups_when_two_first_sign_ins_race()
    {
        var older = Refresh(GrantApiFactory.Now, "sales-dba");
        var newer = Refresh(GrantApiFactory.Now.AddSeconds(1), "hr-dba");

        // Neither finds the person: the rival inserts the row first.
        await RecordRacingAsync(older, rival: newer);

        (await GroupsOfAliceAsync()).Should().Equal("hr-dba");
    }

    [Fact]
    public async Task RecordPerson_should_keep_the_newest_groups_of_concurrent_refreshes()
    {
        await SendAsync(Refresh(GrantApiFactory.Now, "sales-dba"));

        for (var round = 1; round <= 10; round++)
        {
            var issuedAt = GrantApiFactory.Now.AddMinutes(round);
            await Task.WhenAll(
                SendAsync(Refresh(issuedAt.AddSeconds(1), $"newer-{round}")).AsTask(),
                SendAsync(Refresh(issuedAt, $"older-{round}")).AsTask());

            (await GroupsOfAliceAsync()).Should().Equal($"newer-{round}");
        }
    }

    private static RecordPerson Refresh(DateTimeOffset issuedAt, params string[] groups)
        => new(Alice, PersonName.Create("Alice Martin"), null, [.. groups.Select(GroupName.Create)], issuedAt);

    private async ValueTask SendAsync(RecordPerson command)
    {
        await using var scope = api.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ISender>().Send(command, TestContext.Current.CancellationToken);
    }

    // Handles command with a context whose first save lets the rival save first, through the host,
    // after command's handler read the row.
    private async Task RecordRacingAsync(RecordPerson command, RecordPerson rival)
    {
        var options = new DbContextOptionsBuilder<IdentityDbContext>()
            .UseNpgsql(api.Services.GetRequiredService<NpgsqlDataSource>())
            .UseValueObjectQueries()
            .AddInterceptors(new RivalFirst(() => SendAsync(rival)))
            .Options;
        await using var db = new IdentityDbContext(options);
        await new RecordPersonHandler(db, api.Clock).Handle(command, TestContext.Current.CancellationToken);
    }

    private async Task<string[]> GroupsOfAliceAsync()
    {
        await using var scope = api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var alice = await db.People.AsNoTracking().SingleAsync(person => person.Subject == Alice, TestContext.Current.CancellationToken);
        return [.. alice.Groups.Select(group => group.Value)];
    }

    private sealed class RivalFirst(Func<ValueTask> rival) : SaveChangesInterceptor
    {
        private bool _done;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (!_done)
            {
                _done = true;
                await rival();
            }

            return result;
        }
    }
}
