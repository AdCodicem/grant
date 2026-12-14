using System.Globalization;
using System.Text.Json.Nodes;
using Grant.Audit.Contracts;
using Grant.Audit.Features.CountEntries;
using Grant.SharedKernel.Auditing;
using Microsoft.Extensions.DependencyInjection;

namespace Grant.UnitTests.Audit;

public sealed class AuditCounterTests : IDisposable
{
    private static readonly DateTimeOffset At = new(2026, 12, 10, 9, 30, 0, TimeSpan.Zero);

    private readonly RecordingTrail _trail = new();
    private readonly ServiceProvider _services;
    private readonly AuditCounter _counter;

    public AuditCounterTests()
    {
        _services = new ServiceCollection().AddSingleton<IAuditTrail>(_trail).BuildServiceProvider();
        _counter = new AuditCounter(_services.GetRequiredService<IServiceScopeFactory>());
    }

    public void Dispose() => _services.Dispose();

    [Fact]
    public async Task FlushAsync_should_write_one_entry_per_address_and_reason_with_the_count()
    {
        _counter.Count(Refusal("203.0.113.1", "not signed in", At));
        _counter.Count(Refusal("203.0.113.1", "not signed in", At.AddSeconds(20)));
        _counter.Count(Refusal("203.0.113.1", "too many calls", At.AddSeconds(30)));
        _counter.Count(Refusal("203.0.113.2", "not signed in", At.AddSeconds(40)));

        var written = await _counter.FlushAsync(TestContext.Current.CancellationToken);

        Assert.Equal(3, written);
        var first = Assert.Single(_trail.Entries, entry => entry.Source!.ClientAddress == "203.0.113.1" && entry.Reason == "not signed in");
        Assert.Equal(At, first.OccurredAt);
        Assert.Equal(2, (long)first.Details!["count"]!);
        Assert.Equal("2026-12-10T09:30:20.000000Z", (string?)first.Details["lastAt"]);
        Assert.Equal("GET", (string?)first.Details["method"]);
    }

    [Fact]
    public async Task FlushAsync_should_start_a_new_interval()
    {
        _counter.Count(Refusal("203.0.113.1", "not signed in", At));
        await _counter.FlushAsync(TestContext.Current.CancellationToken);

        var written = await _counter.FlushAsync(TestContext.Current.CancellationToken);

        Assert.Equal(0, written);
        Assert.Single(_trail.Entries);
    }

    [Fact]
    public async Task Count_should_group_the_addresses_past_the_limit_as_other_sources()
    {
        for (var source = 0; source < AuditCounter.MaxSources + 50; source++)
        {
            _counter.Count(Refusal($"10.0.{(source / 256).ToString(CultureInfo.InvariantCulture)}.{(source % 256).ToString(CultureInfo.InvariantCulture)}", "not signed in", At));
        }

        await _counter.FlushAsync(TestContext.Current.CancellationToken);

        Assert.Equal(AuditCounter.MaxSources + 1, _trail.Entries.Count);
        var others = Assert.Single(_trail.Entries, entry => entry.Details!["otherSources"] is not null);
        Assert.Null(others.Source!.ClientAddress);
        Assert.Equal(50, (long)others.Details!["count"]!);
    }

    [Fact]
    public async Task FlushAsync_should_keep_what_it_could_not_write_for_the_next_interval()
    {
        _counter.Count(Refusal("203.0.113.1", "not signed in", At));
        _trail.Fail = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => _counter.FlushAsync(TestContext.Current.CancellationToken));
        _trail.Fail = false;
        _counter.Count(Refusal("203.0.113.1", "not signed in", At.AddMinutes(1)));

        await _counter.FlushAsync(TestContext.Current.CancellationToken);

        var entry = Assert.Single(_trail.Entries);
        Assert.Equal(At, entry.OccurredAt);
        Assert.Equal(2, (long)entry.Details!["count"]!);
    }

    private static AuditEntry Refusal(string address, string reason, DateTimeOffset at)
        => new(Guid.CreateVersion7(at), at, UserId.Anonymous, "security.call.refused", AuditCategory.Security, AuditOutcome.Refused)
        {
            Reason = reason,
            Details = new JsonObject { ["method"] = "GET", ["path"] = "/api/inventory/databases", ["status"] = 401 },
            Source = new AuditSource(address, "curl/8", "trace"),
        };

    private sealed class RecordingTrail : IAuditTrail
    {
        public List<AuditEntry> Entries { get; } = [];

        public bool Fail { get; set; }

        public ValueTask AppendAsync(AuditEntry entry, CancellationToken cancellationToken)
        {
            if (Fail)
            {
                throw new InvalidOperationException("The trail is down.");
            }

            Entries.Add(entry);
            return ValueTask.CompletedTask;
        }
    }
}
