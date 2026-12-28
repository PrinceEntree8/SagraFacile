using NSubstitute;
using NSubstitute.ExceptionExtensions;
using SagraFacile.Application.Exceptions;
using SagraFacile.Application.Features.Reservations;
using SagraFacile.Application.Interfaces;
using SagraFacile.Contracts.Reservations;
using SagraFacile.Domain.Features.Reservations;

namespace SagraFacile.Application.Tests.Features.Reservations;

public class EditReservationHandlerTests
{
    [Fact]
    public async Task Handle_ConcurrentModification_ReturnsFailure()
    {
        var repository = Substitute.For<IReservationRepository>();
        var notifier = Substitute.For<IReservationNotifier>();
        repository.GetByIdAsync(1, Arg.Any<CancellationToken>())
            .Returns(new Reservation { Id = 1, CustomerName = "Mario", PartySize = 2 });
        repository.SaveChangesAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync(new RepositoryConcurrencyException());

        var result = await new EditReservation.Handler(repository, notifier)
            .Handle(new EditReservation.Command(1, PartySize: 4), CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains("modified by another user", result.Message);
        await notifier.DidNotReceive().EnqueueStatusChangedAsync(
            Arg.Any<ReservationStatusChangedNotification>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(2L, false)]
    [InlineData(3L, true)]
    [InlineData(null, true)]
    public async Task Handle_ComparesTheVersionTheCallerRead(long? version, bool expectedSuccess)
    {
        var repository = Substitute.For<IReservationRepository>();
        var reservation = new Reservation { Id = 1, CustomerName = "Mario", PartySize = 2, Status = ReservationStatus.Called, Version = 3 };
        repository.GetByIdAsync(1, Arg.Any<CancellationToken>()).Returns(reservation);
        repository.GetCountersAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(new List<ReservationCounterDto>());

        var result = await new EditReservation.Handler(repository, Substitute.For<IReservationNotifier>())
            .Handle(new EditReservation.Command(1, Status: ReservationStatus.Waiting, Version: version), CancellationToken.None);

        Assert.Equal(expectedSuccess, result.Success);
        Assert.Equal(expectedSuccess ? ReservationStatus.Waiting : ReservationStatus.Called, reservation.Status);
        await repository.Received(expectedSuccess ? 1 : 0).SaveChangesAsync(Arg.Any<CancellationToken>());
        if (expectedSuccess)
            Assert.Equal(3, result.Reservation!.Version);
    }
}
