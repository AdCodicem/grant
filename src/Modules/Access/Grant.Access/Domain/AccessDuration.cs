using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace Grant.Access.Domain;

/// <summary>
/// How long access lasts, or may last: whole minutes, from 15 minutes to 90 days, the longest grant
/// a data owner gave in the users research. Travels as a constant time span (<c>8:00:00</c>,
/// <c>7.00:00:00</c>).
/// </summary>
[ValueObject<TimeSpan>(Description = "How long access lasts: whole minutes, from 0:15:00 to 90.00:00:00.")]
public readonly partial struct AccessDuration
    : IValueObjectMinimum<TimeSpan>, IValueObjectMaximum<TimeSpan>, IValueObjectValidator<TimeSpan>, IValueObjectExample<AccessDuration>
{
    /// <inheritdoc />
    public static TimeSpan Minimum => TimeSpan.FromMinutes(15);

    /// <inheritdoc />
    public static TimeSpan Maximum => TimeSpan.FromDays(90);

    /// <inheritdoc />
    public static AccessDuration Example => Create(TimeSpan.FromHours(8));

    /// <inheritdoc />
    public static ValidationResult ValidateValue(in TimeSpan value)
        => value.Ticks % TimeSpan.TicksPerMinute == 0
            ? ValidationResult.Success
            : ValidationResult.InvalidFormat("A duration is a whole number of minutes.");
}
