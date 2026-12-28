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
}
