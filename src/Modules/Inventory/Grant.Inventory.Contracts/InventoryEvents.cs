using System.Text.Json.Serialization;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Identity;
using Grant.SharedKernel.Messaging;
using Grant.SharedKernel.Networking;
using Grant.SharedKernel.Secrets;

namespace Grant.Inventory.Contracts;

/// <summary>A value before and after a change.</summary>
/// <typeparam name="T">The value's type.</typeparam>
/// <param name="Previous">The value before the change.</param>
/// <param name="Current">The value after it.</param>
public sealed record ValueChange<T>(T Previous, T Current);

/// <summary>An environment was defined.</summary>
/// <param name="Name">The environment's slug.</param>
/// <param name="Kind">Its kind.</param>
[IntegrationEvent("inventory.environment.defined")]
public sealed record EnvironmentDefinedEvent(string Name, EnvironmentKind Kind) : IntegrationEvent
{
    /// <inheritdoc />
    public override IReadOnlyList<AuditTarget> Targets => [new(AuditTarget.Environment, Name)];
}

/// <summary>
/// An environment changed kind: every database in it changed kind at once, and with it the
/// default approval policy that applies to them.
/// </summary>
/// <param name="Name">The environment's slug.</param>
/// <param name="PreviousKind">Its kind before.</param>
/// <param name="Kind">Its kind from now on.</param>
[IntegrationEvent("inventory.environment.reclassified")]
public sealed record EnvironmentReclassifiedEvent(string Name, EnvironmentKind PreviousKind, EnvironmentKind Kind) : IntegrationEvent
{
    /// <inheritdoc />
    public override IReadOnlyList<AuditTarget> Targets => [new(AuditTarget.Environment, Name)];
}

/// <summary>A database was registered in the inventory. It holds the secret's name, never a credential.</summary>
/// <param name="DatabaseId">The database's identifier.</param>
/// <param name="Name">Its display name.</param>
/// <param name="Engine">The engine that runs it.</param>
/// <param name="Environment">The environment it belongs to.</param>
/// <param name="EnvironmentKind">That environment's kind.</param>
/// <param name="Hosting">Who runs the server.</param>
/// <param name="Host">The server's DNS name or IP address.</param>
/// <param name="Port">The server's port.</param>
/// <param name="Catalog">The database's name on its server.</param>
/// <param name="ConnectionSecret">The name of the secret that holds Grant's credential, if set.</param>
/// <param name="OwnerUsers">The users who own it.</param>
/// <param name="OwnerGroups">The groups who own it.</param>
/// <param name="Profiles">The profiles it offers.</param>
[IntegrationEvent("inventory.database.registered")]
public sealed record DatabaseRegisteredEvent(
    DatabaseId DatabaseId,
    string Name,
    DatabaseEngine Engine,
    string Environment,
    EnvironmentKind EnvironmentKind,
    DatabaseHosting Hosting,
    HostName Host,
    PortNumber Port,
    string Catalog,
    SecretName? ConnectionSecret,
    IReadOnlyList<UserId> OwnerUsers,
    IReadOnlyList<GroupName> OwnerGroups,
    IReadOnlyList<AccessProfile> Profiles) : IntegrationEvent
{
    /// <inheritdoc />
    public override IReadOnlyList<AuditTarget> Targets
        => [new(AuditTarget.Database, DatabaseId.ToString()), new(AuditTarget.Environment, Environment)];
}

/// <summary>
/// A database's attributes changed: only the fields that changed are present, each with its
/// previous and current value; the environment is always present, and the previous one when the
/// database moved, which also publishes <see cref="DatabaseMovedEvent"/>.
/// </summary>
[IntegrationEvent("inventory.database.edited")]
public sealed record DatabaseEditedEvent : IntegrationEvent
{
    /// <summary>The database's identifier.</summary>
    public required DatabaseId DatabaseId { get; init; }

    /// <summary>The environment the database belongs to after the change.</summary>
    public required string Environment { get; init; }

    /// <summary>The environment the database belonged to before the change, if it moved.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PreviousEnvironment { get; init; }

    /// <summary>The display name, if it changed.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ValueChange<string>? Name { get; init; }

    /// <summary>Who runs the server, if it changed.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ValueChange<DatabaseHosting>? Hosting { get; init; }

    /// <summary>The server's host, if it changed.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ValueChange<HostName>? Host { get; init; }

    /// <summary>The server's port, if it changed.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ValueChange<PortNumber>? Port { get; init; }

    /// <summary>The database's name on its server, if it changed.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ValueChange<string>? Catalog { get; init; }

    /// <summary>The name of the secret that holds Grant's credential, if it changed; never a credential.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ValueChange<SecretName?>? ConnectionSecret { get; init; }

    /// <inheritdoc />
    public override IReadOnlyList<AuditTarget> Targets
        => PreviousEnvironment is null
            ? [new(AuditTarget.Database, DatabaseId.ToString()), new(AuditTarget.Environment, Environment)]
            : [new(AuditTarget.Database, DatabaseId.ToString()), new(AuditTarget.Environment, PreviousEnvironment), new(AuditTarget.Environment, Environment)];
}

/// <summary>
/// A database moved to another environment, and so maybe to another kind and default approval
/// policy. Published with <see cref="DatabaseEditedEvent"/>.
/// </summary>
/// <param name="DatabaseId">The database's identifier.</param>
/// <param name="PreviousEnvironment">The environment it left.</param>
/// <param name="PreviousKind">That environment's kind.</param>
/// <param name="Environment">The environment it belongs to from now on.</param>
/// <param name="Kind">That environment's kind.</param>
[IntegrationEvent("inventory.database.moved")]
public sealed record DatabaseMovedEvent(
    DatabaseId DatabaseId,
    string PreviousEnvironment,
    EnvironmentKind PreviousKind,
    string Environment,
    EnvironmentKind Kind) : IntegrationEvent
{
    /// <summary>Whether the move changed the database's kind.</summary>
    [JsonIgnore]
    public bool KindChanged => PreviousKind != Kind;

    /// <inheritdoc />
    public override IReadOnlyList<AuditTarget> Targets
        => [new(AuditTarget.Database, DatabaseId.ToString()), new(AuditTarget.Environment, PreviousEnvironment), new(AuditTarget.Environment, Environment)];
}

/// <summary>A database's owners were replaced.</summary>
/// <param name="DatabaseId">The database's identifier.</param>
/// <param name="Environment">The environment it belongs to.</param>
/// <param name="PreviousOwnerUsers">The users who owned it before.</param>
/// <param name="PreviousOwnerGroups">The groups who owned it before.</param>
/// <param name="OwnerUsers">The users who own it from now on.</param>
/// <param name="OwnerGroups">The groups who own it from now on.</param>
[IntegrationEvent("inventory.database.owners-changed")]
public sealed record DatabaseOwnersChangedEvent(
    DatabaseId DatabaseId,
    string Environment,
    IReadOnlyList<UserId> PreviousOwnerUsers,
    IReadOnlyList<GroupName> PreviousOwnerGroups,
    IReadOnlyList<UserId> OwnerUsers,
    IReadOnlyList<GroupName> OwnerGroups) : IntegrationEvent
{
    /// <inheritdoc />
    public override IReadOnlyList<AuditTarget> Targets
        => [new(AuditTarget.Database, DatabaseId.ToString()), new(AuditTarget.Environment, Environment)];
}

/// <summary>The access profiles a database offers were replaced.</summary>
/// <param name="DatabaseId">The database's identifier.</param>
/// <param name="Environment">The environment it belongs to.</param>
/// <param name="PreviousProfiles">The profiles it offered before.</param>
/// <param name="Profiles">The profiles it offers from now on.</param>
[IntegrationEvent("inventory.database.profiles-changed")]
public sealed record DatabaseProfilesChangedEvent(
    DatabaseId DatabaseId,
    string Environment,
    IReadOnlyList<AccessProfile> PreviousProfiles,
    IReadOnlyList<AccessProfile> Profiles) : IntegrationEvent
{
    /// <inheritdoc />
    public override IReadOnlyList<AuditTarget> Targets
        => [new(AuditTarget.Database, DatabaseId.ToString()), new(AuditTarget.Environment, Environment)];
}

/// <summary>A database was retired: it accepts no change and no new request any more.</summary>
/// <param name="DatabaseId">The database's identifier.</param>
/// <param name="Name">Its display name.</param>
/// <param name="Environment">The environment it belonged to.</param>
[IntegrationEvent("inventory.database.retired")]
public sealed record DatabaseRetiredEvent(DatabaseId DatabaseId, string Name, string Environment) : IntegrationEvent
{
    /// <inheritdoc />
    public override IReadOnlyList<AuditTarget> Targets
        => [new(AuditTarget.Database, DatabaseId.ToString()), new(AuditTarget.Environment, Environment)];
}

/// <summary>
/// Grant checked its connection to a database's server with its privileged credential: a
/// privileged use, succeeded or failed. It holds the secret's name, never the credential nor the
/// server's error.
/// </summary>
/// <param name="DatabaseId">The database's identifier.</param>
/// <param name="Engine">The engine Grant expected.</param>
/// <param name="Host">The server's DNS name or IP address.</param>
/// <param name="Port">The server's port.</param>
/// <param name="Catalog">The database's name on its server.</param>
/// <param name="ConnectionSecret">The name of the secret the check used, if the database names one.</param>
/// <param name="Result">What the check found: <c>succeeded</c>, or the kind of failure.</param>
/// <param name="ServerVersion">The engine's version, when Grant signed in.</param>
[IntegrationEvent("inventory.database.connection-checked")]
public sealed record DatabaseConnectionCheckedEvent(
    DatabaseId DatabaseId,
    DatabaseEngine Engine,
    HostName Host,
    PortNumber Port,
    string Catalog,
    SecretName? ConnectionSecret,
    ConnectionCheckOutcome Result,
    string? ServerVersion) : IntegrationEvent
{
    /// <inheritdoc />
    public override AuditCategory Category => AuditCategory.Privileged;

    /// <inheritdoc />
    public override AuditOutcome Outcome => Result == ConnectionCheckOutcome.Succeeded ? AuditOutcome.Succeeded : AuditOutcome.Failed;

    /// <inheritdoc />
    public override IReadOnlyList<AuditTarget> Targets => [new(AuditTarget.Database, DatabaseId.ToString())];
}
