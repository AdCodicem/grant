namespace Grant.Host.Authentication;

/// <summary>
/// How long a session lasts and how closely it follows the provider (section
/// <c>Authentication:Session</c>).
/// </summary>
internal sealed class SessionSettings
{
    public const string Section = "Authentication:Session";

    /// <summary>
    /// How often the session is refreshed at the provider, with its refresh token, and its roles
    /// and groups replaced: a role or group removed at the provider stops counting within this
    /// interval. Five minutes by default.
    /// </summary>
    public TimeSpan RefreshInterval { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>The longest a session lasts from its sign-in, however active: 12 hours by default.</summary>
    public TimeSpan Lifetime { get; set; } = TimeSpan.FromHours(12);

    /// <summary>Whether the values make sense together: both positive, the interval within the lifetime.</summary>
    public bool IsValid => RefreshInterval > TimeSpan.Zero && Lifetime > TimeSpan.Zero && RefreshInterval <= Lifetime;
}
