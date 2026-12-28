using FluentValidation;
using SagraFacile.Application.Exceptions;
using SagraFacile.Application.Infrastructure.CQRS;
using SagraFacile.Application.Interfaces;
using SagraFacile.Contracts.Reservations;
using SagraFacile.Domain.Extensions;
using SagraFacile.Domain.Features.Reservations;

namespace SagraFacile.Application.Features.Reservations;

public static class EditReservation
{
    public record Command(
        int Id,
        string? CustomerName = null,
        int? PartySize = null,
        string? Notes = null,
        ReservationStatus? Status = null,
        long? Version = null
    ) : ICommand<ReservationCommandResponse>;

    public class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(x => x.Id)
                .GreaterThan(0).WithMessage("Id must be greater than 0");
            RuleFor(x => x.CustomerName)
                .NotEmpty().WithMessage("Customer name is required").When(x => x.CustomerName != null)
                .MaximumLength(200).WithMessage("Customer name must not exceed 200 characters").When(x => x.CustomerName != null);
            RuleFor(x => x.PartySize)
                .GreaterThan(0).WithMessage("Party size must be greater than 0").When(x => x.PartySize != null)
                .LessThanOrEqualTo(50).WithMessage("Party size must not exceed 50").When(x => x.PartySize != null);
            RuleFor(x => x.Notes)
                .MaximumLength(500).WithMessage("Notes must not exceed 500 characters")
                .When(x => x.Notes != null);
            RuleFor(x => x.Status)
                .IsInEnum().WithMessage("Invalid status")
                .When(x => x.Status != null);
        }
    }
    
    public class Handler(IReservationRepository repository, IReservationNotifier notifier)
        : ICommandHandler<Command, ReservationCommandResponse>
    {
        public async Task<ReservationCommandResponse> Handle(Command command, CancellationToken cancellationToken)
        {
            var reservation = await repository.GetByIdAsync(command.Id, cancellationToken);
            
            if (reservation == null)
            {
                return new ReservationCommandResponse(false, null, "Failed to update reservation");
            }
            
            // The caller edited an outdated copy: applying it could undo a newer change.
            if (command.Version.HasValue && command.Version.Value != reservation.Version)
                return new ReservationCommandResponse(false, null, "This reservation was modified by another user. Please refresh and try again.");

            var oldStatus = reservation.Status;

            if (command.PartySize.HasValue)
            {
                reservation.PartySize = command.PartySize.Value;
            }

            if (command.Status.HasValue)
            {
                reservation.Status = command.Status.Value;
            }

            if (command.Notes != null)
            {
                reservation.Notes = command.Notes;
            }

            if (command.CustomerName != null)
            {
                reservation.CustomerName = command.CustomerName;
            }
            
            try
            {
                await repository.SaveChangesAsync(cancellationToken);
            }
            catch (RepositoryConcurrencyException)
            {
                return new ReservationCommandResponse(false, null, "This reservation was modified by another user. Please refresh and try again.");
            }
            
            // The change is committed: notify even if the caller has disconnected.
            notifier.EnqueueStatusChangedAsync(new ReservationStatusChangedNotification(
                reservation.Id,
                reservation.SequenceNumber,
                reservation.CustomerName,
                reservation.PartySize,
                NewStatus: reservation.Status,
                OldStatus: oldStatus,
                CallCount: reservation.CallCount
            ), CancellationToken.None).Forget();

            var counters = (await repository.GetCountersAsync(reservation.EventId, CancellationToken.None))
                .Select(x => new ReservationCounterDto(x.Status, x.Count, x.TotalPeople))
                .ToList();
            
            notifier.EnqueueCountersUpdatedAsync(
                new CountersUpdatedNotification(counters),
                CancellationToken.None).Forget();
            
            return new ReservationCommandResponse(true, ReservationDtoMapper.Map(reservation),
                $"Reservation {reservation.Id} has been updated");
        }
    }
}
