namespace SagraFacile.WebClient.Services;

/// <summary>
/// Runs one snapshot load at a time. A change that arrives during a load triggers another one, so an
/// older response never has the last word. Failed loads are retried in the background until one succeeds.
/// </summary>
public sealed class SnapshotRefresher(
    Func<Task> load,
    Action<Exception>? onError = null,
    Func<int, TimeSpan>? retryDelay = null) : IDisposable
{
    private readonly CancellationTokenSource disposed = new();
    private readonly Func<int, TimeSpan> retryDelay = retryDelay ?? (failures => ReservationReconnectPolicy.GetDelay(failures));
    private bool running;
    private bool changedWhileRunning;
    private bool retryScheduled;
    private int failures;

    /// <summary>Loads the snapshot. If a load is already running, it is repeated once it finishes.</summary>
    public async Task RefreshAsync()
    {
        if (running)
        {
            changedWhileRunning = true;
            return;
        }

        running = true;
        try
        {
            do
            {
                if (disposed.IsCancellationRequested)
                    return;

                changedWhileRunning = false;
                await load();
            } while (changedWhileRunning);

            failures = 0;
            return;
        }
        catch (Exception ex)
        {
            if (disposed.IsCancellationRequested)
                return;

            failures++;
            onError?.Invoke(ex);
        }
        finally
        {
            running = false;
        }

        // Only once this load is over, or an immediate retry would be taken for a concurrent one.
        _ = RetryLaterAsync();
    }

    /// <summary>Reports a change that the running load, if any, may have missed.</summary>
    public void NotifyChanged() => changedWhileRunning = true;

    public void Dispose() => disposed.Cancel();

    private async Task RetryLaterAsync()
    {
        if (retryScheduled)
            return;

        retryScheduled = true;
        try
        {
            await Task.Delay(retryDelay(failures), disposed.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        finally
        {
            retryScheduled = false;
        }

        await RefreshAsync();
    }
}
