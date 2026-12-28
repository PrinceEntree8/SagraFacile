using Microsoft.AspNetCore.SignalR.Client;

namespace SagraFacile.WebClient.Services;

/// <summary>Never gives up: displays run unattended, so they must recover from an outage of any length.</summary>
public sealed class ReservationReconnectPolicy : IRetryPolicy
{
    private static readonly TimeSpan[] Delays =
        [TimeSpan.Zero, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10)];

    public TimeSpan? NextRetryDelay(RetryContext retryContext) => GetDelay(retryContext.PreviousRetryCount);

    public static TimeSpan GetDelay(long previousRetryCount)
        => Delays[Math.Min(previousRetryCount, Delays.Length - 1)];
}
