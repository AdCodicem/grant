using System.Text.Json.Serialization;
using Grant.Identity.Contracts;

namespace Grant.Access.Domain;

/// <summary>How a delivery reaches its recipient.</summary>
public enum NotificationChannel
{
    /// <summary>A Standard Webhooks message to the operator's endpoint.</summary>
    [JsonStringEnumMemberName("webhook")]
    Webhook = 1,

    /// <summary>An email to one person, through the organization's SMTP server.</summary>
    [JsonStringEnumMemberName("email")]
    Email = 2,
}

/// <summary>
/// One message of a notification to send: the webhook message, or the email to one person. Its
/// content is composed once, so that every attempt sends the same message. Sent at least once:
/// an attempt that fails is retried later, further apart each time, until it gives up.
/// </summary>
public sealed class Delivery
{
    /// <summary>The longest wait between two attempts.</summary>
    public static readonly TimeSpan LongestBackoff = TimeSpan.FromHours(4);

    private const int ErrorLength = 1000;

    /// <summary>The wait before the first retry; each next one waits four times longer, up to <see cref="LongestBackoff"/>.</summary>
    private static readonly TimeSpan FirstBackoff = TimeSpan.FromSeconds(30);

    /// <summary>For EF Core.</summary>
    private Delivery()
    {
    }

    private Delivery(Guid notificationId, NotificationChannel channel, EmailAddress? recipient, string? subject, string body, DateTimeOffset now)
    {
        Id = Guid.CreateVersion7(now);
        NotificationId = notificationId;
        Channel = channel;
        Recipient = recipient;
        Subject = subject;
        Body = body;
        NextAttemptAt = now;
    }

    /// <summary>The delivery's identifier.</summary>
    public Guid Id { get; private set; }

    /// <summary>The notification it delivers.</summary>
    public Guid NotificationId { get; private set; }

    /// <summary>How it reaches its recipient.</summary>
    public NotificationChannel Channel { get; private set; }

    /// <summary>The email's recipient; <see langword="null"/> for the webhook message.</summary>
    public EmailAddress? Recipient { get; private set; }

    /// <summary>The email's subject; <see langword="null"/> for the webhook message.</summary>
    public string? Subject { get; private set; }

    /// <summary>The email's text, or the webhook message's JSON body.</summary>
    public string Body { get; private set; } = string.Empty;

    /// <summary>How many attempts were made.</summary>
    public int Attempts { get; private set; }

    /// <summary>When the next attempt is due.</summary>
    public DateTimeOffset NextAttemptAt { get; private set; }

    /// <summary>Until when a dispatcher holds it for an attempt; no other takes it before.</summary>
    public DateTimeOffset? LeaseUntil { get; private set; }

    /// <summary>When it was sent; <see langword="null"/> until then.</summary>
    public DateTimeOffset? SentAt { get; private set; }

    /// <summary>When the dispatcher gave up after its last attempt; <see langword="null"/> otherwise.</summary>
    public DateTimeOffset? AbandonedAt { get; private set; }

    /// <summary>Why the last attempt failed, without the message itself.</summary>
    public string? LastError { get; private set; }

    /// <summary>Whether it is still to be sent.</summary>
    public bool IsPending => SentAt is null && AbandonedAt is null;

    /// <summary>The webhook message of a notification.</summary>
    public static Delivery Webhook(Guid notificationId, string body, DateTimeOffset now)
        => new(notificationId, NotificationChannel.Webhook, recipient: null, subject: null, body, now);

    /// <summary>The email of a notification to one person.</summary>
    public static Delivery Email(Guid notificationId, EmailAddress recipient, string subject, string body, DateTimeOffset now)
        => new(notificationId, NotificationChannel.Email, recipient, subject, body, now);

    /// <summary>Whether it is pending and due, and no dispatcher holds it at <paramref name="now"/>.</summary>
    public bool IsDueAt(DateTimeOffset now) => IsPending && NextAttemptAt <= now && (LeaseUntil is null || LeaseUntil <= now);

    /// <summary>Holds it for an attempt until <paramref name="until"/>; <see langword="false"/> when it is not due.</summary>
    public bool TryLease(DateTimeOffset now, DateTimeOffset until)
    {
        if (!IsDueAt(now))
        {
            return false;
        }

        LeaseUntil = until;
        return true;
    }

    /// <summary>Records the attempt that sent it.</summary>
    public void Succeed(DateTimeOffset now)
    {
        Attempts++;
        SentAt = now;
        LeaseUntil = null;
        LastError = null;
    }

    /// <summary>
    /// Records an attempt that failed with <paramref name="error"/>: the next one is due after a
    /// longer wait, or none after <paramref name="maxAttempts"/> attempts.
    /// </summary>
    public void Fail(DateTimeOffset now, string error, int maxAttempts)
    {
        ArgumentNullException.ThrowIfNull(error);
        Attempts++;
        LeaseUntil = null;
        LastError = error.Length <= ErrorLength ? error : error[..ErrorLength];
        if (Attempts >= maxAttempts)
        {
            AbandonedAt = now;
            return;
        }

        NextAttemptAt = now + BackoffAfter(Attempts);
    }

    /// <summary>The wait after the <paramref name="attempts"/>th failed attempt: 30 seconds, then four times longer each time, up to 4 hours.</summary>
    public static TimeSpan BackoffAfter(int attempts)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(attempts, 1);
        var backoff = FirstBackoff;
        for (var attempt = 1; attempt < attempts && backoff < LongestBackoff; attempt++)
        {
            backoff *= 4;
        }

        return backoff < LongestBackoff ? backoff : LongestBackoff;
    }
}
