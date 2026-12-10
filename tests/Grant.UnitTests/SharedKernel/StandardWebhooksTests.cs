using Grant.SharedKernel.Webhooks;

namespace Grant.UnitTests.SharedKernel;

public sealed class StandardWebhooksTests
{
    [Fact]
    public void Sign_should_match_the_example_of_the_Standard_Webhooks_specification()
    {
        // The specification's published test vector: a public example, not a secret of any system.
        StandardWebhooks.TryReadSecret("whsec_MfKQ9r8GKYqrTwjUPD8ILPZIo2LaLaSw", out var key).Should().BeTrue(); // gitleaks:allow

        var signature = StandardWebhooks.Sign(key, "msg_p5jXN8AQM9LWM0D4loKWxJek", 1614265330, """{"test": 2432232314}"""); // gitleaks:allow

        signature.Should().Be("v1,g0hM9SsE+OTPJTGt/tmIKtSyZlE3uFJELVlNIOLJ1OE=");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("MfKQ9r8GKYqrTwjUPD8ILPZIo2LaLaSw")]
    [InlineData("whsec_not base64!")]
    [InlineData("whsec_c2hvcnQ=")]
    public void TryReadSecret_should_refuse_a_secret_that_is_not_a_prefixed_base64_key_of_24_to_64_bytes(string? secret)
        => StandardWebhooks.TryReadSecret(secret, out _).Should().BeFalse();

    [Fact]
    public void TryReadSecret_should_accept_64_bytes_and_refuse_65()
    {
        StandardWebhooks.TryReadSecret("whsec_" + Convert.ToBase64String(new byte[64]), out var key).Should().BeTrue();
        key.Should().HaveCount(64);
        StandardWebhooks.TryReadSecret("whsec_" + Convert.ToBase64String(new byte[65]), out _).Should().BeFalse();
    }
}
