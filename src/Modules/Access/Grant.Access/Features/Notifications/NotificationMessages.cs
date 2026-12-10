using System.Globalization;
using System.Text;
using System.Text.Json;
using Grant.Access.Domain;
using Grant.Access.Features.Policies;
using Grant.Identity.Contracts;
using Grant.Inventory.Contracts;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Serialization;

namespace Grant.Access.Features.Notifications;

/// <summary>What the dispatcher knows of a notification when it composes its messages.</summary>
/// <param name="Notification">The notification.</param>
/// <param name="Request">The request it concerns, for a request's or a grant's notification.</param>
/// <param name="Database">The database it concerns, when it still exists.</param>
/// <param name="People">The people it names (requester, actor) that Grant knows, by subject.</param>
internal sealed record NotificationFacts(
    Notification Notification,
    AccessRequest? Request,
    RequestableDatabase? Database,
    IReadOnlyDictionary<UserId, PersonSummary> People)
{
    /// <summary>How a person reads in an email: their name, or their subject when Grant knows no name.</summary>
    public string NameOf(UserId? subject)
        => subject is not { } known ? "Grant"
            : People.TryGetValue(known, out var person) && person.Name is { } name ? name.Value : known.Value;
}

/// <summary>An email's subject and text, the same for each of its recipients.</summary>
/// <param name="Subject">The subject.</param>
/// <param name="Body">The plain text.</param>
internal sealed record EmailMessage(string Subject, string Body);

/// <summary>
/// The messages of a notification: the webhook message every notification sends, and the email
/// of those that people hear of. Plain text only: nothing a name or a comment holds can turn into
/// markup in a mail reader.
/// </summary>
internal static class NotificationMessages
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { WireNames.Converter() } };

    /// <summary>The body of the webhook message: <c>{ "type", "timestamp", "data" }</c>, as Standard Webhooks suggests.</summary>
    public static string WebhookBody(NotificationFacts facts, Links links)
    {
        var notification = facts.Notification;
        object data = facts.Request is { } request
            ? new RequestNotificationData(RequestOf(facts, request, links), PersonOf(facts, notification.Actor), notification.Comment)
            : new PolicyNotificationData(
                notification.DatabaseId is null || notification.Cause == PolicyChangeCause.DatabaseMoved ? PolicySource.EnvironmentKind : PolicySource.Database,
                notification.EnvironmentKind ?? facts.Database?.EnvironmentKind,
                notification.DatabaseId is { } databaseId ? DatabaseOf(facts, databaseId) : null,
                notification.Policy is { } policy ? new PolicyPayload(policy.Approvals, policy.MaxDuration, AutoApprovalPayload.From(policy.AutoApproval)) : null,
                PersonOf(facts, notification.Actor),
                PolicyLink(notification, links),
                notification.Cause ?? PolicyChangeCause.Policy,
                notification.Environment is { } environment
                    ? new EnvironmentChangePayload(environment, notification.PreviousEnvironment, notification.PreviousEnvironmentKind)
                    : null);
        return JsonSerializer.Serialize(new WebhookMessage(notification.Type, notification.OccurredAt, data), Json);
    }

    /// <summary>The email of the notification; <see langword="null"/> for one no one is emailed about.</summary>
    public static EmailMessage? Email(NotificationFacts facts, Links links)
    {
        var notification = facts.Notification;
        if (notification.Type == NotificationType.PolicyChanged)
        {
            return PolicyEmail(facts, links);
        }

        if (facts.Request is not { } request)
        {
            return null;
        }

        var access = $"{Name(request.Profile)} access to {DatabaseName(facts, request.DatabaseId)}";
        var actor = facts.NameOf(notification.Actor);
        var text = new StringBuilder();
        string subject;
        switch (notification.Type)
        {
            case NotificationType.RequestSubmitted:
                subject = $"{facts.NameOf(request.Requester)} asks for {access}";
                text.Append(CultureInfo.InvariantCulture, $"{facts.NameOf(request.Requester)} asks for {access} for {Describe(request.Duration.Value)}, ")
                    .AppendLine(request.RequestedStart is { } start ? $"from {Describe(start)}." : "from its approval.")
                    .AppendLine()
                    .AppendLine(CultureInfo.InvariantCulture, $"Reason: {request.Reason.Value}");
                if (request.RequiredApprovals.Value > 1)
                {
                    text.AppendLine(CultureInfo.InvariantCulture, $"It needs {request.RequiredApprovals.Value} approvals from different owners.");
                }

                AppendLink(text, "Approve or refuse it in Grant", links.Request(request.Id));
                break;
            case NotificationType.RequestApproved:
                subject = $"Your {access} is approved";
                text.AppendLine(notification.Actor is null
                        ? $"The approval policy of {DatabaseName(facts, request.DatabaseId)} approved your request for {access}."
                        : $"{actor} approved your request for {access}.")
                    .AppendLine(CultureInfo.InvariantCulture, $"It lasts from {Describe(request.GrantStart)} to {Describe(request.GrantEnd)}.");
                AppendComment(text, "Comment", notification.Comment);
                AppendLink(text, "See it in Grant", links.Request(request.Id));
                break;
            case NotificationType.RequestRefused:
                subject = $"Your request for {access} was refused";
                text.AppendLine(CultureInfo.InvariantCulture, $"{actor} refused your request for {access}.");
                AppendComment(text, "Comment", notification.Comment);
                AppendLink(text, "See it in Grant", links.Request(request.Id));
                break;
            case NotificationType.RequestLapsed:
                subject = $"Your request for {access} lapsed";
                text.AppendLine(CultureInfo.InvariantCulture, $"No one decided your request for {access} in time: it lapsed on {Describe(notification.OccurredAt)}.")
                    .AppendLine("Ask again if you still need it.");
                AppendLink(text, "See it in Grant", links.Request(request.Id));
                break;
            case NotificationType.GrantRevoked:
                subject = $"Your {access} was revoked";
                text.AppendLine(CultureInfo.InvariantCulture, $"{actor} revoked your {access} on {Describe(notification.OccurredAt)}.");
                AppendComment(text, "Reason", notification.Comment);
                AppendLink(text, "See it in Grant", links.Request(request.Id));
                break;
            case NotificationType.GrantExpired:
                subject = $"Your {access} expired";
                text.AppendLine(CultureInfo.InvariantCulture, $"Your {access} ended on {Describe(request.GrantEnd)}.")
                    .AppendLine("Ask again if you still need it.");
                AppendLink(text, "See it in Grant", links.Request(request.Id));
                break;
            default:
                return null;
        }

        return new EmailMessage(subject, text.ToString());
    }

    /// <summary>A duration as people read it: <c>1 day 4 hours</c>, <c>30 minutes</c>.</summary>
    public static string Describe(TimeSpan duration)
    {
        List<string> parts = [];
        Add(duration.Days, "day");
        Add(duration.Hours, "hour");
        Add(duration.Minutes, "minute");
        return parts.Count == 0 ? "0 minutes" : string.Join(' ', parts);

        void Add(int count, string unit)
        {
            if (count > 0)
            {
                parts.Add(string.Create(CultureInfo.InvariantCulture, $"{count} {unit}{(count > 1 ? "s" : string.Empty)}"));
            }
        }
    }

    private static EmailMessage PolicyEmail(NotificationFacts facts, Links links)
    {
        var notification = facts.Notification;
        var actor = facts.NameOf(notification.Actor);
        var text = new StringBuilder();
        string subject;
        if (notification is { Cause: PolicyChangeCause.EnvironmentReclassified, Environment: { } environment, EnvironmentKind: { } newKind })
        {
            var kind = Name(newKind);
            subject = $"The approval policy of the databases in {environment} changed";
            text.Append(CultureInfo.InvariantCulture, $"{actor} reclassified the environment {environment}")
                .Append(notification.PreviousEnvironmentKind is { } previousKind ? $" from {Name(previousKind)} to {kind}" : $" as {kind}")
                .AppendLine(CultureInfo.InvariantCulture, $": its databases without a policy of their own follow the approval policy of {kind} databases:");
            AppendPolicy(text, notification.Policy ?? throw new InvalidOperationException("A reclassification's notification keeps the policy in force."));
        }
        else if (notification is { Cause: PolicyChangeCause.DatabaseMoved, DatabaseId: { } movedId, Environment: { } destination, EnvironmentKind: { } destinationKind })
        {
            var database = DatabaseName(facts, movedId);
            var kind = Name(destinationKind);
            subject = $"The approval policy of {database} changed";
            text.Append(CultureInfo.InvariantCulture, $"{actor} moved {database}")
                .Append(notification.PreviousEnvironment is { } origin
                    ? $" from the environment {origin}{(notification.PreviousEnvironmentKind is { } originKind ? $" ({Name(originKind)})" : string.Empty)}"
                    : string.Empty)
                .AppendLine(CultureInfo.InvariantCulture, $" to {destination} ({kind}): without a policy of its own, it follows the approval policy of {kind} databases:");
            AppendPolicy(text, notification.Policy ?? throw new InvalidOperationException("A move's notification keeps the policy in force."));
        }
        else if (notification.DatabaseId is { } databaseId)
        {
            var database = DatabaseName(facts, databaseId);
            if (notification.Policy is { } policy)
            {
                subject = $"The approval policy of {database} changed";
                text.AppendLine(CultureInfo.InvariantCulture, $"{actor} gave {database} its own approval policy:");
                AppendPolicy(text, policy);
            }
            else
            {
                var kind = facts.Database is { } known ? $"{Name(known.EnvironmentKind)} databases" : "its environment kind";
                subject = $"{database} follows the approval policy of {kind} again";
                text.AppendLine(CultureInfo.InvariantCulture, $"{actor} removed the approval policy of {database}: it follows the policy of {kind} again.");
            }
        }
        else
        {
            var kind = notification.EnvironmentKind is { } environmentKind ? Name(environmentKind) : "some";
            subject = $"The approval policy of {kind} databases changed";
            text.AppendLine(CultureInfo.InvariantCulture, $"{actor} changed the approval policy of {kind} databases, for those without a policy of their own:");
            AppendPolicy(text, notification.Policy ?? throw new InvalidOperationException("A kind's policy change keeps its policy."));
        }

        text.AppendLine()
            .AppendLine("Requests already submitted keep the policy that judged them.");
        AppendLink(text, "See it in Grant", PolicyLink(notification, links));
        return new EmailMessage(subject, text.ToString());
    }

    private static void AppendPolicy(StringBuilder text, ApprovalPolicy policy)
    {
        text.AppendLine()
            .AppendLine(CultureInfo.InvariantCulture, $"- Approvals: {policy.Approvals.Value} from different owners, never the requester")
            .AppendLine(CultureInfo.InvariantCulture, $"- Longest duration: {Describe(policy.MaxDuration.Value)}")
            .AppendLine(policy.AutoApproval is { } auto
                ? $"- Approves alone: {Name(auto.UpTo)} access for up to {Describe(auto.MaxDuration.Value)}"
                : "- Approves alone: never");
    }

    private static void AppendComment(StringBuilder text, string label, DecisionComment? comment)
    {
        if (comment is { } said)
        {
            text.AppendLine().AppendLine(CultureInfo.InvariantCulture, $"{label}: {said.Value}");
        }
    }

    private static void AppendLink(StringBuilder text, string label, Uri? link)
    {
        if (link is not null)
        {
            text.AppendLine().AppendLine(CultureInfo.InvariantCulture, $"{label}: {link.AbsoluteUri}");
        }
    }

    private static RequestPayload RequestOf(NotificationFacts facts, AccessRequest request, Links links)
        => new(
            request.Id,
            DatabaseOf(facts, request.DatabaseId),
            PersonOf(facts, request.Requester) ?? new PersonPayload(request.Requester, null),
            request.Profile,
            request.Duration,
            request.Reason,
            request.RequestedStart,
            request.GrantStart is { } start && request.GrantEnd is { } end ? new GrantWindowPayload(start, end) : null,
            links.Request(request.Id));

    private static DatabasePayload DatabaseOf(NotificationFacts facts, DatabaseId id)
        => facts.Database is { } database && database.Id == id
            ? new DatabasePayload(id, database.Name, database.EnvironmentKind)
            : new DatabasePayload(id, null, null);

    private static PersonPayload? PersonOf(NotificationFacts facts, UserId? subject)
        => subject is not { } known ? null
            : new PersonPayload(known, facts.People.TryGetValue(known, out var person) ? person.Name : null);

    private static Uri? PolicyLink(Notification notification, Links links)
        => notification.DatabaseId is { } databaseId ? links.Database(databaseId) : links.Policies();

    private static string DatabaseName(NotificationFacts facts, DatabaseId id)
        => facts.Database is { } database && database.Id == id ? database.Name : $"database {id}";

    private static string Describe(DateTimeOffset? instant)
        => instant is { } known ? known.ToUniversalTime().ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture) : "an unknown time";

    private static string Name(AccessProfile profile) => profile switch
    {
        AccessProfile.Read => "read",
        AccessProfile.Write => "write",
        AccessProfile.Admin => "admin",
        _ => profile.ToString(),
    };

    private static string Name(EnvironmentKind kind) => kind switch
    {
        EnvironmentKind.Production => "production",
        EnvironmentKind.NonProduction => "non-production",
        _ => kind.ToString(),
    };
}

/// <summary>Links to Grant's screens, under <see cref="NotificationOptions.BaseUrl"/>; none without it.</summary>
/// <param name="BaseUrl">Grant's public address.</param>
internal sealed record Links(Uri? BaseUrl)
{
    private Uri? Root => BaseUrl is null ? null : new Uri(BaseUrl.AbsoluteUri.TrimEnd('/') + "/");

    /// <summary>A request's screen.</summary>
    public Uri? Request(AccessRequestId id) => Under($"requests/{id}");

    /// <summary>A database's screen.</summary>
    public Uri? Database(DatabaseId id) => Under($"databases/{id}");

    /// <summary>The policies' screen.</summary>
    public Uri? Policies() => Under("policies");

    private Uri? Under(string path) => Root is { } root ? new Uri(root, path) : null;
}

/// <summary>A webhook message, as Standard Webhooks suggests its body.</summary>
/// <param name="Type">What it announces.</param>
/// <param name="Timestamp">When it happened.</param>
/// <param name="Data">What it is about.</param>
internal sealed record WebhookMessage(NotificationType Type, DateTimeOffset Timestamp, object Data);

/// <summary>A person a message names.</summary>
/// <param name="Subject">Their subject.</param>
/// <param name="Name">Their name, when Grant knows it.</param>
internal sealed record PersonPayload(UserId Subject, PersonName? Name);

/// <summary>A database a message names.</summary>
/// <param name="Id">Its identifier.</param>
/// <param name="Name">Its name, when it still exists.</param>
/// <param name="EnvironmentKind">Its environment's kind, when it still exists.</param>
internal sealed record DatabasePayload(DatabaseId Id, string? Name, EnvironmentKind? EnvironmentKind);

/// <summary>A grant's window.</summary>
/// <param name="Start">When it starts.</param>
/// <param name="End">When it ends.</param>
internal sealed record GrantWindowPayload(DateTimeOffset Start, DateTimeOffset End);

/// <summary>A request, as a message gives it.</summary>
/// <param name="Id">Its identifier.</param>
/// <param name="Database">Its database.</param>
/// <param name="Requester">Who asked.</param>
/// <param name="Profile">The profile asked for.</param>
/// <param name="Duration">How long the access lasts.</param>
/// <param name="Reason">Why the requester asked.</param>
/// <param name="Start">The start the requester scheduled, if any.</param>
/// <param name="Grant">Its grant's window, once approved.</param>
/// <param name="Url">Its screen in Grant, with <see cref="NotificationOptions.BaseUrl"/>.</param>
internal sealed record RequestPayload(
    AccessRequestId Id,
    DatabasePayload Database,
    PersonPayload Requester,
    AccessProfile Profile,
    AccessDuration Duration,
    RequestReason Reason,
    DateTimeOffset? Start,
    GrantWindowPayload? Grant,
    Uri? Url);

/// <summary>The data of a request's or a grant's message.</summary>
/// <param name="Request">The request.</param>
/// <param name="Actor">Who did it; <see langword="null"/> when Grant did.</param>
/// <param name="Comment">What they said: a decision's comment or a revocation's reason.</param>
internal sealed record RequestNotificationData(RequestPayload Request, PersonPayload? Actor, DecisionComment? Comment);

/// <summary>The data of a policy change's message.</summary>
/// <param name="Scope">Whether a kind's policy or a database's own changed.</param>
/// <param name="EnvironmentKind">The kind whose policy changed, or the database's kind.</param>
/// <param name="Database">The database whose own policy changed.</param>
/// <param name="Policy">The policy it set; <see langword="null"/> when a database's own was removed.</param>
/// <param name="Actor">Who changed it.</param>
/// <param name="Url">Its screen in Grant, with <see cref="NotificationOptions.BaseUrl"/>.</param>
/// <param name="Cause">What changed the policy in force: a policy, an environment's reclassification or a database's move.</param>
/// <param name="Environment">The environment reclassified or moved to; <see langword="null"/> when a policy changed.</param>
internal sealed record PolicyNotificationData(
    PolicySource Scope,
    EnvironmentKind? EnvironmentKind,
    DatabasePayload? Database,
    PolicyPayload? Policy,
    PersonPayload? Actor,
    Uri? Url,
    PolicyChangeCause Cause,
    EnvironmentChangePayload? Environment);

/// <summary>The environment an inventory change concerns, in a policy change's message.</summary>
/// <param name="Name">The environment reclassified, or the one a database moved to.</param>
/// <param name="PreviousName">The environment a database moved from; <see langword="null"/> for a reclassification.</param>
/// <param name="PreviousKind">The kind before: the reclassified environment's, or the one the database moved from.</param>
internal sealed record EnvironmentChangePayload(string Name, string? PreviousName, EnvironmentKind? PreviousKind);
