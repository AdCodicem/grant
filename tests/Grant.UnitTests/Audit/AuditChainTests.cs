using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Grant.Audit.Domain;
using Grant.SharedKernel.Auditing;

namespace Grant.UnitTests.Audit;

public sealed class CanonicalJsonTests
{
    [Fact]
    public void Serialize_should_sort_members_and_drop_whitespace()
    {
        var node = JsonNode.Parse("""{ "b": [1, {"z": true, "a": null}], "a": "x", "B": false }""");

        Encoding.UTF8.GetString(CanonicalJson.Serialize(node)).Should().Be("""{"B":false,"a":"x","b":[1,{"a":null,"z":true}]}""");
    }

    [Fact]
    public void Serialize_should_escape_only_what_json_requires()
    {
        var node = new JsonObject { ["text"] = "quote \" backslash \\ tab \t bell \u0007 é <tag> €" };

        Encoding.UTF8.GetString(CanonicalJson.Serialize(node)).Should().Be("{\"text\":\"quote \\\" backslash \\\\ tab \\t bell \\u0007 é <tag> €\"}");
    }

    [Theory]
    [InlineData("1.50", "1.5")]
    [InlineData("100", "100")]
    [InlineData("-0.25", "-0.25")]
    [InlineData("9007199254740993", "9007199254740993")]
    public void Serialize_should_write_a_number_as_the_shortest_decimal_of_its_value(string written, string expected)
    {
        Encoding.UTF8.GetString(CanonicalJson.Serialize(JsonNode.Parse(written))).Should().Be(expected);
    }
}

public sealed class AuditRecordTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 10, 9, 30, 0, TimeSpan.Zero);

    [Fact]
    public void Append_should_hash_the_canonical_form_with_the_previous_hash()
    {
        var record = AuditRecord.Append(Draft(), 1, AuditRecord.Genesis, At.AddTicks(1234567));

        var expected = Convert.ToHexStringLower(SHA256.HashData(CanonicalJson.Serialize(record.ToCanonicalNode())));
        record.Hash.Should().Be(expected).And.Be(record.ComputeHash());
        record.ToCanonicalNode()["previousHash"]!.GetValue<string>().Should().Be(AuditRecord.Genesis);
        record.ToCanonicalNode()["recordedAt"]!.GetValue<string>().Should().Be("2026-12-10T09:30:00.123456Z");
    }

    [Fact]
    public void Append_should_give_another_hash_when_the_previous_hash_differs()
    {
        var first = AuditRecord.Append(Draft(), 2, AuditRecord.Genesis, At);
        var second = AuditRecord.Append(Draft(), 2, new string('a', 64), At);

        second.Hash.Should().NotBe(first.Hash);
    }

    [Fact]
    public void ToMicroseconds_should_truncate_to_the_precision_of_postgresql()
    {
        AuditRecord.ToMicroseconds(At.AddTicks(19)).Should().Be(At.AddTicks(10));
    }

    private static AuditDraft Draft() => new(Guid.Parse("01938a1e-7a00-7000-8000-000000000001"), At, UserId.Create("alice"), "access.request.approved", AuditCategory.Change, AuditOutcome.Succeeded)
    {
        Targets = [new AuditTarget(AuditTarget.Request, "r-1")],
        Reason = "on call",
        Details = new JsonObject { ["profile"] = "read" },
    };
}
