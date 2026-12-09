using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace Grant.Access.Domain;

/// <summary>How many distinct owners, none of them the requester, approve a request: one or two.</summary>
[ValueObject<int>(Description = "How many distinct owners, none of them the requester, approve a request.")]
public readonly partial struct RequiredApprovals
    : IValueObjectMinimum<int>, IValueObjectMaximum<int>, IValueObjectExample<RequiredApprovals>
{
    /// <inheritdoc />
    public static int Minimum => 1;

    /// <inheritdoc />
    public static int Maximum => 2;

    /// <inheritdoc />
    public static RequiredApprovals Example => Create(1);
}
