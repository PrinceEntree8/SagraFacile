using SagraFacile.Contracts.Reservations;
using SagraFacile.Domain.Features.Reservations;

namespace SagraFacile.WebClient.Feature.Reservation;

public sealed record EditReservationModel
{
    public int Id { get; init; }
    public string CustomerName { get; set; } = string.Empty;
    public int PartySize { get; set; }
    public string Notes { get; set; } = string.Empty;
    public string Status { get; set; } = "Waiting";

    public static EditReservationModel From(ReservationDto reservation) => new()
    {
        Id = reservation.Id,
        CustomerName = reservation.CustomerName,
        PartySize = reservation.PartySize,
        Notes = reservation.Notes ?? string.Empty,
        Status = reservation.Status
    };

    /// <summary>Sends only the fields the user changed, with the version they were read from.</summary>
    public EditReservationRequest ToRequest(ReservationDto original) => new(
        CustomerName: CustomerName == original.CustomerName ? null : CustomerName,
        PartySize: PartySize == original.PartySize ? null : PartySize,
        Notes: Notes == (original.Notes ?? string.Empty) ? null : Notes,
        Status: Status == original.Status ? null : Enum.Parse<ReservationStatus>(Status),
        Version: original.Version);
}