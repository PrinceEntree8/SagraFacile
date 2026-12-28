using SagraFacile.Contracts.Reservations;
using SagraFacile.Domain.Features.Reservations;
using SagraFacile.WebClient.Services;

namespace SagraFacile.WebClient.Tests.Services;

public class CalledEntriesFeedTests
{
    private readonly FakeRealtime _realtime = new();
    private List<CalledEntry> _server = [Entry(1)];
    private int _loads;

    [Fact]
    public async Task StartAsync_Connected_LoadsTheSnapshotOnce()
    {
        using var feed = CreateFeed();

        await feed.StartAsync();

        Assert.Equal([1], feed.Entries.Select(e => e.Id));
        Assert.Equal(1, _loads);
    }

    [Fact]
    public async Task Reconnection_RecoversMissedCalls()
    {
        using var feed = CreateFeed();
        await feed.StartAsync();

        _server = [Entry(3), Entry(2)];
        await _realtime.ConnectAsync();

        Assert.Equal([3, 2], feed.Entries.Select(e => e.Id));
    }

    [Fact]
    public async Task StartAsync_ConnectionFails_StillLoadsAndReceivesLaterCalls()
    {
        _realtime.FailStart = true;
        using var feed = CreateFeed();
        await feed.StartAsync();
        Assert.Equal([1], feed.Entries.Select(e => e.Id));

        await _realtime.ConnectAsync();
        await _realtime.NotifyAsync(2, ReservationStatus.Called);
        Assert.Equal([2, 1], feed.Entries.Select(e => e.Id));

        await _realtime.NotifyAsync(1, ReservationStatus.Seated);
        Assert.Equal([2], feed.Entries.Select(e => e.Id));
    }

    [Fact]
    public async Task CallDuringSnapshotLoad_IsNotLost()
    {
        var firstResponse = new TaskCompletionSource<IReadOnlyList<CalledEntry>>();
        using var feed = new CalledEntriesFeed(
            _realtime,
            () => ++_loads == 1 ? firstResponse.Task : Task.FromResult<IReadOnlyList<CalledEntry>>(_server),
            () => Task.CompletedTask,
            10);
        var start = feed.StartAsync();

        await _realtime.NotifyAsync(2, ReservationStatus.Called);
        _server = [Entry(2), Entry(1)];
        firstResponse.SetResult([Entry(1)]);
        await start;

        Assert.Equal([2, 1], feed.Entries.Select(e => e.Id));
    }

    [Fact]
    public async Task Dispose_StopsUpdates()
    {
        var feed = CreateFeed();
        await feed.StartAsync();

        feed.Dispose();
        await _realtime.NotifyAsync(2, ReservationStatus.Called);

        Assert.Equal([1], feed.Entries.Select(e => e.Id));
    }

    private CalledEntriesFeed CreateFeed() => new(
        _realtime,
        () =>
        {
            _loads++;
            return Task.FromResult<IReadOnlyList<CalledEntry>>(_server);
        },
        () => Task.CompletedTask,
        10);

    private static CalledEntry Entry(int id) => new(id, id, "Mario", 2, 1);

    private sealed class FakeRealtime : IReservationRealtimeService
    {
        private readonly List<Func<ReservationConnectionState, Task>> _states = [];
        private readonly List<Func<ReservationStatusChangedNotification, Task>> _statuses = [];

        public bool FailStart { get; set; }
        public ReservationConnectionState ConnectionState { get; private set; } = ReservationConnectionState.Disconnected;

        public Task EnsureStartedAsync() => FailStart ? throw new HttpRequestException("offline") : ConnectAsync();

        public async Task ConnectAsync()
        {
            ConnectionState = ReservationConnectionState.Connected;
            foreach (var handler in _states.ToList())
                await handler(ConnectionState);
        }

        public async Task NotifyAsync(int id, ReservationStatus status)
        {
            foreach (var handler in _statuses.ToList())
                await handler(new ReservationStatusChangedNotification(id, id, "Mario", 2, status, CallCount: 1));
        }

        public IDisposable SubscribeConnectionStateChanged(Func<ReservationConnectionState, Task> handler) => Add(_states, handler);
        public IDisposable SubscribeReservationStatusChanged(Func<ReservationStatusChangedNotification, Task> handler) => Add(_statuses, handler);
        public IDisposable SubscribeAvailableSeatsUpdated(Func<int, Task> handler) => throw new NotSupportedException();
        public IDisposable SubscribeCountersUpdated(Func<List<ReservationCounterDto>, Task> handler) => throw new NotSupportedException();
        public Task NotifyAvailableSeatsUpdatedAsync(int seats) => throw new NotSupportedException();

        private static Subscription Add<T>(List<T> handlers, T handler)
        {
            handlers.Add(handler);
            return new Subscription(() => handlers.Remove(handler));
        }

        private sealed class Subscription(Action remove) : IDisposable
        {
            public void Dispose() => remove();
        }
    }
}
