using System.Reflection;
using System.Text;
using System.Text.Json.Nodes;
using Grant.Audit.Domain;
using Grant.SharedKernel.Auditing;

namespace Grant.Audit.Features.Streams;

/// <summary>An OCSF event class: its identifier, name and category.</summary>
/// <param name="Uid">The class's identifier, such as 3002.</param>
/// <param name="Name">Its name, such as <c>Authentication</c>.</param>
/// <param name="CategoryUid">Its category's identifier, such as 3.</param>
/// <param name="CategoryName">Its category's name.</param>
public sealed record OcsfClass(int Uid, string Name, int CategoryUid, string CategoryName)
{
    /// <summary>Authentication (3002): sign-in, sign-out, a session ended.</summary>
    public static readonly OcsfClass Authentication = new(3002, "Authentication", 3, "Identity & Access Management");

    /// <summary>Entity Management (3004): inventory, policy and audit settings changes.</summary>
    public static readonly OcsfClass EntityManagement = new(3004, "Entity Management", 3, "Identity & Access Management");

    /// <summary>User Access Management (3005): requests, decisions and grants.</summary>
    public static readonly OcsfClass UserAccessManagement = new(3005, "User Access Management", 3, "Identity & Access Management");

    /// <summary>API Activity (6003): reads and refused calls.</summary>
    public static readonly OcsfClass ApiActivity = new(6003, "API Activity", 6, "Application Activity");
}

/// <summary>Where an action falls in OCSF: its class and its activity.</summary>
/// <param name="Class">The event class.</param>
/// <param name="ActivityId">The activity's identifier in that class; 99 for <c>Other</c>.</param>
/// <param name="ActivityName">The activity's name.</param>
public sealed record OcsfActivity(OcsfClass Class, int ActivityId, string ActivityName)
{
    /// <summary>The event type: the class's identifier times 100, plus the activity's.</summary>
    public long TypeUid => (Class.Uid * 100L) + ActivityId;
}

/// <summary>
/// Turns an audit record into an <see href="https://schema.ocsf.io/">OCSF</see> 1.10 event, as the
/// Syslog stream sends it. The record itself, in its canonical form with its hash, rides in
/// <c>raw_data</c>, so a SIEM can check the chain from what it received.
/// </summary>
public static class OcsfEvents
{
    /// <summary>The OCSF version the events follow.</summary>
    public const string Version = "1.10.0";

    /// <summary>The product the events come from.</summary>
    public const string ProductName = "Grant";

    private static readonly string ProductVersion = ReadProductVersion();

    /// <summary>The OCSF class and activity of <paramref name="record"/>'s action.</summary>
    public static OcsfActivity ActivityOf(AuditRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return ActivityOf(record.Action, record.Category, ParseObject(record.Details));
    }

    /// <summary>
    /// The OCSF class and activity of <paramref name="action"/>; an action this table does not name
    /// falls in its <paramref name="category"/>'s class, as <c>Other</c>.
    /// </summary>
    public static OcsfActivity ActivityOf(string action, AuditCategory category, JsonObject? details)
    {
        ArgumentNullException.ThrowIfNull(action);
        var verb = action[(action.LastIndexOf('.') + 1)..];
        return action switch
        {
            "security.session.signed-in" or "security.session.sign-in-failed" => new(OcsfClass.Authentication, 1, "Logon"),
            "security.session.signed-out" or "security.session.ended" => new(OcsfClass.Authentication, 2, "Logoff"),
            "security.call.refused" => ApiActivityOf(StringOf(details, "method")),
            _ when action.EndsWith(".api.read", StringComparison.Ordinal) => new(OcsfClass.ApiActivity, 2, "Read"),
            "access.request.approved" when details?["granted"] is JsonValue granted && granted.TryGetValue<bool>(out var made) && made
                => new(OcsfClass.UserAccessManagement, 1, "Assign Privileges"),
            "access.grant.expired" or "access.grant.relinquished" or "access.grant.revoked" => new(OcsfClass.UserAccessManagement, 2, "Revoke Privileges"),
            _ when action.StartsWith("access.request.", StringComparison.Ordinal) => new(OcsfClass.UserAccessManagement, 99, Other(verb)),
            "inventory.environment.defined" or "inventory.database.registered" => new(OcsfClass.EntityManagement, 1, "Create"),
            "access.database-policy.changed" when details?["replaced"] is JsonValue replaced && replaced.TryGetValue<bool>(out var had) && !had
                => new(OcsfClass.EntityManagement, 1, "Create"),
            "inventory.environment.reclassified" or "inventory.database.edited" or "inventory.database.owners-changed"
                or "inventory.database.profiles-changed" or "access.kind-policy.changed" or "access.database-policy.changed"
                or "audit.level.set" => new(OcsfClass.EntityManagement, 3, "Update"),
            "inventory.database.moved" => new(OcsfClass.EntityManagement, 5, "Move"),
            "inventory.database.retired" or "access.database-policy.removed" or "audit.records.purged" => new(OcsfClass.EntityManagement, 4, "Delete"),
            _ => category switch
            {
                AuditCategory.Security => new(OcsfClass.Authentication, 99, Other(verb)),
                AuditCategory.Read => new(OcsfClass.ApiActivity, 2, "Read"),
                _ => new(OcsfClass.EntityManagement, 99, Other(verb)),
            },
        };
    }

    /// <summary>The OCSF event of <paramref name="record"/>.</summary>
    public static JsonObject ToEvent(AuditRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        var details = ParseObject(record.Details);
        var targets = JsonNode.Parse(record.Targets)?.AsArray() ?? [];
        var activity = ActivityOf(record.Action, record.Category, details);
        var succeeded = record.Outcome == AuditOutcome.Succeeded;
        var ocsf = new JsonObject
        {
            ["category_uid"] = activity.Class.CategoryUid,
            ["category_name"] = activity.Class.CategoryName,
            ["class_uid"] = activity.Class.Uid,
            ["class_name"] = activity.Class.Name,
            ["activity_id"] = activity.ActivityId,
            ["activity_name"] = activity.ActivityName,
            ["type_uid"] = activity.TypeUid,
            ["type_name"] = $"{activity.Class.Name}: {activity.ActivityName}",
            ["severity_id"] = succeeded ? 1 : 2,
            ["severity"] = succeeded ? "Informational" : "Low",
            ["status_id"] = succeeded ? 1 : 2,
            ["status"] = succeeded ? "Success" : "Failure",
            ["time"] = record.OccurredAt.ToUnixTimeMilliseconds(),
            ["message"] = record.Action,
            ["metadata"] = Metadata(record),
            ["actor"] = new JsonObject { ["user"] = User(record.Actor.Value) },
            ["raw_data"] = Encoding.UTF8.GetString(AuditStreamPayload.Serialize(record)),
        };
        if (!succeeded && record.Reason is { } reason)
        {
            ocsf["status_detail"] = reason;
        }

        if (record.ClientAddress is { } address)
        {
            ocsf["src_endpoint"] = new JsonObject { ["ip"] = address };
        }

        if (record.UserAgent is { } userAgent)
        {
            ocsf["http_request"] = new JsonObject { ["user_agent"] = userAgent };
        }

        if (activity.Class == OcsfClass.Authentication)
        {
            AddAuthentication(ocsf, record);
        }
        else if (activity.Class == OcsfClass.UserAccessManagement)
        {
            AddUserAccessManagement(ocsf, record, details, targets);
        }
        else if (activity.Class == OcsfClass.ApiActivity)
        {
            AddApiActivity(ocsf, details, targets);
        }
        else
        {
            AddEntityManagement(ocsf, record, details, targets);
        }

        return ocsf;
    }

    private static JsonObject Metadata(AuditRecord record)
    {
        var metadata = new JsonObject
        {
            ["version"] = Version,
            ["uid"] = record.EventId.ToString("D"),
            ["sequence"] = record.Sequence,
            ["event_code"] = record.Action,
            ["log_name"] = "audit",
            ["logged_time"] = record.RecordedAt.ToUnixTimeMilliseconds(),
            ["product"] = new JsonObject { ["name"] = ProductName, ["vendor_name"] = ProductName, ["version"] = ProductVersion },
        };
        if (record.TraceId is { } traceId)
        {
            metadata["correlation_uid"] = traceId;
        }

        return metadata;
    }

    private static void AddAuthentication(JsonObject ocsf, AuditRecord record)
    {
        ocsf["user"] = User(record.Actor.Value);
        ocsf["auth_protocol_id"] = 4;
        ocsf["auth_protocol"] = "OpenID";
        ocsf["service"] = new JsonObject { ["name"] = ProductName };
    }

    private static void AddUserAccessManagement(JsonObject ocsf, AuditRecord record, JsonObject? details, JsonArray targets)
    {
        ocsf["user"] = User(StringOf(details, "requester") ?? record.Actor.Value);
        ocsf["privileges"] = StringOf(details, "profile") is { } profile ? new JsonArray(profile) : new JsonArray();
        ocsf["resources"] = Resources(targets, type => type != AuditTarget.Request);
    }

    private static void AddApiActivity(JsonObject ocsf, JsonObject? details, JsonArray targets)
    {
        var method = StringOf(details, "method") ?? "GET";
        var route = StringOf(details, "route") ?? StringOf(details, "path") ?? string.Empty;
        ocsf["api"] = new JsonObject
        {
            ["operation"] = $"{method} {route}".TrimEnd(),
            ["service"] = new JsonObject { ["name"] = ProductName },
        };
        var request = ocsf["http_request"] as JsonObject ?? [];
        request["http_method"] = method;
        if (StringOf(details, "path") is { } path)
        {
            request["url"] = StringOf(details, "query") is { Length: > 0 } query
                ? new JsonObject { ["path"] = path, ["query_string"] = query.TrimStart('?') }
                : new JsonObject { ["path"] = path };
        }

        ocsf["http_request"] = request;
        if (details?["status"] is JsonValue status && status.TryGetValue<int>(out var code))
        {
            ocsf["http_response"] = new JsonObject { ["code"] = code };
        }

        // OCSF requires where the call came from: an action from a call always knows it, else it says so.
        ocsf["src_endpoint"] ??= new JsonObject { ["name"] = "unknown" };
        if (targets.Count > 0)
        {
            ocsf["resources"] = Resources(targets, _ => true);
        }
    }

    private static void AddEntityManagement(JsonObject ocsf, AuditRecord record, JsonObject? details, JsonArray targets)
    {
        var entity = targets.FirstOrDefault() is JsonObject target
            ? new JsonObject { ["type"] = (string?)target["type"], ["uid"] = (string?)target["id"] }
            : new JsonObject { ["type"] = record.Action[..Math.Max(0, record.Action.LastIndexOf('.'))] };
        if (StringOf(details, "name") is { } name)
        {
            entity["name"] = name;
        }

        ocsf["entity"] = entity;
    }

    private static JsonObject User(string subject)
    {
        var user = new JsonObject { ["uid"] = subject };
        if (UserId.IsReserved(subject))
        {
            user["type_id"] = 3;
            user["type"] = "System";
        }

        return user;
    }

    private static JsonArray Resources(JsonArray targets, Func<string?, bool> keep)
        => [.. targets.OfType<JsonObject>()
            .Where(target => keep((string?)target["type"]))
            .Select(target => (JsonNode)new JsonObject { ["type"] = (string?)target["type"], ["uid"] = (string?)target["id"] })];

    private static OcsfActivity ApiActivityOf(string? method) => method?.ToUpperInvariant() switch
    {
        "GET" or "HEAD" => new(OcsfClass.ApiActivity, 2, "Read"),
        "POST" => new(OcsfClass.ApiActivity, 1, "Create"),
        "PUT" or "PATCH" => new(OcsfClass.ApiActivity, 3, "Update"),
        "DELETE" => new(OcsfClass.ApiActivity, 4, "Delete"),
        _ => new(OcsfClass.ApiActivity, 99, "Other"),
    };

    private static string Other(string verb) => verb.Length == 0 ? "Other" : char.ToUpperInvariant(verb[0]) + verb[1..].Replace('-', ' ');

    private static string? StringOf(JsonObject? details, string name)
        => details?[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static JsonObject? ParseObject(string? json) => json is null ? null : JsonNode.Parse(json) as JsonObject;

    private static string ReadProductVersion()
    {
        var version = typeof(OcsfEvents).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
        var metadata = version.IndexOf('+', StringComparison.Ordinal);
        return metadata < 0 ? version : version[..metadata];
    }
}
