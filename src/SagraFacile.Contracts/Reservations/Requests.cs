using SagraFacile.Domain.Features.Reservations;

namespace SagraFacile.Contracts.Reservations;

public record CallAndSeatRequest(int EventId, int SequenceNumber);

public record CallReservationRequest(string CalledBy = "Receptionist", string? Notes = null);

public record CreateReservationRequest(
    int EventId,
    string CustomerName,
    int PartySize,
    string? Notes = null,
    bool PartyComplete = false
);

/// <summary>
/// Null fields are left unchanged. Version is the one the caller read: if the reservation has changed
/// since then the edit is rejected. Without it, the last write wins.
/// </summary>
public record EditReservationRequest(
    string? CustomerName,
    int? PartySize,
    string? Notes,
    ReservationStatus? Status = null,
    long? Version = null);
