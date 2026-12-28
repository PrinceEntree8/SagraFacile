using NSubstitute;
using SagraFacile.Application.Features.Reservations;
using SagraFacile.Application.Interfaces;
using SagraFacile.Contracts.Reservations;
using SagraFacile.Domain.Features.Events;
using SagraFacile.Domain.Features.Reservations;

namespace SagraFacile.Application.Tests.Features.Reservations;

/// <summary>
/// Once a change is saved, its notifications must be queued even if the caller disconnects (#114).
/// </summary>
public class NotificationAfterDisconnectTests
{
    private readonly IReservationRepository _repository = Substitute.For<IReservationRepository>();
    private readonly IReservationNotifier _notifier = Substitute.For<IReservationNotifier>();
    private readonly IEventRepository _events = Substitute.For<IEventRepository>();
    private readonly CancellationTokenSource _request = new();

    public NotificationAfterDisconnectTests()
    {
        // The caller disconnects as soon as the change has been saved.
        _repository.SaveChangesAsync(Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                _request.Cancel();
                return Task.CompletedTask;
            });
        _repository.GetCountersAsync(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                call.Arg<CancellationToken>().ThrowIfCancellationRequested();
                return new List<ReservationCounterDto>();
            });
    }

    [Theory]
    [InlineData("Create", ReservationStatus.Waiting)]
    [InlineData("Edit", ReservationStatus.Waiting)]
    [InlineData("Call", ReservationStatus.Waiting)]
    [InlineData("CallAndSeat", ReservationStatus.Waiting)]
    [InlineData("MarkPartyComplete", ReservationStatus.Waiting)]
    [InlineData("Seat", ReservationStatus.Called)]
    [InlineData("Void", ReservationStatus.Waiting)]
    [InlineData("Restore", ReservationStatus.Voided)]
    public async Task Handle_CallerDisconnectsAfterSave_StillQueuesNotifications(string operation, ReservationStatus status)
    {
        var ev = new Event
        {
            Id = 1,
            AdditionalOptions = new EventAdditionalOptions
            {
                Reservations = new ReservationOptions
                {
                    PartyCompletion = new PartyCompletionOptions { Enabled = operation == "MarkPartyComplete" }
                }
            }
        };
        var reservation = new Reservation { Id = 1, EventId = 1, SequenceNumber = 1, CustomerName = "Mario", PartySize = 2, Status = status, Event = ev };
        _repository.GetByIdAsync(1, Arg.Any<CancellationToken>()).Returns(reservation);
        _repository.GetByIdWithEventAsync(1, Arg.Any<CancellationToken>()).Returns(reservation);
        _repository.GetByEventAndSequenceAsync(1, 1, Arg.Any<CancellationToken>()).Returns(reservation);
        _repository.GetNextSequenceNumberAsync(1, Arg.Any<CancellationToken>()).Returns(1);
        _events.GetByIdAsync(1, Arg.Any<CancellationToken>()).Returns(ev);

        var result = await Execute(operation, _request.Token);

        Assert.True(result.Success);
        Assert.True(_request.IsCancellationRequested);
        await _notifier.Received(1).EnqueueStatusChangedAsync(
            Arg.Any<ReservationStatusChangedNotification>(),
            Arg.Is<CancellationToken>(t => !t.IsCancellationRequested));

        // VoidReservation does not send counters.
        if (operation != "Void")
        {
            await _notifier.Received(1).EnqueueCountersUpdatedAsync(
                Arg.Any<CountersUpdatedNotification>(),
                Arg.Is<CancellationToken>(t => !t.IsCancellationRequested));
        }
    }

    private Task<ReservationCommandResponse> Execute(string operation, CancellationToken ct) => operation switch
    {
        "Create" => new CreateReservation.Handler(_repository, _notifier, _events).Handle(new CreateReservation.Command(1, "Mario", 2), ct),
        "Edit" => new EditReservation.Handler(_repository, _notifier).Handle(new EditReservation.Command(1, Notes: "Terrace"), ct),
        "Call" => new CallReservation.Handler(_repository, _notifier).Handle(new CallReservation.Command(1), ct),
        "CallAndSeat" => new CallAndSeatReservation.Handler(_repository, _notifier).Handle(new CallAndSeatReservation.Command(1, 1), ct),
        "MarkPartyComplete" => new MarkPartyComplete.Handler(_repository, _notifier).Handle(new MarkPartyComplete.Command(1), ct),
        "Seat" => new SeatReservation.Handler(_repository, _notifier).Handle(new SeatReservation.Command(1), ct),
        "Void" => new VoidReservation.Handler(_repository, _notifier).Handle(new VoidReservation.Command(1), ct),
        "Restore" => new RestoreReservation.Handler(_repository, _notifier).Handle(new RestoreReservation.Command(1), ct),
        _ => throw new ArgumentOutOfRangeException(nameof(operation), operation, null)
    };
}
