using Grant.SharedKernel.Auditing;
using Microsoft.Extensions.Time.Testing;

namespace Grant.UnitTests.SharedKernel;

public sealed class PrivilegedUseTests
{
    private readonly FakeTimeProvider _clock = new();
    private readonly List<(string Result, bool CallTokenCancelled)> _records = [];

    [Fact]
    public async Task RunAsync_should_record_the_result_then_return_it()
    {
        var result = await RunAsync(_ => Task.FromResult("succeeded"), CancellationToken.None);

        result.Should().Be("succeeded");
        _records.Should().Equal(("succeeded", false));
    }

    [Fact]
    public async Task RunAsync_should_record_a_result_found_before_the_call_was_cancelled()
    {
        using var call = new CancellationTokenSource();

        var result = await RunAsync(
            _ =>
            {
                call.Cancel();
                return Task.FromResult("succeeded");
            },
            call.Token);

        result.Should().Be("succeeded");
        _records.Should().Equal(("succeeded", false));
    }

    [Fact]
    public async Task RunAsync_should_record_a_cancelled_use_then_throw_again()
    {
        using var call = new CancellationTokenSource();

        var run = () => RunAsync(
            token =>
            {
                call.Cancel();
                token.ThrowIfCancellationRequested();
                return Task.FromResult("succeeded");
            },
            call.Token);

        await run.Should().ThrowAsync<OperationCanceledException>();
        _records.Should().Equal(("Cancelled", false));
    }

    [Fact]
    public async Task RunAsync_should_record_a_use_that_threw_as_failed_then_throw_again()
    {
        var run = () => RunAsync(_ => throw new InvalidOperationException("unclassified"), CancellationToken.None);

        await run.Should().ThrowAsync<InvalidOperationException>().WithMessage("unclassified");
        _records.Should().Equal(("Failed", false));
    }

    [Fact]
    public async Task RunAsync_should_fail_with_both_exceptions_when_an_interrupted_use_cannot_be_recorded()
    {
        var run = () => PrivilegedUse.RunAsync<string>(
            _ => throw new InvalidOperationException("unclassified"),
            interruption => interruption.ToString(),
            (_, _) => throw new TimeoutException("trail down"),
            _clock,
            CancellationToken.None);

        var thrown = await run.Should().ThrowAsync<AggregateException>();
        thrown.Which.InnerExceptions.Select(exception => exception.GetType())
            .Should().Equal(typeof(InvalidOperationException), typeof(TimeoutException));
    }

    private Task<string> RunAsync(Func<CancellationToken, Task<string>> use, CancellationToken cancellationToken)
        => PrivilegedUse.RunAsync(
            use,
            interruption => interruption.ToString(),
            (result, token) =>
            {
                _records.Add((result, token.IsCancellationRequested));
                return Task.CompletedTask;
            },
            _clock,
            cancellationToken);
}
