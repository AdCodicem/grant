using System.Text.Json.Nodes;
using Grant.Audit.Domain;
using Grant.Audit.Persistence;
using Grant.SharedKernel.Auditing;
using Microsoft.EntityFrameworkCore;

namespace Grant.Audit.Features.ReadRecords;

/// <summary>Which records to read; every criterion left out matches every record.</summary>
/// <param name="From">The first instant, inclusive, at which the actions happened.</param>
/// <param name="To">The instant, exclusive, before which they happened.</param>
/// <param name="Actor">Who did them.</param>
/// <param name="Database">The database they concern, by its identifier.</param>
/// <param name="Action">Their name.</param>
/// <param name="Category">Their category.</param>
/// <param name="Outcome">How they ended.</param>
public sealed record AuditRecordFilter(
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    UserId? Actor = null,
    Guid? Database = null,
    string? Action = null,
    AuditCategory? Category = null,
    AuditOutcome? Outcome = null)
{
    /// <summary>The records <paramref name="reader"/> may see that match this filter.</summary>
    internal IQueryable<AuditRecord> Apply(AuditDbContext db, AuditReader reader)
    {
        var records = reader.ReadsAll ? db.Records : Visible(db, reader);
        if (From is { } from)
        {
            records = records.Where(record => record.OccurredAt >= from);
        }

        if (To is { } to)
        {
            records = records.Where(record => record.OccurredAt < to);
        }

        if (Actor is { } actor)
        {
            records = records.Where(record => record.Actor == actor);
        }

        if (Database is { } database)
        {
            var pattern = DatabasePattern(database.ToString());
            records = records.Where(record => EF.Functions.JsonContains(record.Targets, pattern));
        }

        if (Action is { Length: > 0 } action)
        {
            records = records.Where(record => record.Action == action);
        }

        if (Category is { } category)
        {
            records = records.Where(record => record.Category == category);
        }

        if (Outcome is { } outcome)
        {
            records = records.Where(record => record.Outcome == outcome);
        }

        return records.AsNoTracking();
    }

    // The reader's own actions, and those whose targets name a database they own.
    private static IQueryable<AuditRecord> Visible(AuditDbContext db, AuditReader reader)
    {
        var actor = reader.User.Value;
        string[] patterns = [.. reader.OwnedDatabases.Select(DatabasePattern)];
        return db.Records.FromSql(
            $"""SELECT * FROM audit.records WHERE "Actor" = {actor} OR "Targets" @> ANY (CAST({patterns} AS jsonb[]))""");
    }

    private static string DatabasePattern(string id)
        => new JsonArray(new JsonObject { ["type"] = AuditTarget.Database, ["id"] = id }).ToJsonString();
}
