namespace Grant.Inventory.Features;

/// <summary>No database has the identifier given.</summary>
public sealed record DatabaseNotFound;

/// <summary>The database is retired: it accepts no change.</summary>
public sealed record DatabaseRetired;

/// <summary>Someone else changed the database between its read and this change.</summary>
public sealed record DatabaseChangedConcurrently;
