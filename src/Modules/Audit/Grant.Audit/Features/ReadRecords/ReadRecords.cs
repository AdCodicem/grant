using System.Runtime.CompilerServices;
using Grant.Audit.Domain;
using Grant.Audit.Persistence;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Grant.Audit.Features.ReadRecords;

/// <summary>Lists the records <paramref name="Reader"/> may see that match <paramref name="Filter"/>, newest first.</summary>
/// <param name="Reader">Who reads.</param>
/// <param name="Filter">Which records.</param>
/// <param name="Before">The sequence number to read before, exclusive: the previous page's cursor.</param>
/// <param name="Limit">How many records at most.</param>
public sealed record ListAuditRecords(AuditReader Reader, AuditRecordFilter Filter, long? Before, int Limit) : IQuery<AuditRecordPage>;

/// <summary>Reads one record, if <paramref name="Reader"/> may see it.</summary>
/// <param name="Reader">Who reads.</param>
/// <param name="Sequence">The record's sequence number.</param>
public sealed record GetAuditRecord(AuditReader Reader, long Sequence) : IQuery<AuditRecordResponse?>;

/// <summary>Streams the records <paramref name="Reader"/> may see that match <paramref name="Filter"/>, oldest first.</summary>
/// <param name="Reader">Who reads.</param>
/// <param name="Filter">Which records.</param>
public sealed record ExportAuditRecords(AuditReader Reader, AuditRecordFilter Filter) : IStreamQuery<AuditRecord>;

/// <summary>Handles <see cref="ListAuditRecords"/>.</summary>
public sealed class ListAuditRecordsHandler(AuditDbContext db) : IQueryHandler<ListAuditRecords, AuditRecordPage>
{
    /// <inheritdoc />
    public async ValueTask<AuditRecordPage> Handle(ListAuditRecords query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var records = query.Filter.Apply(db, query.Reader);
        if (query.Before is { } before)
        {
            records = records.Where(record => record.Sequence < before);
        }

        var page = await records
            .OrderByDescending(record => record.Sequence)
            .Take(query.Limit + 1)
            .ToListAsync(cancellationToken);
        var more = page.Count > query.Limit;
        var items = page.Take(query.Limit).Select(AuditRecordResponse.From).ToList();
        return new AuditRecordPage(items, more ? items[^1].Sequence : null);
    }
}

/// <summary>Handles <see cref="GetAuditRecord"/>.</summary>
public sealed class GetAuditRecordHandler(AuditDbContext db) : IQueryHandler<GetAuditRecord, AuditRecordResponse?>
{
    /// <inheritdoc />
    public async ValueTask<AuditRecordResponse?> Handle(GetAuditRecord query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var record = await new AuditRecordFilter().Apply(db, query.Reader)
            .Where(record => record.Sequence == query.Sequence)
            .FirstOrDefaultAsync(cancellationToken);
        return record is null ? null : AuditRecordResponse.From(record);
    }
}

/// <summary>Handles <see cref="ExportAuditRecords"/>.</summary>
public sealed class ExportAuditRecordsHandler(AuditDbContext db) : IStreamQueryHandler<ExportAuditRecords, AuditRecord>
{
    /// <inheritdoc />
    public async IAsyncEnumerable<AuditRecord> Handle(ExportAuditRecords query, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var records = query.Filter.Apply(db, query.Reader).OrderBy(record => record.Sequence).AsAsyncEnumerable();
        await foreach (var record in records.WithCancellation(cancellationToken))
        {
            yield return record;
        }
    }
}
