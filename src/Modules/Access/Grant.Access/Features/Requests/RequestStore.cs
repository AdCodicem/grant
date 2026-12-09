using Grant.Access.Domain;
using Grant.Access.Persistence;
using Grant.Inventory.Contracts;
using Grant.SharedKernel.Concurrency;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Grant.Access.Features.Requests;

/// <summary>Reads requests with their history, and describes them with what Inventory says of their databases.</summary>
internal static class RequestStore
{
    public static IQueryable<AccessRequest> WithHistory(this AccessDbContext db) => db.Requests.Include(request => request.History);

    public static Task<AccessRequest?> FindRequestAsync(this AccessDbContext db, AccessRequestId id, CancellationToken cancellationToken)
        => db.WithHistory().FirstOrDefaultAsync(request => request.Id == id, cancellationToken);

    /// <summary>Describes tracked <paramref name="requests"/> as <paramref name="caller"/> sees them at <paramref name="now"/>.</summary>
    public static async Task<IReadOnlyList<RequestResponse>> DescribeAsync(
        this ISender sender,
        AccessDbContext db,
        IReadOnlyList<AccessRequest> requests,
        Caller caller,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (requests.Count == 0)
        {
            return [];
        }

        var databases = (await sender.Send(new ListRequestableDatabases([.. requests.Select(request => request.DatabaseId).Distinct()]), cancellationToken))
            .ToDictionary(database => database.Id);
        return [.. requests.Select(request => RequestResponse.From(request, databases[request.DatabaseId], caller, now, db.VersionOf(request)))];
    }
}
