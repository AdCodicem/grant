using Grant.Audit.Domain;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Identity;
using Grant.SharedKernel.Serialization;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Grant.Audit.Features.ReadRecords;

/// <summary>Maps <c>GET /audit/records</c>, <c>GET /audit/records/{sequence}</c> and <c>GET /audit/records/export</c>.</summary>
public static class ReadRecordsEndpoints
{
    /// <summary>The most records a page holds.</summary>
    public const int MaxLimit = 200;

    /// <summary>How many records a page holds unless asked.</summary>
    public const int DefaultLimit = 50;

    /// <summary>Maps the endpoints on <paramref name="group"/>.</summary>
    public static IEndpointRouteBuilder MapReadRecords(this IEndpointRouteBuilder group)
    {
        group.MapGet("/records", ListAsync)
            .WithName("ListAuditRecords")
            .WithSummary("Lists the audit records the caller may see, newest first")
            .WithDescription("Auditors and inventory administrators see every record; owners the records of their databases; everyone the records of their own actions. Paged by the sequence number: pass a page's nextCursor as before.");
        group.MapGet("/records/{sequence:long}", GetAsync)
            .WithName("GetAuditRecord")
            .WithSummary("Reads one audit record the caller may see");
        group.MapGet("/records/export", ExportAsync)
            .WithName("ExportAuditRecords")
            .WithSummary("Exports the audit records the caller may see, oldest first, as JSON Lines or CSV")
            .WithDescription("Takes the list's filters and format=jsonl (each record in its canonical form with its hash) or format=csv (RFC 4180).");
        return group;
    }

    private static async Task<Results<Ok<AuditRecordPage>, ValidationProblem>> ListAsync(
        [AsParameters] FilterParameters parameters,
        long? before,
        int? limit,
        ICurrentUser user,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var errors = parameters.Errors();
        if (limit is < 1 or > MaxLimit)
        {
            errors["limit"] = [$"Between 1 and {MaxLimit}."];
        }

        if (before is < 1)
        {
            errors["before"] = ["A sequence number, from 1."];
        }

        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        var reader = await AuditReader.OfAsync(user, sender, cancellationToken);
        return TypedResults.Ok(await sender.Send(new ListAuditRecords(reader, parameters.ToFilter(), before, limit ?? DefaultLimit), cancellationToken));
    }

    private static async Task<Results<Ok<AuditRecordResponse>, NotFound>> GetAsync(long sequence, ICurrentUser user, ISender sender, CancellationToken cancellationToken)
    {
        var reader = await AuditReader.OfAsync(user, sender, cancellationToken);
        return await sender.Send(new GetAuditRecord(reader, sequence), cancellationToken) is { } record
            ? TypedResults.Ok(record)
            : TypedResults.NotFound();
    }

    private static async Task<Results<PushStreamHttpResult, ValidationProblem>> ExportAsync(
        [AsParameters] FilterParameters parameters,
        string? format,
        ICurrentUser user,
        ISender sender,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var errors = parameters.Errors();
        AuditExportFormat? exportFormat = format switch
        {
            null or "jsonl" => AuditExportFormat.JsonLines,
            "csv" => AuditExportFormat.Csv,
            _ => null,
        };
        if (exportFormat is null)
        {
            errors["format"] = ["jsonl or csv."];
        }

        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        var reader = await AuditReader.OfAsync(user, sender, cancellationToken);
        var filter = parameters.ToFilter();
        var chosen = exportFormat!.Value;
        var name = $"audit-records-{clock.GetUtcNow():yyyyMMdd'T'HHmmss'Z'}.{AuditExportWriter.Extension(chosen)}";
        return TypedResults.Stream(
            stream => AuditExportWriter.WriteAsync(sender.CreateStream(new ExportAuditRecords(reader, filter), cancellationToken), chosen, stream, cancellationToken),
            AuditExportWriter.ContentType(chosen),
            name);
    }

    /// <summary>The filters of the list and the export, as the query string gives them.</summary>
    /// <param name="From">The first instant, inclusive.</param>
    /// <param name="To">The last instant, exclusive.</param>
    /// <param name="Actor">Who did the actions.</param>
    /// <param name="Database">The database they concern.</param>
    /// <param name="Action">Their name.</param>
    /// <param name="Category">Their category's wire name.</param>
    /// <param name="Outcome">Their outcome's wire name.</param>
    public sealed record FilterParameters(
        DateTimeOffset? From,
        DateTimeOffset? To,
        string? Actor,
        Guid? Database,
        string? Action,
        string? Category,
        string? Outcome)
    {
        internal Dictionary<string, string[]> Errors()
        {
            var errors = new Dictionary<string, string[]>();
            if (Actor is not null && !UserId.TryCreate(Actor, out _))
            {
                errors["actor"] = ["Not a user's subject."];
            }

            if (Category is not null && !WireNames.TryParse<AuditCategory>(Category, out _))
            {
                errors["category"] = ["change, security, privileged or read."];
            }

            if (Outcome is not null && !WireNames.TryParse<AuditOutcome>(Outcome, out _))
            {
                errors["outcome"] = ["succeeded, failed or refused."];
            }

            if (Action?.Length > AuditRecord.ActionMaxLength)
            {
                errors["action"] = [$"At most {AuditRecord.ActionMaxLength} characters."];
            }

            if (From is { } from && To is { } to && to <= from)
            {
                errors["to"] = ["After from."];
            }

            return errors;
        }

        internal AuditRecordFilter ToFilter() => new(
            From,
            To,
            Actor is not null && UserId.TryCreate(Actor, out var actor) ? actor : null,
            Database,
            Action,
            WireNames.TryParse<AuditCategory>(Category, out var category) ? category : null,
            WireNames.TryParse<AuditOutcome>(Outcome, out var outcome) ? outcome : null);
    }
}
