using AdCodicem.ValueObjects.Testing;
using Grant.SharedKernel.Concurrency;

namespace Grant.UnitTests.SharedKernel;

public sealed class ResourceVersionContract : ValueObjectContract<ResourceVersion, string>
{
    protected override IEnumerable<string> AcceptedValues => ["0", "3", "1234", "4294967295"];

    protected override IEnumerable<string> RejectedValues => ["", "-1", "007", "12a", " 12", "1.5", "4294967296", "9999999999", "12345678901"];

    protected override bool DerivesRejectedValues => true;
}

public sealed class ResourceVersionTests
{
    [Theory]
    [InlineData(0u, "0")]
    [InlineData(731u, "731")]
    [InlineData(uint.MaxValue, "4294967295")]
    public void FromRowVersion_should_write_the_row_version_in_decimal(uint rowVersion, string expected)
    {
        var version = ResourceVersion.FromRowVersion(rowVersion);

        version.Value.Should().Be(expected);
        version.RowVersion.Should().Be(rowVersion);
    }
}

public sealed class ConditionalRequestsTests
{
    [Theory]
    [InlineData("\"731\"")]
    [InlineData(" \"731\" ")]
    public void ParseIfMatch_should_read_one_strong_entity_tag(string ifMatch)
    {
        ConditionalRequests.ParseIfMatch(ifMatch).Should().Be(ResourceVersion.FromRowVersion(731));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("*")]
    [InlineData("731")]
    [InlineData("W/\"731\"")]
    [InlineData("\"731\", \"732\"")]
    [InlineData("\"\"")]
    [InlineData("\"")]
    [InlineData("\"abc\"")]
    [InlineData("\"0731\"")]
    public void ParseIfMatch_should_return_null_when_the_header_names_no_single_version(string? ifMatch)
    {
        ConditionalRequests.ParseIfMatch(ifMatch).Should().BeNull();
    }

    [Fact]
    public void EntityTag_should_quote_the_version()
    {
        ConditionalRequests.EntityTag(ResourceVersion.FromRowVersion(731)).Should().Be("\"731\"");
    }
}
