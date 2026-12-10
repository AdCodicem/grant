using System.Text.Json;
using System.Text.Json.Nodes;
using Grant.Audit.Domain;
using Grant.Audit.Features.Chain;
using Grant.SharedKernel.Messaging;

namespace Grant.Audit.Features.RecordEvents;

/// <summary>
/// Records every integration event any module publishes: its name is the action, its own fields
/// the details. A second delivery of an event is recorded once.
/// </summary>
internal sealed class RecordIntegrationEvents(AuditChain chain, IntegrationEventTypes types) : IIntegrationEventSubscriber<IntegrationEvent>
{
    /// <summary>The members every event has, kept in the record's own columns rather than its details.</summary>
    private static readonly string[] CommonMembers = ["id", "actor", "occurredAt", "source", "category", "outcome", "reason", "targets"];

    public async ValueTask HandleAsync(IntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        var details = JsonSerializer.SerializeToNode(integrationEvent, integrationEvent.GetType(), IntegrationEventTypes.SerializerOptions)!.AsObject();
        foreach (var member in CommonMembers)
        {
            details.Remove(member);
        }

        await chain.AppendAsync(
            new AuditDraft(
                integrationEvent.Id,
                integrationEvent.OccurredAt,
                integrationEvent.Actor,
                types.NameOf(integrationEvent.GetType()),
                integrationEvent.Category,
                integrationEvent.Outcome)
            {
                Targets = integrationEvent.Targets,
                Reason = integrationEvent.Reason,
                Details = details.Count == 0 ? null : details,
                ClientAddress = integrationEvent.Source?.ClientAddress,
                UserAgent = integrationEvent.Source?.UserAgent,
                TraceId = integrationEvent.Source?.TraceId,
            },
            cancellationToken);
    }
}
