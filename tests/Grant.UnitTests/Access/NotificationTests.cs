using System.Text;
using Grant.Access.Domain;
using Grant.Access.Features.Notifications;
using Grant.Identity.Contracts;
using Grant.Inventory.Contracts;
using Grant.SharedKernel.Auditing;

namespace Grant.UnitTests.Access;

public sealed class NotificationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly UserId Requester = UserId.Create("bob");
    private static readonly UserId Carol = UserId.Create("carol");
    private static readonly UserId Erin = UserId.Create("erin");

    private static AccessDuration Hours(int hours) => AccessDuration.Create(TimeSpan.FromHours(hours));

    private static AccessRequest Submit(int approvals = 1, AutoApproval? autoApproval = null)
        => AccessRequest.Submit(
            AccessRequestId.New(Now),
            DatabaseId.New(Now),
            Requester,
            AccessProfile.Read,
            Hours(4),
            RequestReason.Create("Investigate INC-4211"),
            null,
            ApprovalPolicy.Create(RequiredApprovals.Create(approvals), Hours(8), autoApproval),
            PolicySource.EnvironmentKind,
            Now,
            TimeSpan.FromHours(24));

    private static IEnumerable<Notification> NotificationsOf(AccessRequest request, int from = 0)
        => request.History.Skip(from).Select(step => Notification.Of(request, step)).OfType<Notification>();

    [Fact]
    public void Of_should_announce_a_submission_with_its_event_identifier_when_the_request_waits_for_approval()
    {
        var request = Submit();

        var notification = NotificationsOf(request).Should().ContainSingle().Subject;

        notification.Type.Should().Be(NotificationType.RequestSubmitted);
        notification.Id.Should().Be(request.History[0].Id);
        notification.RequestId.Should().Be(request.Id);
        notification.DatabaseId.Should().Be(request.DatabaseId);
        notification.Actor.Should().Be(Requester);
        notification.OccurredAt.Should().Be(Now);
        notification.Policy.Should().BeNull();
    }

    [Fact]
    public void Of_should_announce_only_the_approval_when_the_policy_approves_the_request_at_once()
    {
        var request = Submit(autoApproval: new AutoApproval(AccessProfile.Read, Hours(8)));

        var notification = NotificationsOf(request).Should().ContainSingle().Subject;

        notification.Type.Should().Be(NotificationType.RequestApproved);
        notification.Actor.Should().BeNull();
    }

    [Fact]
    public void Of_should_announce_nothing_when_an_approval_leaves_the_request_waiting_for_another()
    {
        var request = Submit(approvals: 2);

        request.Approve(Carol, comment: null, Now);
        var afterFirst = NotificationsOf(request, from: 1).ToList();
        request.Approve(Erin, DecisionComment.Create("Fine."), Now);
        var afterSecond = NotificationsOf(request, from: 2).ToList();

        afterFirst.Should().BeEmpty();
        var approved = afterSecond.Should().ContainSingle().Subject;
        approved.Type.Should().Be(NotificationType.RequestApproved);
        approved.Actor.Should().Be(Erin);
        approved.Comment.Should().Be(DecisionComment.Create("Fine."));
    }

    [Fact]
    public void Of_should_announce_the_end_of_a_grant_with_who_ended_it_and_why()
    {
        var request = Submit();
        request.Approve(Carol, comment: null, Now);

        request.Revoke(Erin, DecisionComment.Create("Left the team."), Now.AddHours(1));
        var notification = NotificationsOf(request, from: 2).Should().ContainSingle().Subject;

        notification.Type.Should().Be(NotificationType.GrantRevoked);
        notification.Actor.Should().Be(Erin);
        notification.Comment.Should().Be(DecisionComment.Create("Left the team."));
        notification.OccurredAt.Should().Be(Now.AddHours(1));
    }

    [Fact]
    public void KindPolicyChanged_should_keep_the_policy_as_it_was_set()
    {
        var policy = ApprovalPolicy.Create(RequiredApprovals.Create(2), Hours(8), new AutoApproval(AccessProfile.Read, Hours(1)));

        var notification = Notification.KindPolicyChanged(EnvironmentKind.Production, policy, Carol, Now);

        notification.Type.Should().Be(NotificationType.PolicyChanged);
        notification.EnvironmentKind.Should().Be(EnvironmentKind.Production);
        notification.DatabaseId.Should().BeNull();
        notification.Policy.Should().Be(policy);
        notification.Actor.Should().Be(Carol);
    }

    [Fact]
    public void DatabasePolicyChanged_should_keep_no_policy_when_the_database_follows_its_kind_again()
    {
        var databaseId = DatabaseId.New(Now);

        var notification = Notification.DatabasePolicyChanged(databaseId, policy: null, Carol, Now);

        notification.DatabaseId.Should().Be(databaseId);
        notification.EnvironmentKind.Should().BeNull();
        notification.Policy.Should().BeNull();
        notification.Cause.Should().Be(PolicyChangeCause.Policy);
    }

    [Fact]
    public void EnvironmentReclassified_should_keep_the_event_identifier_the_environment_and_the_new_kind_policy()
    {
        var eventId = Guid.CreateVersion7(Now);
        var policy = ApprovalPolicy.DefaultFor(EnvironmentKind.Production);

        var notification = Notification.EnvironmentReclassified(eventId, "staging", EnvironmentKind.NonProduction, EnvironmentKind.Production, policy, Carol, Now);

        notification.Id.Should().Be(eventId);
        notification.Type.Should().Be(NotificationType.PolicyChanged);
        notification.Cause.Should().Be(PolicyChangeCause.EnvironmentReclassified);
        notification.Environment.Should().Be("staging");
        notification.PreviousEnvironmentKind.Should().Be(EnvironmentKind.NonProduction);
        notification.EnvironmentKind.Should().Be(EnvironmentKind.Production);
        notification.DatabaseId.Should().BeNull();
        notification.Policy.Should().Be(policy);
        notification.Actor.Should().Be(Carol);
        notification.OccurredAt.Should().Be(Now);
    }

    [Fact]
    public void DatabaseMoved_should_keep_the_event_identifier_both_environments_and_the_new_kind_policy()
    {
        var eventId = Guid.CreateVersion7(Now);
        var databaseId = DatabaseId.New(Now);
        var policy = ApprovalPolicy.DefaultFor(EnvironmentKind.Production);

        var notification = Notification.DatabaseMoved(eventId, databaseId, "staging", EnvironmentKind.NonProduction, "production", EnvironmentKind.Production, policy, Carol, Now);

        notification.Id.Should().Be(eventId);
        notification.Cause.Should().Be(PolicyChangeCause.DatabaseMoved);
        notification.DatabaseId.Should().Be(databaseId);
        notification.PreviousEnvironment.Should().Be("staging");
        notification.PreviousEnvironmentKind.Should().Be(EnvironmentKind.NonProduction);
        notification.Environment.Should().Be("production");
        notification.EnvironmentKind.Should().Be(EnvironmentKind.Production);
        notification.Policy.Should().Be(policy);
    }
}

public sealed class DeliveryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private static Delivery Email() => Delivery.Email(Guid.CreateVersion7(Now), EmailAddress.Create("bob@example.com"), "Subject", "Body", Now);

    [Theory]
    [InlineData(1, "00:00:30")]
    [InlineData(2, "00:02:00")]
    [InlineData(3, "00:08:00")]
    [InlineData(4, "00:32:00")]
    [InlineData(5, "02:08:00")]
    [InlineData(6, "04:00:00")]
    [InlineData(20, "04:00:00")]
    public void BackoffAfter_should_wait_four_times_longer_after_each_failure_up_to_four_hours(int attempts, string expected)
        => Delivery.BackoffAfter(attempts).Should().Be(TimeSpan.Parse(expected, System.Globalization.CultureInfo.InvariantCulture));

    [Fact]
    public void Fail_should_make_the_next_attempt_due_after_the_backoff_and_release_the_lease()
    {
        var delivery = Email();
        delivery.TryLease(Now, Now.AddMinutes(2)).Should().BeTrue();

        delivery.Fail(Now, "SmtpCommandException: Try again later", maxAttempts: 10);

        delivery.Attempts.Should().Be(1);
        delivery.LeaseUntil.Should().BeNull();
        delivery.NextAttemptAt.Should().Be(Now.AddSeconds(30));
        delivery.IsDueAt(Now.AddSeconds(29)).Should().BeFalse();
        delivery.IsDueAt(Now.AddSeconds(30)).Should().BeTrue();
        delivery.LastError.Should().Be("SmtpCommandException: Try again later");
    }

    [Fact]
    public void Fail_should_give_the_delivery_up_at_its_last_attempt()
    {
        var delivery = Email();

        delivery.Fail(Now, "first", maxAttempts: 2);
        delivery.Fail(Now.AddMinutes(1), new string('x', 2000), maxAttempts: 2);

        delivery.AbandonedAt.Should().Be(Now.AddMinutes(1));
        delivery.IsPending.Should().BeFalse();
        delivery.IsDueAt(Now.AddDays(1)).Should().BeFalse();
        delivery.LastError.Should().HaveLength(1000);
    }

    [Fact]
    public void TryLease_should_refuse_a_delivery_another_dispatcher_holds_until_its_lease_ends()
    {
        var delivery = Email();
        delivery.TryLease(Now, Now.AddMinutes(2)).Should().BeTrue();

        var whileHeld = delivery.TryLease(Now.AddMinutes(1), Now.AddMinutes(3));
        var afterLease = delivery.TryLease(Now.AddMinutes(2), Now.AddMinutes(4));

        whileHeld.Should().BeFalse();
        afterLease.Should().BeTrue();
    }

    [Fact]
    public void Succeed_should_record_the_sending_and_leave_nothing_to_do()
    {
        var delivery = Email();
        delivery.TryLease(Now, Now.AddMinutes(2));

        delivery.Succeed(Now.AddSeconds(1));

        delivery.SentAt.Should().Be(Now.AddSeconds(1));
        delivery.Attempts.Should().Be(1);
        delivery.IsPending.Should().BeFalse();
        delivery.TryLease(Now.AddHours(1), Now.AddHours(2)).Should().BeFalse();
    }
}

public sealed class WebhookSignatureTests
{
    [Fact]
    public void Sign_should_match_the_example_of_the_Standard_Webhooks_specification()
    {
        // The specification's published test vector: a public example, not a secret of any system.
        NotificationOptionsValidator.TryReadSecret("whsec_MfKQ9r8GKYqrTwjUPD8ILPZIo2LaLaSw", out var key).Should().BeTrue(); // gitleaks:allow

        var signature = WebhookSignature.Sign(key, "msg_p5jXN8AQM9LWM0D4loKWxJek", 1614265330, """{"test": 2432232314}"""); // gitleaks:allow

        signature.Should().Be("v1,g0hM9SsE+OTPJTGt/tmIKtSyZlE3uFJELVlNIOLJ1OE=");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("MfKQ9r8GKYqrTwjUPD8ILPZIo2LaLaSw")]
    [InlineData("whsec_not base64!")]
    [InlineData("whsec_c2hvcnQ=")]
    public void TryReadSecret_should_refuse_a_secret_that_is_not_a_prefixed_base64_key_of_24_to_64_bytes(string? secret)
        => NotificationOptionsValidator.TryReadSecret(secret, out _).Should().BeFalse();

    [Fact]
    public void TryReadSecret_should_accept_64_bytes_and_refuse_65()
    {
        NotificationOptionsValidator.TryReadSecret("whsec_" + Convert.ToBase64String(new byte[64]), out var key).Should().BeTrue();
        key.Should().HaveCount(64);
        NotificationOptionsValidator.TryReadSecret("whsec_" + Convert.ToBase64String(new byte[65]), out _).Should().BeFalse();
    }
}

public sealed class NotificationOptionsValidatorTests
{
    private static readonly string Secret = "whsec_" + Convert.ToBase64String(Encoding.UTF8.GetBytes("a secret of thirty-two bytes!!!!"));

    private static IEnumerable<string> FailuresOf(NotificationOptions options)
        => new NotificationOptionsValidator().Validate(name: null, options).Failures ?? [];

    [Fact]
    public void Validate_should_accept_the_defaults_with_every_channel_off()
        => FailuresOf(new NotificationOptions()).Should().BeEmpty();

    [Fact]
    public void Validate_should_accept_both_channels_configured()
    {
        var options = new NotificationOptions
        {
            BaseUrl = new Uri("https://grant.example.com"),
            Email = new EmailOptions { Host = "smtp.example.com", From = "grant@example.com", Username = "grant", Password = "secret" },
            Webhook = new WebhookOptions { Url = new Uri("https://hooks.example.com/grant"), Secret = Secret },
        };

        FailuresOf(options).Should().BeEmpty();
    }

    [Fact]
    public void Validate_should_refuse_email_without_a_sender_address_or_with_a_password_alone()
    {
        var options = new NotificationOptions { Email = new EmailOptions { Host = "smtp.example.com", From = "not an address", Password = "secret" } };

        FailuresOf(options).Should().HaveCount(2)
            .And.Contain(failure => failure.Contains("Email:From", StringComparison.Ordinal))
            .And.Contain(failure => failure.Contains("Email:Password", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_should_refuse_an_account_without_tls()
    {
        var options = new NotificationOptions
        {
            Email = new EmailOptions { Host = "smtp.example.com", From = "grant@example.com", Security = SmtpSecurity.None, Username = "grant", Password = "secret" },
        };

        FailuresOf(options).Should().ContainSingle()
            .Which.Should().Contain("Email:Username needs StartTls or Tls");
    }

    [Fact]
    public void Validate_should_accept_a_relay_without_tls_and_without_an_account()
    {
        var options = new NotificationOptions
        {
            Email = new EmailOptions { Host = "relay.internal", Port = 25, From = "grant@example.com", Security = SmtpSecurity.None },
        };

        FailuresOf(options).Should().BeEmpty();
    }

    [Fact]
    public void Validate_should_refuse_a_webhook_over_http_or_without_a_valid_secret()
    {
        var options = new NotificationOptions { Webhook = new WebhookOptions { Url = new Uri("http://hooks.example.com/grant"), Secret = "plain" } };

        FailuresOf(options).Should().HaveCount(2)
            .And.Contain(failure => failure.Contains("Webhook:Url", StringComparison.Ordinal))
            .And.Contain(failure => failure.Contains("Webhook:Secret", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_should_refuse_a_base_address_that_is_relative_or_carries_credentials()
    {
        FailuresOf(new NotificationOptions { BaseUrl = new Uri("/grant", UriKind.Relative) }).Should().ContainSingle();
        FailuresOf(new NotificationOptions { BaseUrl = new Uri("https://user:pass@grant.example.com") }).Should().ContainSingle();
    }
}
