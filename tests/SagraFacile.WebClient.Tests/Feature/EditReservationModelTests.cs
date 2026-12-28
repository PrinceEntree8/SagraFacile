using SagraFacile.Contracts.Reservations;
using SagraFacile.Domain.Features.Reservations;
using SagraFacile.WebClient.Feature.Reservation;

namespace SagraFacile.WebClient.Tests.Feature;

public class EditReservationModelTests
{
    private static readonly ReservationDto Original = new(
        1, 7, "Mario", 4, "Waiting", null, DateTime.UtcNow, null, null, 0, TimeSpan.Zero, null, Version: 5);

    [Fact]
    public void ToRequest_OnlyNotesChanged_DoesNotSendTheStatus()
    {
        var model = EditReservationModel.From(Original);
        model.Notes = "Terrace";

        Assert.Equal(new EditReservationRequest(null, null, "Terrace", null, 5), model.ToRequest(Original));
    }

    [Fact]
    public void ToRequest_AllFieldsChanged_SendsThemAll()
    {
        var model = EditReservationModel.From(Original);
        model.CustomerName = "Luigi";
        model.PartySize = 6;
        model.Notes = "Terrace";
        model.Status = "Voided";

        Assert.Equal(
            new EditReservationRequest("Luigi", 6, "Terrace", ReservationStatus.Voided, 5),
            model.ToRequest(Original));
    }
}
