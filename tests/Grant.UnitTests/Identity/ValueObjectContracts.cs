using AdCodicem.ValueObjects.Testing;
using Grant.Identity.Contracts;

namespace Grant.UnitTests.Identity;

public sealed class EmailAddressContract : ValueObjectContract<EmailAddress, string>
{
    protected override IEnumerable<string> AcceptedValues => ["alice@example.com", " Bob.Reader+grant@Example.co.uk ", "élodie@exemple.fr"];

    protected override IEnumerable<string> RejectedValues =>
        ["", "   ", "alice", "alice@example", "@example.com", "alice@@example.com", "al ice@example.com", "alice@exa\nmple.com", $"{new string('a', 245)}@example.com"];

    protected override bool DerivesRejectedValues => true;
}

public sealed class PersonNameContract : ValueObjectContract<PersonName, string>
{
    protected override IEnumerable<string> AcceptedValues => ["Alice Martin", "  Bob  ", "Élodie Lefèvre", "李小龍"];

    protected override IEnumerable<string> RejectedValues => ["", "   ", "Alice\nMartin", "tab\there", new string('x', 256)];

    protected override bool DerivesRejectedValues => true;
}
