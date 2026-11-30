namespace Grant.SharedKernel.Auditing;

/// <summary>The actor of the current operation: the signed-in user, or <see cref="UserId.System"/>.</summary>
public interface ICurrentActor
{
    /// <summary>The actor's identifier.</summary>
    UserId Id { get; }
}

/// <summary>The actor of work that no user started: migrations, seeding, background jobs.</summary>
public sealed class SystemActor : ICurrentActor
{
    /// <inheritdoc />
    public UserId Id => UserId.System;
}
