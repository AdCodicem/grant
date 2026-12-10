using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Grant.Audit.Contracts;
using Grant.Audit.Domain;
using Grant.Audit.Features.PurgeRecords;
using Grant.Audit.Features.Streams;
using Grant.Audit.Persistence;
using Grant.IntegrationTests.Access;
using Grant.SharedKernel.Auditing;
using Mediator;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Grant.IntegrationTests.Audit;

/// <summary>
/// The streams to a SIEM, against a webhook receiver and a Syslog collector in the process: no
/// call leaves the test. The host here is a replica of the fixture's with both streams configured;
/// the tests run the streams themselves, but for the one that checks the background service.
/// </summary>
public sealed partial class AuditStreamsTests(GrantApiFactory api) : IClassFixture<GrantApiFactory>, IAsyncLifetime
{
    private const string WebhookUrl = "https://siem.example.test/grant/audit";

    private static readonly Dictionary<int, string[]> RequiredByClass = new()
    {
        [3002] = ["user"],
        [3004] = ["entity"],
        [3005] = ["privileges", "user"],
        [6003] = ["actor", "api", "src_endpoint"],
    };

    private readonly WebhookReceiver _receiver = new();
    private SyslogCollector? _collector;
    private WebApplicationFactory<Program>? _replica;

    private SyslogCollector Collector => _collector!;

    private IServiceProvider Services => _replica!.Services;

    public async ValueTask InitializeAsync()
    {
        Assert.SkipUnless(api.IsAvailable, "Docker is not available or the PostgreSQL container did not start.");
        await api.ResetAsync();
        _collector = SyslogCollector.Start();
        _replica = Replica(sendEnabled: false);
        await WaitForLevelRecordAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (_replica is not null)
        {
            await _replica.DisposeAsync();
        }

        if (_collector is not null)
        {
            await _collector.DisposeAsync();
        }
    }

    [Fact]
    public async Task Webhook_should_post_every_record_in_order_signed_under_its_event_id_with_its_canonical_form_and_hash()
    {
        await AppendAsync(3);

        var result = await SendAsync(WebhookAuditSink.StreamName);
        var again = await SendAsync(WebhookAuditSink.StreamName);

        var records = await RecordsAsync();
        Assert.Equal(new AuditStreamResult(records.Count, Failed: false, Skipped: false), result);
        Assert.Equal(0, again.Sent);
        Assert.Equal(records.Select(record => record.EventId.ToString("D")), _receiver.Accepted.Select(message => message.Id));
        Assert.All(_receiver.Accepted, message =>
        {
            Assert.True(_receiver.IsSigned(message));
            Assert.Equal(new Uri(WebhookUrl), message.Url);
            Assert.Equal("application/json", message.MediaType);
            Assert.Equal(api.Clock.GetUtcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture), message.Timestamp);
        });
        for (var index = 0; index < records.Count; index++)
        {
            var message = JsonNode.Parse(_receiver.Accepted[index].Body)!.AsObject();
            Assert.Equal("audit.record", (string?)message["type"]);
            var body = message["data"]!.AsObject();
            Assert.Equal(records[index].Hash, (string?)body["hash"]);
            Assert.Equal(records[index].Sequence, (long)body["sequence"]!);
            body.Remove("hash");
            Assert.Equal(records[index].Hash, Convert.ToHexStringLower(SHA256.HashData(CanonicalJson.Serialize(body))));
        }

        Assert.Equal(records[^1].Sequence, await CursorAsync(WebhookAuditSink.StreamName));
        Assert.Equal(0, await CursorAsync(SyslogAuditSink.StreamName));
    }

    [Fact]
    public async Task Webhook_should_keep_its_place_after_a_failure_and_send_the_failed_record_first_at_the_next_run()
    {
        await AppendAsync(3);
        var records = await RecordsAsync();
        _receiver.FailNext(HttpStatusCode.NoContent, HttpStatusCode.ServiceUnavailable);

        var failed = await SendAsync(WebhookAuditSink.StreamName);
        var cursorAfterFailure = await CursorAsync(WebhookAuditSink.StreamName);
        var caughtUp = await SendAsync(WebhookAuditSink.StreamName);

        Assert.Equal(new AuditStreamResult(1, Failed: true, Skipped: false), failed);
        Assert.Equal(records[0].Sequence, cursorAfterFailure);
        Assert.Equal(new AuditStreamResult(records.Count - 1, Failed: false, Skipped: false), caughtUp);
        Assert.Equal(records[1].EventId.ToString("D"), _receiver.Received[1].Id);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, _receiver.Received[1].Status);
        Assert.Equal(records[1].EventId.ToString("D"), _receiver.Received[2].Id);
        Assert.Equal(records.Select(record => record.EventId.ToString("D")), _receiver.Accepted.Select(message => message.Id));
        Assert.Equal(records[^1].Sequence, await CursorAsync(WebhookAuditSink.StreamName));
    }

    [Fact]
    public async Task Syslog_should_send_every_record_in_order_as_an_octet_counted_RFC_5424_message_carrying_its_OCSF_event()
    {
        await AppendAsync(1);
        await AppendAsync(new AuditEntry(Guid.CreateVersion7(), api.Clock.GetUtcNow(), UserId.Create("bob"), "security.session.signed-in", AuditCategory.Security, AuditOutcome.Succeeded)
        {
            Source = new AuditSource("198.51.100.4", "tests", null),
        });
        await AppendAsync(new AuditEntry(Guid.CreateVersion7(), api.Clock.GetUtcNow(), UserId.Anonymous, "security.call.refused", AuditCategory.Security, AuditOutcome.Refused)
        {
            Reason = "not signed in",
            Details = new JsonObject { ["method"] = "POST", ["path"] = "/api/access/requests", ["status"] = 401 },
        });

        var result = await SendAsync(SyslogAuditSink.StreamName);

        var records = await RecordsAsync();
        var frames = await Collector.WaitForAsync(records.Count);
        Assert.Equal(new AuditStreamResult(records.Count, Failed: false, Skipped: false), result);
        Assert.Equal(records.Count, frames.Count);
        for (var index = 0; index < records.Count; index++)
        {
            var (record, frame) = (records[index], frames[index]);
            Assert.Equal(frame.Message.Length, frame.DeclaredLength);
            var header = HeaderPattern().Match(frame.Header);
            Assert.True(header.Success, frame.Header);
            Assert.Equal(record.Outcome == AuditOutcome.Succeeded ? "110" : "109", header.Groups["pri"].Value);
            Assert.Equal(AuditRecord.Format(record.OccurredAt), header.Groups["timestamp"].Value);
            var ocsf = JsonNode.Parse(frame.Body)!.AsObject();
            Assert.Equal(header.Groups["msgid"].Value, ((int)ocsf["class_uid"]!).ToString(CultureInfo.InvariantCulture));
            AssertValidOcsf(ocsf);
            Assert.Equal("1.10.0", (string?)ocsf["metadata"]!["version"]);
            Assert.Equal(record.Sequence, (long)ocsf["metadata"]!["sequence"]!);
            Assert.Equal(record.EventId.ToString("D"), (string?)ocsf["metadata"]!["uid"]);
            Assert.Equal(record.Hash, (string?)JsonNode.Parse((string)ocsf["raw_data"]!)!["hash"]);
        }

        var signIn = JsonNode.Parse(frames[records.FindIndex(record => record.Action == "security.session.signed-in")].Body)!;
        Assert.Equal(3002, (int)signIn["class_uid"]!);
        Assert.Equal(1, (int)signIn["activity_id"]!);
        Assert.Equal("bob", (string?)signIn["user"]!["uid"]);
        Assert.Equal("198.51.100.4", (string?)signIn["src_endpoint"]!["ip"]);
        var refused = JsonNode.Parse(frames[records.FindIndex(record => record.Action == "security.call.refused")].Body)!;
        Assert.Equal(6003, (int)refused["class_uid"]!);
        Assert.Equal(1, (int)refused["activity_id"]!);
        Assert.Equal(2, (int)refused["status_id"]!);
        Assert.Equal(401, (int)refused["http_response"]!["code"]!);
        Assert.Equal(records[^1].Sequence, await CursorAsync(SyslogAuditSink.StreamName));
    }

    [Fact]
    public async Task Syslog_should_catch_up_after_the_collector_was_down_and_the_webhook_stream_should_not_wait_for_it()
    {
        await AppendAsync(2);
        Collector.Down = true;

        var down = await SendAsync(SyslogAuditSink.StreamName);
        var webhook = await SendAsync(WebhookAuditSink.StreamName);
        Collector.Down = false;
        var back = await SendAsync(SyslogAuditSink.StreamName);

        var records = await RecordsAsync();
        Assert.Equal(new AuditStreamResult(0, Failed: true, Skipped: false), down);
        Assert.Equal(records.Count, webhook.Sent);
        Assert.Equal(records.Count, back.Sent);
        var frames = await Collector.WaitForAsync(records.Count);
        Assert.Equal(records.Select(record => record.Sequence), frames.Select(frame => (long)JsonNode.Parse(frame.Body)!["metadata"]!["sequence"]!));
    }

    [Fact]
    public async Task CheckHealthAsync_should_report_a_stream_degraded_once_it_is_further_behind_than_the_lag_warning()
    {
        await AppendAsync(1);
        await SendAsync(WebhookAuditSink.StreamName);
        await SendAsync(SyslogAuditSink.StreamName);
        await AppendAsync(1);
        Collector.Down = true;

        api.Clock.Advance(TimeSpan.FromMinutes(14));
        var early = await HealthAsync();
        api.Clock.Advance(TimeSpan.FromMinutes(2));
        await SendAsync(WebhookAuditSink.StreamName);
        await SendAsync(SyslogAuditSink.StreamName);
        var late = await HealthAsync();
        Collector.Down = false;
        await SendAsync(SyslogAuditSink.StreamName);
        var caughtUp = await HealthAsync();

        Assert.Equal(HealthStatus.Healthy, early.Status);
        Assert.Equal(HealthStatus.Degraded, late.Status);
        Assert.Contains("syslog", late.Description, StringComparison.Ordinal);
        Assert.DoesNotContain("webhook", late.Description, StringComparison.Ordinal);
        Assert.Equal(HealthStatus.Healthy, caughtUp.Status);
    }

    [Fact]
    public async Task PurgeRecords_should_keep_every_record_a_stream_has_not_sent_yet()
    {
        // The host started before its schema existed: its level recorder retries on the fake
        // clock. Let it record now, so no clock advance below wakes it among the old records.
        api.Clock.Advance(TimeSpan.FromSeconds(11));
        using (var settle = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
        {
            while (!settle.IsCancellationRequested && !(await RecordsAsync()).Any(record => record.Action == "audit.level.set"))
            {
                await Task.Delay(50, TestContext.Current.CancellationToken);
            }
        }

        await AppendAsync(3);
        api.Clock.Advance(TimeSpan.FromDays(400));
        var old = await RecordsAsync();
        await AppendAsync(1);
        await SendAsync(SyslogAuditSink.StreamName);
        _receiver.FailNext(HttpStatusCode.NoContent, HttpStatusCode.ServiceUnavailable);
        await SendAsync(WebhookAuditSink.StreamName);

        var heldBack = await PurgeAsync();
        var remaining = await RecordsAsync();
        await SendAsync(WebhookAuditSink.StreamName);
        var released = await PurgeAsync();

        // The webhook stream sent only the first record: the purge stops there.
        Assert.Equal(1, heldBack.Purged);
        Assert.Equal(old[0].Sequence, heldBack.AnchorSequence);
        Assert.All(old.Skip(1), record => Assert.Contains(remaining, kept => kept.Sequence == record.Sequence));
        Assert.Equal(old.Count - 1, released.Purged);
        Assert.Equal(old[^1].Sequence, released.AnchorSequence);
    }

    [Fact]
    public async Task The_background_service_should_send_both_streams_once_they_are_configured()
    {
        await AppendAsync(2);
        // Read before the replica starts: it records its level once started, maybe after its
        // first run, and its next run waits on the fixed clock.
        var records = await RecordsAsync();
        await using var sending = Replica(sendEnabled: true);
        _ = sending.Services;

        var frames = await Collector.WaitForAsync(records.Count);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (_receiver.Accepted.Count < records.Count && !timeout.IsCancellationRequested)
        {
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        Assert.True(frames.Count >= records.Count);
        Assert.Equal(records.Select(record => record.EventId.ToString("D")), _receiver.Accepted.Take(records.Count).Select(message => message.Id));
    }

    [GeneratedRegex(@"^<(?<pri>\d{1,3})>1 (?<timestamp>\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.\d{6}Z) grant-tests grant - (?<msgid>\d{4}) - $")]
    private static partial Regex HeaderPattern();

    private static void AssertValidOcsf(JsonObject ocsf)
    {
        foreach (var attribute in new[] { "category_uid", "class_uid", "activity_id", "type_uid", "severity_id", "time", "metadata" })
        {
            Assert.True(ocsf.ContainsKey(attribute), $"The base event requires {attribute}.");
        }

        Assert.Equal(((int)ocsf["class_uid"]! * 100L) + (int)ocsf["activity_id"]!, (long)ocsf["type_uid"]!);
        foreach (var attribute in RequiredByClass[(int)ocsf["class_uid"]!])
        {
            Assert.True(ocsf.ContainsKey(attribute), $"Class {ocsf["class_uid"]} requires {attribute}.");
        }
    }

    private WebApplicationFactory<Program> Replica(bool sendEnabled) => api.WithWebHostBuilder(builder =>
    {
        builder.UseSetting("Audit:Streams:SendEnabled", sendEnabled ? "true" : "false");
        builder.UseSetting("Audit:Streams:Webhook:Url", WebhookUrl);
        builder.UseSetting("Audit:Streams:Webhook:Secret", _receiver.Secret);
        builder.UseSetting("Audit:Streams:Syslog:Host", "localhost");
        builder.UseSetting("Audit:Streams:Syslog:Port", Collector.Port.ToString(CultureInfo.InvariantCulture));
        builder.UseSetting("Audit:Streams:Syslog:CertificateAuthorityPath", Collector.CertificateAuthorityPath);
        builder.UseSetting("Audit:Streams:Syslog:Hostname", "grant-tests");
        builder.ConfigureTestServices(services =>
            services.AddHttpClient(WebhookAuditSink.ClientName).ConfigurePrimaryHttpMessageHandler(_receiver.CreateHandler));
    });

    /// <summary>The replica records the audit level once it starts: the tests wait for it, so the trail holds what they append only after it.</summary>
    private async Task WaitForLevelRecordAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!timeout.IsCancellationRequested && !(await RecordsAsync()).Any(record => record.Action == "audit.level.set"))
        {
            await Task.Delay(20, CancellationToken.None);
        }
    }

    private async Task AppendAsync(int count)
    {
        for (var index = 0; index < count; index++)
        {
            await AppendAsync(new AuditEntry(Guid.CreateVersion7(), api.Clock.GetUtcNow(), UserId.Create("alice"), "inventory.api.read", AuditCategory.Read, AuditOutcome.Succeeded)
            {
                Targets = [new AuditTarget(AuditTarget.Database, "db-1")],
                Details = new JsonObject { ["method"] = "GET", ["route"] = "/api/inventory/databases/{id}", ["path"] = "/api/inventory/databases/db-1", ["query"] = "", ["status"] = 200 },
                Source = new AuditSource("203.0.113.7", "tests", "0af7651916cd43dd8448eb211c80319c"),
            });
        }
    }

    private async Task AppendAsync(AuditEntry entry)
    {
        await using var scope = Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IAuditTrail>().AppendAsync(entry, TestContext.Current.CancellationToken);
    }

    private async Task<AuditStreamResult> SendAsync(string stream)
    {
        await using var scope = Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AuditStreamer>().SendAsync(stream, TestContext.Current.CancellationToken);
    }

    private async Task<PurgeResult> PurgeAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ISender>().Send(new PurgeRecords(), TestContext.Current.CancellationToken);
    }

    private async Task<HealthReportEntry> HealthAsync()
    {
        var report = await Services.GetRequiredService<HealthCheckService>()
            .CheckHealthAsync(check => check.Name == "audit-streams", TestContext.Current.CancellationToken);
        return report.Entries["audit-streams"];
    }

    private async Task<List<AuditRecord>> RecordsAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AuditDbContext>().Records.AsNoTracking()
            .OrderBy(record => record.Sequence)
            .ToListAsync(TestContext.Current.CancellationToken);
    }

    private async Task<long> CursorAsync(string stream)
    {
        await using var scope = Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AuditDbContext>().StreamCursors.AsNoTracking()
            .Where(cursor => cursor.Stream == stream)
            .Select(cursor => cursor.Sequence)
            .SingleOrDefaultAsync(TestContext.Current.CancellationToken);
    }
}
