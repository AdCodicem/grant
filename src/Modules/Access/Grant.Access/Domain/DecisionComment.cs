using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace Grant.Access.Domain;

/// <summary>What an approver or a revoker says: free text, trimmed. A refusal and a revocation need one.</summary>
[ValueObject<string>(MaxLength = 1000, Description = "What the person who decides says.")]
public readonly partial struct DecisionComment : IValueObjectNormalizer<string>, IValueObjectExample<DecisionComment>
{
    /// <inheritdoc />
    public static DecisionComment Example => Create("Read access is enough for this ticket.");

    /// <inheritdoc />
    public static string NormalizeValue(string value) => value.Trim();
}
