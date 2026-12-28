using System.Collections.Concurrent;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.SignalR.Client;
using SagraFacile.Contracts.Reservations;
using SagraFacile.WebClient.Auth;

namespace SagraFacile.WebClient.Services;

public sealed class ReservationRealtimeService : IReservationRealtimeService, IAsyncDisposable
{
    private readonly HubConnection hubConnection;

    private readonly SemaphoreSlim startLock = new(1, 1);
    private readonly StrongAsyncEvent<ReservationConnectionState> connectionStateChanged;
    private readonly StrongAsyncEvent<ReservationStatusChangedNotification> reservationStatusChanged;
    private readonly StrongAsyncEvent<int> availableSeatsUpdated;
    private readonly StrongAsyncEvent<List<ReservationCounterDto>> countersUpdated;
    private readonly ILogger<ReservationRealtimeService> logger;
    private readonly CancellationTokenSource disposed = new();
    private bool lifecycleHandlersRegistered;
    private bool restarting;

    public ReservationRealtimeService(
        TokenStorageService tokenStorage,
        NavigationManager navigationManager,
        ILogger<ReservationRealtimeService> logger)
    {
        this.logger = logger;
        connectionStateChanged = new(logger);
        reservationStatusChanged = new(logger);
        availableSeatsUpdated = new(logger);
        countersUpdated = new(logger);

        var hubUri = navigationManager.ToAbsoluteUri("/hubs/reservations");
        hubConnection = new HubConnectionBuilder()
            .WithUrl(hubUri, options =>
            {
                options.AccessTokenProvider = () => tokenStorage.GetTokenAsync().AsTask();
            })
            .WithAutomaticReconnect(new ReservationReconnectPolicy())
            .Build();

        RegisterLifecycleHandlers();
    }

    public ReservationConnectionState ConnectionState => hubConnection.State switch
    {
        HubConnectionState.Connected => ReservationConnectionState.Connected,
        HubConnectionState.Connecting => ReservationConnectionState.Connecting,
        HubConnectionState.Reconnecting => ReservationConnectionState.Reconnecting,
        _ => ReservationConnectionState.Disconnected
    };

    public Task EnsureStartedAsync() => EnsureConnectedAsync();

    public async Task NotifyAvailableSeatsUpdatedAsync(int seats)
    {
        await EnsureConnectedAsync();
        await hubConnection.SendAsync("NotifyAvailableSeatsUpdated", seats);
    }

    public IDisposable SubscribeConnectionStateChanged(Func<ReservationConnectionState, Task> handler) => connectionStateChanged.Subscribe(handler);

    public IDisposable SubscribeReservationStatusChanged(Func<ReservationStatusChangedNotification, Task> handler) => reservationStatusChanged.Subscribe(handler);

    public IDisposable SubscribeAvailableSeatsUpdated(Func<int, Task> handler) => availableSeatsUpdated.Subscribe(handler);

    public IDisposable SubscribeCountersUpdated(Func<List<ReservationCounterDto>, Task> handler) => countersUpdated.Subscribe(handler);

    private async Task EnsureConnectedAsync()
    {
        if (hubConnection.State is HubConnectionState.Connected or HubConnectionState.Connecting or HubConnectionState.Reconnecting)
        {
            return;
        }

        await startLock.WaitAsync();
        try
        {
            if (hubConnection.State == HubConnectionState.Disconnected)
            {
                await RegisterHandlersIfNeededAsync();
                await connectionStateChanged.RaiseAsync(ReservationConnectionState.Connecting);

                try
                {
                    await hubConnection.StartAsync();
                }
                catch
                {
                    // Automatic reconnection only covers connections that were established at least once.
                    _ = RestartUntilConnectedAsync();
                    await connectionStateChanged.RaiseAsync(ReservationConnectionState.Disconnected);
                    throw;
                }

                await connectionStateChanged.RaiseAsync(ReservationConnectionState.Connected);
            }
        }
        finally
        {
            startLock.Release();
        }
    }

    private async Task RestartUntilConnectedAsync()
    {
        if (restarting)
            return;

        restarting = true;
        try
        {
            for (var attempt = 1; !disposed.IsCancellationRequested; attempt++)
            {
                await Task.Delay(ReservationReconnectPolicy.GetDelay(attempt), disposed.Token);
                try
                {
                    await EnsureConnectedAsync();
                    return;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogDebug(ex, "Realtime connection attempt {Attempt} failed.", attempt);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The service was disposed.
        }
        finally
        {
            restarting = false;
        }
    }

    private bool handlersRegistered;

    private void RegisterLifecycleHandlers()
    {
        if (lifecycleHandlersRegistered)
        {
            return;
        }

        lifecycleHandlersRegistered = true;

        hubConnection.Reconnecting += _ => connectionStateChanged.RaiseAsync(ReservationConnectionState.Reconnecting);
        hubConnection.Reconnected += _ => connectionStateChanged.RaiseAsync(ReservationConnectionState.Connected);
        hubConnection.Closed += async error =>
        {
            logger.LogDebug(error, "Realtime connection closed.");
            await connectionStateChanged.RaiseAsync(ReservationConnectionState.Disconnected);
            if (!disposed.IsCancellationRequested)
                _ = RestartUntilConnectedAsync();
        };
    }

    private Task RegisterHandlersIfNeededAsync()
    {
        if (handlersRegistered)
        {
            return Task.CompletedTask;
        }

        handlersRegistered = true;

        hubConnection.On<ReservationStatusChangedNotification>(
            nameof(IReservationHubClient.ReservationStatusChanged),
            notification => reservationStatusChanged.RaiseAsync(notification));

        hubConnection.On<int>("AvailableSeatsUpdated", seats => availableSeatsUpdated.RaiseAsync(seats));
        hubConnection.On<List<ReservationCounterDto>>("CountersUpdated", counters => countersUpdated.RaiseAsync(counters));

        return Task.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        await disposed.CancelAsync();
        await hubConnection.DisposeAsync();
        startLock.Dispose();
    }

    private sealed class StrongAsyncEvent<TPayload>(ILogger logger)
    {
        private readonly ConcurrentDictionary<Guid, Func<TPayload, Task>> handlers = new();

        public IDisposable Subscribe(Func<TPayload, Task> handler)
        {
            var key = Guid.NewGuid();
            handlers[key] = handler;
            return new Subscription(() => handlers.TryRemove(key, out _));
        }

        public async Task RaiseAsync(TPayload payload)
        {
            foreach (var entry in handlers)
            {
                try
                {
                    await entry.Value(payload);
                }
                catch (Exception ex)
                {
                    // One failing subscriber must not stop the others or look like a connection failure.
                    logger.LogError(ex, "A realtime subscriber failed.");
                }
            }
        }

        private sealed class Subscription(Action unsubscribe) : IDisposable
        {
            private Action? unsubscribe = unsubscribe;

            public void Dispose()
            {
                var action = Interlocked.Exchange(ref unsubscribe, null);
                action?.Invoke();
            }
        }
    }
}