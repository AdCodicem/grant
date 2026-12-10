namespace Grant.SharedKernel.Auditing;

/// <summary>Why a privileged use ended without a result of its own.</summary>
public enum PrivilegedUseInterruption
{
    /// <summary>The call was cancelled: the client went away, or the host is stopping.</summary>
    Cancelled = 1,

    /// <summary>The use threw an exception it does not classify.</summary>
    Failed = 2,
}

/// <summary>
/// Runs a use of Grant's privileged credential so that it is recorded whatever ends it: its own
/// result, a cancellation of the call or an exception. The record is written detached from the
/// call's cancellation, within <see cref="RecordTimeout"/>: a client that goes away once the
/// credential has reached the governed server cannot keep that use out of the audit trail.
/// </summary>
public static class PrivilegedUse
{
    /// <summary>How long the record of a use may take once the use has ended.</summary>
    public static readonly TimeSpan RecordTimeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Runs <paramref name="use"/> with <paramref name="cancellationToken"/>, then
    /// <paramref name="record"/>s its result, or the result <paramref name="interrupted"/> gives
    /// for an interruption before the exception is thrown again. A record that fails fails the call.
    /// </summary>
    /// <typeparam name="TResult">What the use found.</typeparam>
    /// <param name="use">The use of the credential.</param>
    /// <param name="interrupted">The result to record for a use that ended without one.</param>
    /// <param name="record">Records a result; it gets a token bound by <see cref="RecordTimeout"/>, not the call's.</param>
    /// <param name="timeProvider">The clock of the record's timeout.</param>
    /// <param name="cancellationToken">The call's token.</param>
    /// <returns>The use's result, once it is recorded.</returns>
    public static async Task<TResult> RunAsync<TResult>(
        Func<CancellationToken, Task<TResult>> use,
        Func<PrivilegedUseInterruption, TResult> interrupted,
        Func<TResult, CancellationToken, Task> record,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(use);
        ArgumentNullException.ThrowIfNull(interrupted);
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(timeProvider);

        TResult result;
        try
        {
            result = await use(cancellationToken);
        }
        catch (Exception exception)
        {
            var interruption = exception is OperationCanceledException && cancellationToken.IsCancellationRequested
                ? PrivilegedUseInterruption.Cancelled
                : PrivilegedUseInterruption.Failed;
            try
            {
                await RecordDetachedAsync(record, interrupted(interruption), timeProvider);
            }
            catch (Exception recordFailure)
            {
                throw new AggregateException("A privileged use was interrupted and could not be recorded.", exception, recordFailure);
            }

            throw;
        }

        await RecordDetachedAsync(record, result, timeProvider);
        return result;
    }

    private static async Task RecordDetachedAsync<TResult>(Func<TResult, CancellationToken, Task> record, TResult result, TimeProvider timeProvider)
    {
        using var timeout = new CancellationTokenSource(RecordTimeout, timeProvider);
        await record(result, timeout.Token);
    }
}
