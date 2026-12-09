namespace Grant.Access.Features;

/// <summary>No database has the identifier, or the caller may not see it.</summary>
public sealed record DatabaseNotFound;

/// <summary>The caller neither owns the database nor administers the inventory.</summary>
public sealed record NotAnOwner;

/// <summary>The database is retired: it accepts no new request and no change of policy.</summary>
public sealed record DatabaseRetired;
