using Grant.Access.Domain;
using Grant.Access.Features.Requests;
using Grant.Access.Persistence;
using Grant.Identity.Contracts;
using Grant.Inventory.Contracts;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Identity;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Grant.Access.Features.Notifications;

/// <summary>
/// Turns a notification into its deliveries: the webhook message when webhooks are configured, and
/// one email per recipient Grant has an address for when email is. Grant emails no one about what
/// they did themselves.
/// </summary>
public sealed class NotificationExpander(AccessDbContext db, ISender sender, IOptions<NotificationOptions> options, TimeProvider clock)
{
    /// <summary>The deliveries of <paramref name="notification"/>, none when no channel is configured.</summary>
    public async Task<IReadOnlyList<Delivery>> ExpandAsync(Notification notification, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (!settings.Webhook.IsConfigured && !settings.Email.IsConfigured)
        {
            return [];
        }

        var now = clock.GetUtcNow();
        var facts = await GatherAsync(notification, cancellationToken);
        var links = new Links(settings.BaseUrl);
        List<Delivery> deliveries = [];
        if (settings.Webhook.IsConfigured)
        {
            deliveries.Add(Delivery.Webhook(notification.Id, NotificationMessages.WebhookBody(facts, links), now));
        }

        if (settings.Email.IsConfigured && NotificationMessages.Email(facts, links) is { } email)
        {
            foreach (var recipient in await RecipientsAsync(facts, now, cancellationToken))
            {
                deliveries.Add(Delivery.Email(notification.Id, recipient, email.Subject, email.Body, now));
            }
        }

        return deliveries;
    }

    private async Task<NotificationFacts> GatherAsync(Notification notification, CancellationToken cancellationToken)
    {
        var request = notification.RequestId is { } requestId
            ? await db.Requests.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Id == requestId, cancellationToken)
            : null;
        var database = notification.DatabaseId is { } databaseId
            ? await sender.Send(new GetRequestableDatabase(databaseId), cancellationToken)
            : null;
        UserId[] named = [.. new[] { request?.Requester, notification.Actor }.OfType<UserId>().Distinct()];
        var people = named.Length == 0 ? [] : await sender.Send(new FindPeople(named), cancellationToken);
        return new NotificationFacts(notification, request, database, people.ToDictionary(person => person.Subject));
    }

    private async Task<IReadOnlyList<EmailAddress>> RecipientsAsync(NotificationFacts facts, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var notification = facts.Notification;
        IReadOnlyList<PersonSummary> people = notification.Type switch
        {
            NotificationType.RequestSubmitted when facts.Database is { } database => await OwnersAsync([database], cancellationToken),
            NotificationType.RequestApproved or NotificationType.RequestRefused or NotificationType.RequestLapsed
                or NotificationType.GrantRevoked or NotificationType.GrantExpired when facts.Request is { } request
                => await PeopleAsync([request.Requester], cancellationToken),
            NotificationType.PolicyChanged => await AffectedAsync(facts, now, cancellationToken),
            _ => [],
        };

        // The requester never approves their own request; no one hears of what they did.
        UserId?[] excluded = [notification.Actor, notification.Type == NotificationType.RequestSubmitted ? facts.Request?.Requester : null];
        return [.. people
            .Where(person => !excluded.Contains(person.Subject) && person.Email is not null)
            .Select(person => person.Email!.Value)
            .DistinctBy(address => address.Value.ToUpperInvariant())];
    }

    /// <summary>The owners of the databases a policy change applies to, and the people with an open request on them.</summary>
    private async Task<IReadOnlyList<PersonSummary>> AffectedAsync(NotificationFacts facts, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var notification = facts.Notification;
        IReadOnlyList<RequestableDatabase> databases;
        if (notification is { Cause: PolicyChangeCause.EnvironmentReclassified, Environment: { } environment })
        {
            databases = await FollowingTheirKindAsync(await sender.Send(new ListGovernedDatabasesInEnvironment(environment), cancellationToken), cancellationToken);
        }
        else if (notification.DatabaseId is not null)
        {
            databases = facts.Database is { IsRetired: false } database ? [database] : [];
        }
        else if (notification.EnvironmentKind is { } kind)
        {
            databases = await FollowingTheirKindAsync(await sender.Send(new ListGovernedDatabasesOfKind(kind), cancellationToken), cancellationToken);
        }
        else
        {
            databases = [];
        }

        if (databases.Count == 0)
        {
            return [];
        }

        DatabaseId[] ids = [.. databases.Select(database => database.Id)];
        var requesters = await db.Requests.AsNoTracking()
            .Where(request => ids.Contains(request.DatabaseId)
                && ((request.Status == RequestStatus.Pending && request.LapsesAt > now)
                    || (request.Status == RequestStatus.Approved && request.ClosedAs == null && request.GrantEnd > now)))
            .Select(request => request.Requester)
            .Distinct()
            .ToListAsync(cancellationToken);
        return [.. await OwnersAsync(databases, cancellationToken), .. await PeopleAsync(requesters, cancellationToken)];
    }

    /// <summary>The databases among <paramref name="candidates"/> without a policy of their own.</summary>
    private async Task<IReadOnlyList<RequestableDatabase>> FollowingTheirKindAsync(IReadOnlyList<RequestableDatabase> candidates, CancellationToken cancellationToken)
    {
        DatabaseId[] ids = [.. candidates.Select(database => database.Id)];
        var ownPolicies = await db.DatabasePolicies.AsNoTracking()
            .Where(policy => ids.Contains(policy.DatabaseId))
            .Select(policy => policy.DatabaseId)
            .ToListAsync(cancellationToken);
        return [.. candidates.Where(database => !ownPolicies.Contains(database.Id))];
    }

    /// <summary>The owners of <paramref name="databases"/>: the users they name, and the people seen lately in the groups they name.</summary>
    private async Task<IReadOnlyList<PersonSummary>> OwnersAsync(IReadOnlyList<RequestableDatabase> databases, CancellationToken cancellationToken)
    {
        UserId[] users = [.. databases.SelectMany(database => database.OwnerUsers).Distinct()];
        GroupName[] groups = [.. databases.SelectMany(database => database.OwnerGroups).Distinct()];
        var members = groups.Length == 0
            ? []
            : await sender.Send(new FindGroupMembers(groups, FindGroupMembers.DefaultWindow), cancellationToken);
        return [.. await PeopleAsync(users, cancellationToken), .. members];
    }

    private async Task<IReadOnlyList<PersonSummary>> PeopleAsync(IReadOnlyCollection<UserId> subjects, CancellationToken cancellationToken)
        => subjects.Count == 0 ? [] : await sender.Send(new FindPeople(subjects), cancellationToken);
}
