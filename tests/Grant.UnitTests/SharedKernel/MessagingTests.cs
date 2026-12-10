using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Messaging;

namespace Grant.UnitTests.SharedKernel;

[IntegrationEvent("tests.widget.moved")]
public sealed record WidgetMoved(string Widget, int From, int To) : IntegrationEvent;

public sealed record Unnamed : IntegrationEvent;

[IntegrationEvent("tests.widget.moved")]
public sealed record Impostor : IntegrationEvent;

public sealed class IntegrationEventTypesTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Deserialize_should_read_back_the_event_that_was_serialized()
    {
        var types = new IntegrationEventTypes();
        types.Add(typeof(WidgetMoved));
        var moved = new WidgetMoved("w-1", 2, 5) { Id = Guid.CreateVersion7(At), Actor = UserId.Create("alice"), OccurredAt = At };

        var read = types.Deserialize(types.NameOf(typeof(WidgetMoved)), IntegrationEventTypes.Serialize(moved));

        read.Should().Be(moved);
        types.NameOf(typeof(WidgetMoved)).Should().Be("tests.widget.moved");
    }

    [Fact]
    public void Add_should_refuse_an_event_when_it_has_no_name()
    {
        var types = new IntegrationEventTypes();

        var add = () => types.Add(typeof(Unnamed));

        add.Should().Throw<InvalidOperationException>().WithMessage("*has no [IntegrationEvent] name*");
    }

    [Fact]
    public void Add_should_refuse_an_event_when_another_has_its_name()
    {
        var types = new IntegrationEventTypes();
        types.Add(typeof(WidgetMoved));

        var add = () => types.Add(typeof(Impostor));

        add.Should().Throw<InvalidOperationException>().WithMessage("*share the name tests.widget.moved*");
    }

    [Fact]
    public void Deserialize_should_refuse_an_event_when_its_name_is_unknown()
    {
        var read = () => new IntegrationEventTypes().Deserialize("tests.unknown.event", "{}");

        read.Should().Throw<InvalidOperationException>().WithMessage("No integration event is named tests.unknown.event.");
    }

    [Fact]
    public void Deserialize_should_refuse_a_payload_when_it_misses_the_actor()
    {
        var types = new IntegrationEventTypes();
        types.Add(typeof(WidgetMoved));

        var read = () => types.Deserialize("tests.widget.moved", $$"""{"widget":"w-1","from":2,"to":5,"id":"{{Guid.CreateVersion7(At)}}","occurredAt":"2026-12-10T09:00:00+00:00"}""");

        read.Should().Throw<System.Text.Json.JsonException>();
    }
}

public sealed class OutboxMessageTests
{
    [Theory]
    [InlineData(1, 30)]
    [InlineData(2, 120)]
    [InlineData(3, 480)]
    [InlineData(4, 1920)]
    [InlineData(5, 7680)]
    [InlineData(6, 14400)]
    [InlineData(40, 14400)]
    public void RetryDelay_should_wait_four_times_longer_after_each_failure_up_to_four_hours(int attempts, int seconds)
    {
        OutboxMessage.RetryDelay(attempts).Should().Be(TimeSpan.FromSeconds(seconds));
    }

    [Fact]
    public void Fail_should_keep_the_error_and_schedule_the_next_attempt()
    {
        var types = new IntegrationEventTypes();
        types.Add(typeof(WidgetMoved));
        var at = new DateTimeOffset(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);
        var message = OutboxMessage.Of(new WidgetMoved("w-1", 2, 5) { Id = Guid.CreateVersion7(at), Actor = UserId.Create("alice"), OccurredAt = at }, types);

        message.Fail(at, new string('x', 1500));

        message.Attempts.Should().Be(1);
        message.LastError.Should().HaveLength(1000);
        message.NextAttemptAt.Should().Be(at + TimeSpan.FromSeconds(30));
        message.RelayedAt.Should().BeNull();
    }
}
