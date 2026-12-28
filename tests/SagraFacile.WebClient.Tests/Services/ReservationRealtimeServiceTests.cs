using System.Net;
using System.Net.Sockets;
using System.Threading.Channels;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using SagraFacile.WebClient.Auth;
using SagraFacile.WebClient.Services;

namespace SagraFacile.WebClient.Tests.Services;

/// <summary>Uses a real SignalR server that goes down and comes back.</summary>
public class ReservationRealtimeServiceTests
{
    [Fact]
    public async Task Connection_RecoversFromAFailedStartAndFromAServerRestart()
    {
        var url = $"http://127.0.0.1:{GetFreePort()}";
        await using var service = new ReservationRealtimeService(
            new TokenStorageService(new NoTokenRuntime()),
            new TestNavigationManager(url + "/"),
            NullLogger<ReservationRealtimeService>.Instance);
        var connections = Channel.CreateUnbounded<bool>();
        var seats = Channel.CreateUnbounded<int>();
        using var failing = service.SubscribeConnectionStateChanged(_ => throw new InvalidOperationException("A broken page."));
        using var states = service.SubscribeConnectionStateChanged(state =>
        {
            if (state == ReservationConnectionState.Connected)
                connections.Writer.TryWrite(true);
            return Task.CompletedTask;
        });
        using var updates = service.SubscribeAvailableSeatsUpdated(value =>
        {
            seats.Writer.TryWrite(value);
            return Task.CompletedTask;
        });

        await Assert.ThrowsAnyAsync<Exception>(service.EnsureStartedAsync);

        for (var run = 1; run <= 2; run++)
        {
            await using var server = await StartServerAsync(url);
            await ReadAsync(connections);
            await server.Services.GetRequiredService<IHubContext<TestHub>>().Clients.All.SendAsync("AvailableSeatsUpdated", run);
            Assert.Equal(run, await ReadAsync(seats));
        }
    }

    [Fact]
    public void ReconnectPolicy_NeverGivesUp()
        => Assert.Equal(TimeSpan.FromSeconds(10), ReservationReconnectPolicy.GetDelay(100_000));

    private static async Task<T> ReadAsync<T>(Channel<T> channel)
        => await channel.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(30));

    private static async Task<WebApplication> StartServerAsync(string url)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls(url);
        builder.Services.AddSignalR();
        var app = builder.Build();
        app.MapHub<TestHub>("/hubs/reservations");
        await app.StartAsync();
        return app;
    }

    private static int GetFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private sealed class TestHub : Hub;

    private sealed class TestNavigationManager : NavigationManager
    {
        public TestNavigationManager(string baseUri) => Initialize(baseUri, baseUri);
    }

    private sealed class NoTokenRuntime : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => default;
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => default;
    }
}
