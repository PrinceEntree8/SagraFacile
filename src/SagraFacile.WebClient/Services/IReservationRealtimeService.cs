using SagraFacile.Contracts.Reservations;

namespace SagraFacile.WebClient.Services;

public enum ReservationConnectionState
{
    Connecting,
    Connected,
    Reconnecting,
    Disconnected
}

public interface IReservationRealtimeService
{
    ReservationConnectionState ConnectionState { get; }

    /// <summary>
    /// Connects if needed. Throws if the first attempt fails, but keeps retrying in the background:
    /// subscribe to the connection state to know when it succeeds.
    /// </summary>
    Task EnsureStartedAsync();
    Task NotifyAvailableSeatsUpdatedAsync(int seats);
    IDisposable SubscribeConnectionStateChanged(Func<ReservationConnectionState, Task> handler);
    IDisposable SubscribeReservationStatusChanged(Func<ReservationStatusChangedNotification, Task> handler);
    IDisposable SubscribeAvailableSeatsUpdated(Func<int, Task> handler);
    IDisposable SubscribeCountersUpdated(Func<List<ReservationCounterDto>, Task> handler);
}