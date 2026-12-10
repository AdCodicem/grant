using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Identity;
using Grant.SharedKernel.Messaging;

namespace Grant.Identity.Contracts;

/// <summary>A person signed in for the first time and joined the people directory.</summary>
/// <param name="Subject">Their subject.</param>
/// <param name="Name">Their display name, when the provider gave one.</param>
/// <param name="Email">Their email address, when the provider gave one.</param>
/// <param name="Groups">The groups their claims carried.</param>
[IntegrationEvent("identity.person.recorded")]
public sealed record PersonRecordedEvent(UserId Subject, PersonName? Name, EmailAddress? Email, IReadOnlyList<GroupName> Groups) : IntegrationEvent
{
    /// <inheritdoc />
    public override IReadOnlyList<AuditTarget> Targets => [new(AuditTarget.Person, Subject.Value)];
}

/// <summary>
/// A person's groups changed, as newer claims from their provider said: the groups decide which
/// databases they own and may approve requests for.
/// </summary>
/// <param name="Subject">Their subject.</param>
/// <param name="PreviousGroups">The groups before.</param>
/// <param name="Groups">The groups from now on.</param>
[IntegrationEvent("identity.person.groups-changed")]
public sealed record PersonGroupsChangedEvent(UserId Subject, IReadOnlyList<GroupName> PreviousGroups, IReadOnlyList<GroupName> Groups) : IntegrationEvent
{
    /// <inheritdoc />
    public override IReadOnlyList<AuditTarget> Targets => [new(AuditTarget.Person, Subject.Value)];
}
