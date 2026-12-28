using BlazorBootstrap;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using SagraFacile.Contracts.Events;
using SagraFacile.Contracts.Reservations;
using SagraFacile.Domain.Features.Reservations;
using SagraFacile.WebClient.Components.Pages;
using SagraFacile.WebClient.Feature.Reservation.Pages;
using SagraFacile.WebClient.Services;

namespace SagraFacile.WebClient.Tests.Feature;

/// <summary>
/// Edits a reservation on the real pages while another device changes it (#117).
/// </summary>
public class EditReservationDuringLiveUpdatesTests : BunitContext
{
    private const int EditedId = 1;
    private const int OtherId = 2;

    private readonly FakeServer _server = new();

    public EditReservationDuringLiveUpdatesTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddLocalization();
        Services.AddSingleton(new ToastService());
        Services.AddSingleton(_server.Reservations);
        Services.AddSingleton(_server.Events);
        Services.AddSingleton<IReservationRealtimeService>(_server.Realtime);
    }

    [Fact]
    public Task Overview_ReservationCalledWhileEditing_KeepsTheTextAndReportsTheConflict()
        => ReservationCalledWhileEditing_KeepsTheTextAndReportsTheConflict(OpenOverviewForm());

    [Fact]
    public Task Receptionist_ReservationCalledWhileEditing_KeepsTheTextAndReportsTheConflict()
        => ReservationCalledWhileEditing_KeepsTheTextAndReportsTheConflict(OpenReceptionistForm());

    [Fact]
    public Task Overview_OtherReservationCalledWhileEditing_SavesWithoutConflict()
        => OtherReservationCalledWhileEditing_SavesWithoutConflict(OpenOverviewForm());

    [Fact]
    public Task Receptionist_OtherReservationCalledWhileEditing_SavesWithoutConflict()
        => OtherReservationCalledWhileEditing_SavesWithoutConflict(OpenReceptionistForm());

    [Fact]
    public async Task Overview_ReservationCalledBeforeEditing_SavesWithoutConflict()
    {
        var page = Render<ReservationOverview>();
        page.WaitForElements(".overview-cell")[0].Click();

        await _server.CallFromAnotherDeviceAsync(EditedId);
        page.WaitForAssertion(() =>
            Assert.Contains("status-called", page.Find("#reservationDetailModal .chip-status").ClassName));
        page.Find("#reservationDetailModal [data-bs-target='#reservationEditModal']").Click();
        page.Find("#reservationNotes").Change("Terrace");
        page.Find("#EditReservationForm").Submit();

        page.WaitForAssertion(() => Assert.Equal("Terrace", _server.Get(EditedId).Notes));
        Assert.Equal("Called", _server.Get(EditedId).Status);
        Assert.Empty(page.FindAll("#reservationEditModal .alert"));
    }

    private async Task ReservationCalledWhileEditing_KeepsTheTextAndReportsTheConflict(IRenderedComponent<IComponent> page)
    {
        page.Find("#reservationNotes").Change("Terrace");

        await _server.CallFromAnotherDeviceAsync(EditedId);

        // Without this the assertions below could run before the page has applied the update.
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll(".reservation-status-called")));
        Assert.Equal("Terrace", Notes(page));
        Assert.Equal("Waiting", Status(page));

        page.Find("#EditReservationForm").Submit();

        page.WaitForAssertion(() => Assert.Single(page.FindAll("#reservationEditModal .alert")));
        Assert.Equal("Called", Status(page));
        Assert.Equal("Called", _server.Get(EditedId).Status);
        Assert.Null(_server.Get(EditedId).Notes);

        page.Find("#reservationNotes").Change("Terrace");
        page.Find("#EditReservationForm").Submit();

        page.WaitForAssertion(() => Assert.Empty(page.FindAll("#reservationEditModal .alert")));
        Assert.Equal("Called", _server.Get(EditedId).Status);
        Assert.Equal("Terrace", _server.Get(EditedId).Notes);
    }

    private async Task OtherReservationCalledWhileEditing_SavesWithoutConflict(IRenderedComponent<IComponent> page)
    {
        page.Find("#reservationNotes").Change("Terrace");

        await _server.CallFromAnotherDeviceAsync(OtherId);

        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll(".reservation-status-called")));
        Assert.Equal("Terrace", Notes(page));

        page.Find("#EditReservationForm").Submit();

        page.WaitForAssertion(() => Assert.Equal("Terrace", _server.Get(EditedId).Notes));
        Assert.Equal("Waiting", _server.Get(EditedId).Status);
        Assert.Empty(page.FindAll("#reservationEditModal .alert"));
    }

    private IRenderedComponent<IComponent> OpenOverviewForm()
    {
        var page = Render<ReservationOverview>();
        page.WaitForElements(".overview-cell")[0].Click();
        page.WaitForElement("#reservationDetailModal [data-bs-target='#reservationEditModal']").Click();
        AssertEditing(page);
        return page;
    }

    private IRenderedComponent<IComponent> OpenReceptionistForm()
    {
        var page = Render<Receptionist>();
        page.WaitForElements("[data-bs-target='#reservationEditModal']")[0].Click();
        AssertEditing(page);
        return page;
    }

    private void AssertEditing(IRenderedComponent<IComponent> page)
        => Assert.Equal(
            _server.Get(EditedId).CustomerName,
            page.WaitForElement("#reservationName").GetAttribute("value"));

    private static string? Notes(IRenderedComponent<IComponent> page)
        => page.Find("#reservationNotes").GetAttribute("value");

    private static string? Status(IRenderedComponent<IComponent> page)
        => page.Find("#reservationStatus").GetAttribute("value");

    /// <summary>Keeps reservations in memory and applies the same version rules as the API.</summary>
    private sealed class FakeServer
    {
        private readonly SortedDictionary<int, ReservationDto> _reservations = new()
        {
            [EditedId] = Create(EditedId, "Anna"),
            [OtherId] = Create(OtherId, "Bruno")
        };

        public IReservationService Reservations { get; } = Substitute.For<IReservationService>();
        public IEventService Events { get; } = Substitute.For<IEventService>();
        public FakeRealtime Realtime { get; } = new();

        public FakeServer()
        {
            Events.GetActiveEventAsync(Arg.Any<CancellationToken>())
                .Returns(new EventDto(1, "Event", "", DateTime.UtcNow, "EUR", "€", true, DateTime.UtcNow));
            Events.GetEventOptionsAsync(1, Arg.Any<CancellationToken>())
                .Returns(new EventAdditionalOptionsDto(false, 1, true, true, true, 45));

            Reservations.GetReservationsAsync(default, default, default, default, default)
                .ReturnsForAnyArgs(_ => new ReservationsDto([.. _reservations.Values], _reservations.Count));
            Reservations.GetReservationAsync(default, default)
                .ReturnsForAnyArgs(call => Get(call.Arg<int>()));
            Reservations.GetCountersAsync(default, default)
                .ReturnsForAnyArgs(Array.Empty<ReservationCounterDto>());
            Reservations.EditAsync(default, default!, default)
                .ReturnsForAnyArgs(call => Edit(call.Arg<int>(), call.Arg<EditReservationRequest>()));
        }

        public ReservationDto Get(int id) => _reservations[id];

        public Task CallFromAnotherDeviceAsync(int id)
        {
            var before = Get(id);
            var after = before with { Status = "Called", CallCount = 1, Version = before.Version + 1 };
            _reservations[id] = after;

            return Realtime.NotifyAsync(new ReservationStatusChangedNotification(
                id, after.SequenceNumber, after.CustomerName, after.PartySize,
                NewStatus: ReservationStatus.Called, OldStatus: ReservationStatus.Waiting, CallCount: 1));
        }

        private ReservationCommandResponse Edit(int id, EditReservationRequest request)
        {
            var current = Get(id);
            if (request.Version is { } version && version != current.Version)
                return new ReservationCommandResponse(false, null, "Modified by another user");

            _reservations[id] = current with
            {
                CustomerName = request.CustomerName ?? current.CustomerName,
                PartySize = request.PartySize ?? current.PartySize,
                Notes = request.Notes ?? current.Notes,
                Status = request.Status?.ToString() ?? current.Status,
                Version = current.Version + 1
            };
            return new ReservationCommandResponse(true, _reservations[id]);
        }

        private static ReservationDto Create(int id, string name) => new(
            id, id, name, 2, "Waiting", null, DateTime.UtcNow, null, null, 0, TimeSpan.Zero, null, Version: 0);
    }

    private sealed class FakeRealtime : IReservationRealtimeService
    {
        private readonly List<Func<ReservationStatusChangedNotification, Task>> _statusHandlers = [];

        public ReservationConnectionState ConnectionState => ReservationConnectionState.Connected;

        public Task NotifyAsync(ReservationStatusChangedNotification notification)
            => Task.WhenAll(_statusHandlers.Select(handler => handler(notification)));

        public Task EnsureStartedAsync() => Task.CompletedTask;
        public Task NotifyAvailableSeatsUpdatedAsync(int seats) => Task.CompletedTask;

        public IDisposable SubscribeReservationStatusChanged(Func<ReservationStatusChangedNotification, Task> handler)
        {
            _statusHandlers.Add(handler);
            return Substitute.For<IDisposable>();
        }

        public IDisposable SubscribeConnectionStateChanged(Func<ReservationConnectionState, Task> handler) => Substitute.For<IDisposable>();
        public IDisposable SubscribeAvailableSeatsUpdated(Func<int, Task> handler) => Substitute.For<IDisposable>();
        public IDisposable SubscribeCountersUpdated(Func<List<ReservationCounterDto>, Task> handler) => Substitute.For<IDisposable>();
    }
}
