using SagraFacile.Contracts.Reservations;
using SagraFacile.Domain.Features.Reservations;

namespace SagraFacile.WebClient.Services;

/// <summary>
/// Keeps the list of called reservations (newest first) up to date: live notifications update it, and
/// every new connection reloads it to recover the calls missed while offline.
/// </summary>
public sealed class CalledEntriesFeed : IDisposable
{
    private readonly IReservationRealtimeService realtime;
    private readonly Func<Task> onChanged;
    private readonly Action<CalledEntry>? onCalled;
    private readonly int maxEntries;
    private readonly SnapshotRefresher refresher;
    private readonly List<IDisposable> subscriptions = [];
    private readonly List<CalledEntry> entries;
    private bool refreshedOnConnect;

    public CalledEntriesFeed(
        IReservationRealtimeService realtime,
        Func<Task<IReadOnlyList<CalledEntry>>> load,
        Func<Task> onChanged,
        int maxEntries,
        IEnumerable<CalledEntry>? initialEntries = null,
        Action<CalledEntry>? onCalled = null,
        Func<int, TimeSpan>? retryDelay = null)
    {
        this.realtime = realtime;
        this.onChanged = onChanged;
        this.onCalled = onCalled;
        this.maxEntries = maxEntries;
        entries = [.. initialEntries ?? []];
        refresher = new SnapshotRefresher(
            async () =>
            {
                var snapshot = await load();
                entries.Clear();
                entries.AddRange(snapshot);
                LoadFailed = false;
                await onChanged();
            },
            _ => LoadFailed = true,
            retryDelay);
    }

    public IReadOnlyList<CalledEntry> Entries => entries;

    /// <summary>True while the list could not be loaded and may be out of date.</summary>
    public bool LoadFailed { get; private set; }

    public async Task StartAsync()
    {
        // Subscribe first, so that nothing is missed between the snapshot and the live updates.
        subscriptions.Add(realtime.SubscribeReservationStatusChanged(ApplyAsync));
        subscriptions.Add(realtime.SubscribeConnectionStateChanged(async state =>
        {
            if (state != ReservationConnectionState.Connected)
                return;

            refreshedOnConnect = true;
            await RefreshAsync();
        }));

        try
        {
            await realtime.EnsureStartedAsync();
        }
        catch
        {
            // The service keeps retrying in the background and reports the connection when it succeeds.
        }

        if (!refreshedOnConnect)
            await RefreshAsync();
    }

    public void Dispose()
    {
        foreach (var subscription in subscriptions)
            subscription.Dispose();

        refresher.Dispose();
    }

    private async Task RefreshAsync()
    {
        await refresher.RefreshAsync();
        if (LoadFailed)
            await onChanged();
    }

    private async Task ApplyAsync(ReservationStatusChangedNotification notification)
    {
        refresher.NotifyChanged();

        var removed = entries.RemoveAll(e => e.Id == notification.ReservationId);
        if (notification.NewStatus == ReservationStatus.Called)
        {
            var entry = new CalledEntry(
                notification.ReservationId,
                notification.SequenceNumber,
                notification.CustomerName,
                notification.PartySize,
                notification.CallCount ?? 0);

            entries.Insert(0, entry);
            if (entries.Count > maxEntries)
                entries.RemoveRange(maxEntries, entries.Count - maxEntries);

            onCalled?.Invoke(entry);
        }
        else if (removed == 0)
        {
            return;
        }

        await onChanged();
    }
}
