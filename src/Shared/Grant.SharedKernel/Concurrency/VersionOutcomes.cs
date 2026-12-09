namespace Grant.SharedKernel.Concurrency;

// What a handler of a versioned change reports when the change cannot go on. It checks after what
// would refuse the change anyway (an unknown or retired resource), as HTTP evaluates preconditions
// last, then treats a race lost at save as a stale version:
//
//     if (command.Version is not { } expected) return new VersionRequired();
//     if (expected != db.VersionOf(entity)) return new VersionStale();
//     entity.Change(...);
//     return await db.TrySaveAsync(cancellationToken) ? new Changed(db.VersionOf(entity)) : new VersionStale();

/// <summary>
/// The change named no version of the resource it changes: the client reads the resource, then
/// sends the version it read. Answered <c>428 Precondition Required</c>.
/// </summary>
public sealed record VersionRequired;

/// <summary>
/// The version the change was made from is no longer the resource's: someone else changed it since,
/// or at the same moment. Nothing was changed; answered <c>412 Precondition Failed</c>.
/// </summary>
public sealed record VersionStale;
