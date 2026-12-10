using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Grant.Audit.Domain;
using Grant.Audit.Features.Streams;
using Grant.SharedKernel.Auditing;

namespace Grant.UnitTests.Audit;

public sealed class OcsfEventsTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 10, 9, 30, 0, TimeSpan.Zero);

    /// <summary>The attributes each class requires in OCSF 1.10, besides the base event's.</summary>
    public static readonly IReadOnlyDictionary<int, string[]> RequiredByClass = new Dictionary<int, string[]>
    {
        [3002] = ["user"],
        [3004] = ["entity"],
        [3005] = ["privileges", "user"],
        [6003] = ["actor", "api", "src_endpoint"],
    };

    [Theory]
    [InlineData("security.session.signed-in", AuditCategory.Security, null, 3002, 1)]
    [InlineData("security.session.sign-in-failed", AuditCategory.Security, null, 3002, 1)]
    [InlineData("security.session.signed-out", AuditCategory.Security, null, 3002, 2)]
    [InlineData("security.session.ended", AuditCategory.Security, null, 3002, 2)]
    [InlineData("security.call.refused", AuditCategory.Security, """{"method":"POST"}""", 6003, 1)]
    [InlineData("security.call.refused", AuditCategory.Security, """{"method":"GET"}""", 6003, 2)]
    [InlineData("security.call.refused", AuditCategory.Security, """{"method":"PUT"}""", 6003, 3)]
    [InlineData("security.call.refused", AuditCategory.Security, """{"method":"PATCH"}""", 6003, 3)]
    [InlineData("security.call.refused", AuditCategory.Security, """{"method":"DELETE"}""", 6003, 4)]
    [InlineData("inventory.api.read", AuditCategory.Read, null, 6003, 2)]
    [InlineData("audit.api.read", AuditCategory.Read, null, 6003, 2)]
    [InlineData("access.request.submitted", AuditCategory.Change, null, 3005, 99)]
    [InlineData("access.request.approved", AuditCategory.Change, """{"granted":false}""", 3005, 99)]
    [InlineData("access.request.approved", AuditCategory.Change, """{"granted":true}""", 3005, 1)]
    [InlineData("access.request.refused", AuditCategory.Change, null, 3005, 99)]
    [InlineData("access.request.cancelled", AuditCategory.Change, null, 3005, 99)]
    [InlineData("access.request.lapsed", AuditCategory.Change, null, 3005, 99)]
    [InlineData("access.grant.expired", AuditCategory.Change, null, 3005, 2)]
    [InlineData("access.grant.relinquished", AuditCategory.Change, null, 3005, 2)]
    [InlineData("access.grant.revoked", AuditCategory.Change, null, 3005, 2)]
    [InlineData("access.kind-policy.changed", AuditCategory.Change, null, 3004, 3)]
    [InlineData("access.database-policy.changed", AuditCategory.Change, """{"replaced":true}""", 3004, 3)]
    [InlineData("access.database-policy.changed", AuditCategory.Change, """{"replaced":false}""", 3004, 1)]
    [InlineData("access.database-policy.removed", AuditCategory.Change, null, 3004, 4)]
    [InlineData("inventory.environment.defined", AuditCategory.Change, null, 3004, 1)]
    [InlineData("inventory.environment.reclassified", AuditCategory.Change, null, 3004, 3)]
    [InlineData("inventory.database.registered", AuditCategory.Change, null, 3004, 1)]
    [InlineData("inventory.database.edited", AuditCategory.Change, null, 3004, 3)]
    [InlineData("inventory.database.moved", AuditCategory.Change, null, 3004, 5)]
    [InlineData("inventory.database.owners-changed", AuditCategory.Change, null, 3004, 3)]
    [InlineData("inventory.database.profiles-changed", AuditCategory.Change, null, 3004, 3)]
    [InlineData("inventory.database.retired", AuditCategory.Change, null, 3004, 4)]
    [InlineData("inventory.database.connection-checked", AuditCategory.Privileged, null, 3004, 99)]
    [InlineData("audit.records.purged", AuditCategory.Change, null, 3004, 4)]
    [InlineData("audit.level.set", AuditCategory.Change, null, 3004, 3)]
    [InlineData("tests.thing.renamed", AuditCategory.Change, null, 3004, 99)]
    [InlineData("tests.session.odd", AuditCategory.Security, null, 3002, 99)]
    public void ActivityOf_should_put_each_action_in_its_class_and_activity(string action, AuditCategory category, string? details, int classUid, int activityId)
    {
        var activity = OcsfEvents.ActivityOf(action, category, details is null ? null : JsonNode.Parse(details)!.AsObject());

        activity.Class.Uid.Should().Be(classUid);
        activity.ActivityId.Should().Be(activityId);
        activity.TypeUid.Should().Be((classUid * 100L) + activityId);
    }

    [Fact]
    public void ToEvent_should_give_a_sign_in_the_base_attributes_and_the_user_who_signed_in()
    {
        var record = Record(Draft("security.session.signed-in", AuditCategory.Security) with
        {
            ClientAddress = "203.0.113.7",
            UserAgent = "Firefox",
            TraceId = "0af7651916cd43dd8448eb211c80319c",
        });

        var ocsf = OcsfEvents.ToEvent(record);

        AssertValid(ocsf);
        ((int)ocsf["class_uid"]!).Should().Be(3002);
        ((string?)ocsf["activity_name"]).Should().Be("Logon");
        ((long)ocsf["type_uid"]!).Should().Be(300201);
        ((int)ocsf["status_id"]!).Should().Be(1);
        ((long)ocsf["time"]!).Should().Be(At.ToUnixTimeMilliseconds());
        ((string?)ocsf["user"]!["uid"]).Should().Be("alice");
        ((string?)ocsf["actor"]!["user"]!["uid"]).Should().Be("alice");
        ((string?)ocsf["src_endpoint"]!["ip"]).Should().Be("203.0.113.7");
        ((string?)ocsf["http_request"]!["user_agent"]).Should().Be("Firefox");
        ((string?)ocsf["metadata"]!["version"]).Should().Be("1.10.0");
        ((string?)ocsf["metadata"]!["uid"]).Should().Be(record.EventId.ToString("D"));
        ((long)ocsf["metadata"]!["sequence"]!).Should().Be(7);
        ((string?)ocsf["metadata"]!["correlation_uid"]).Should().Be("0af7651916cd43dd8448eb211c80319c");
        ((string?)ocsf["metadata"]!["product"]!["name"]).Should().Be("Grant");
    }

    [Fact]
    public void ToEvent_should_name_the_requester_and_the_profile_of_a_grant_and_report_a_refusal_as_a_failure()
    {
        var granted = OcsfEvents.ToEvent(Record(Draft("access.request.approved", AuditCategory.Change, "carol") with
        {
            Targets = [new AuditTarget(AuditTarget.Request, "r-1"), new AuditTarget(AuditTarget.Database, "db-1")],
            Details = new JsonObject { ["requester"] = "bob", ["profile"] = "read", ["granted"] = true },
        }));
        var refused = OcsfEvents.ToEvent(Record(Draft("security.session.sign-in-failed", AuditCategory.Security, outcome: AuditOutcome.Refused) with
        {
            Reason = "access_denied",
        }));

        AssertValid(granted);
        ((string?)granted["user"]!["uid"]).Should().Be("bob");
        ((string?)granted["actor"]!["user"]!["uid"]).Should().Be("carol");
        granted["privileges"]!.AsArray().Select(privilege => (string?)privilege).Should().Equal("read");
        ((string?)granted["resources"]![0]!["uid"]).Should().Be("db-1");
        granted["resources"]!.AsArray().Should().ContainSingle();
        AssertValid(refused);
        ((int)refused["status_id"]!).Should().Be(2);
        ((string?)refused["status_detail"]).Should().Be("access_denied");
        ((int)refused["severity_id"]!).Should().Be(2);
    }

    [Fact]
    public void ToEvent_should_describe_a_read_as_an_api_call_with_its_route_and_status()
    {
        var ocsf = OcsfEvents.ToEvent(Record(Draft("inventory.api.read", AuditCategory.Read) with
        {
            Targets = [new AuditTarget(AuditTarget.Database, "db-1")],
            Details = new JsonObject { ["method"] = "GET", ["route"] = "/api/inventory/databases/{id}", ["path"] = "/api/inventory/databases/db-1", ["query"] = "?x=1", ["status"] = 200 },
        }));

        AssertValid(ocsf);
        ((string?)ocsf["api"]!["operation"]).Should().Be("GET /api/inventory/databases/{id}");
        ((string?)ocsf["http_request"]!["http_method"]).Should().Be("GET");
        ((string?)ocsf["http_request"]!["url"]!["path"]).Should().Be("/api/inventory/databases/db-1");
        ((string?)ocsf["http_request"]!["url"]!["query_string"]).Should().Be("x=1");
        ((int)ocsf["http_response"]!["code"]!).Should().Be(200);
        ((string?)ocsf["src_endpoint"]!["name"]).Should().Be("unknown");
    }

    [Fact]
    public void ToEvent_should_name_the_entity_an_inventory_change_concerns_and_mark_grant_as_a_system_actor()
    {
        var ocsf = OcsfEvents.ToEvent(Record(Draft("inventory.database.registered", AuditCategory.Change, "grant") with
        {
            Targets = [new AuditTarget(AuditTarget.Database, "db-1"), new AuditTarget(AuditTarget.Environment, "prod")],
            Details = new JsonObject { ["name"] = "Sales" },
        }));
        var purge = OcsfEvents.ToEvent(Record(Draft("audit.records.purged", AuditCategory.Change, "grant")));

        AssertValid(ocsf);
        ((string?)ocsf["entity"]!["type"]).Should().Be("database");
        ((string?)ocsf["entity"]!["uid"]).Should().Be("db-1");
        ((string?)ocsf["entity"]!["name"]).Should().Be("Sales");
        ((int)ocsf["actor"]!["user"]!["type_id"]!).Should().Be(3);
        AssertValid(purge);
        ((string?)purge["entity"]!["type"]).Should().Be("audit.records");
    }

    [Fact]
    public void ToEvent_should_carry_the_record_and_its_hash_in_raw_data_so_the_chain_can_be_checked()
    {
        var record = Record(Draft("access.grant.revoked", AuditCategory.Change) with { Reason = "left the team" });

        var raw = JsonNode.Parse((string)OcsfEvents.ToEvent(record)["raw_data"]!)!.AsObject();
        var hash = (string?)raw["hash"];
        raw.Remove("hash");

        hash.Should().Be(record.Hash);
        Convert.ToHexStringLower(SHA256.HashData(CanonicalJson.Serialize(raw))).Should().Be(record.Hash);
    }

    [Fact]
    public void Format_should_write_an_RFC_5424_message_with_the_OCSF_event_after_a_byte_order_mark()
    {
        var record = Record(Draft("inventory.api.read", AuditCategory.Read));

        var message = SyslogMessage.Format(record, "grant-1");
        var framed = SyslogMessage.Frame(message);

        var text = Encoding.UTF8.GetString(message);
        text.Should().StartWith("<110>1 2026-12-10T09:30:00.000000Z grant-1 grant - 6003 - ﻿{");
        JsonNode.Parse(text[(text.IndexOf('﻿', StringComparison.Ordinal) + 1)..])!["class_uid"]!.GetValue<int>().Should().Be(6003);
        Encoding.ASCII.GetString(framed[..(framed.AsSpan().IndexOf((byte)' ') + 1)]).Should().Be($"{message.Length} ");
        framed[(framed.AsSpan().IndexOf((byte)' ') + 1)..].Should().Equal(message);
        Encoding.UTF8.GetString(SyslogMessage.Format(Record(Draft("security.call.refused", AuditCategory.Security, outcome: AuditOutcome.Refused)), "h")).Should().StartWith("<109>1 ");
    }

    [Theory]
    [InlineData("grant 1.example", "grant1.example")]
    [InlineData("", "-")]
    [InlineData(null, "-")]
    public void Hostname_should_keep_printable_ascii_only(string? name, string expected)
        => SyslogMessage.Hostname(name).Should().Be(expected);

    private static void AssertValid(JsonObject ocsf)
    {
        foreach (var attribute in new[] { "category_uid", "class_uid", "activity_id", "type_uid", "severity_id", "time", "metadata" })
        {
            ocsf.ContainsKey(attribute).Should().BeTrue($"the base event requires {attribute}");
        }

        ocsf["metadata"]!["version"].Should().NotBeNull();
        ocsf["metadata"]!["product"].Should().NotBeNull();
        ((long)ocsf["type_uid"]!).Should().Be(((int)ocsf["class_uid"]! * 100L) + (int)ocsf["activity_id"]!);
        foreach (var attribute in RequiredByClass[(int)ocsf["class_uid"]!])
        {
            ocsf.ContainsKey(attribute).Should().BeTrue($"class {ocsf["class_uid"]} requires {attribute}");
        }
    }

    private static AuditDraft Draft(string action, AuditCategory category, string actor = "alice", AuditOutcome outcome = AuditOutcome.Succeeded)
        => new(Guid.CreateVersion7(At), At, UserId.Create(actor), action, category, outcome);

    private static AuditRecord Record(AuditDraft draft) => AuditRecord.Append(draft, 7, AuditRecord.Genesis, At.AddMilliseconds(5));
}

public sealed class AuditStreamOptionsValidatorTests
{
    private static readonly string Secret = "whsec_" + Convert.ToBase64String(new byte[32]);

    [Fact]
    public void Validate_should_accept_no_stream_and_both_streams_configured()
    {
        var validator = new AuditStreamOptionsValidator();
        var both = new AuditStreamOptions
        {
            Webhook = { Url = new Uri("https://siem.example.test/hook"), Secret = Secret },
            Syslog = { Host = "collector.example.test" },
        };

        validator.Validate(null, new AuditStreamOptions()).Succeeded.Should().BeTrue();
        validator.Validate(null, both).Succeeded.Should().BeTrue();
        both.EnabledStreams.Should().Equal("webhook", "syslog");
        new AuditStreamOptions().EnabledStreams.Should().BeEmpty();
    }

    [Theory]
    [InlineData("http://siem.example.test/hook", true, "Webhook:Url")]
    [InlineData("https://user:pass@siem.example.test/hook", true, "Webhook:Url")]
    [InlineData("https://siem.example.test/hook", false, "Webhook:Secret")]
    public void Validate_should_refuse_a_webhook_stream_without_https_or_a_secret(string url, bool withSecret, string failing)
    {
        var result = new AuditStreamOptionsValidator().Validate(null, new AuditStreamOptions
        {
            Webhook = { Url = new Uri(url), Secret = withSecret ? Secret : null },
        });

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain(failing);
    }

    [Fact]
    public void Validate_should_refuse_certificates_over_plain_tcp_a_key_without_a_certificate_and_a_bad_port_or_hostname()
    {
        var validator = new AuditStreamOptionsValidator();

        validator.Validate(null, new AuditStreamOptions { Syslog = { Host = "c", Transport = SyslogTransport.Tcp, ClientCertificatePath = "/c.pfx" } })
            .FailureMessage.Should().Contain("need Transport Tls");
        validator.Validate(null, new AuditStreamOptions { Syslog = { Host = "c", ClientCertificateKeyPath = "/c.key" } })
            .FailureMessage.Should().Contain("need ClientCertificatePath");
        validator.Validate(null, new AuditStreamOptions { Syslog = { Host = "c", Port = 0 } })
            .FailureMessage.Should().Contain("Port");
        validator.Validate(null, new AuditStreamOptions { Syslog = { Host = "c", Hostname = "two words" } })
            .FailureMessage.Should().Contain("Hostname");
        validator.Validate(null, new AuditStreamOptions { Syslog = { Host = "c", Transport = SyslogTransport.Tcp } })
            .Succeeded.Should().BeTrue();
    }
}
