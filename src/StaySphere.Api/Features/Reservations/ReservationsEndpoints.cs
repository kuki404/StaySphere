namespace StaySphere.Api.Features.Reservations;

public static class ReservationsEndpoints
{
    public static void MapReservations(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/reservations");

        group.MapCreateReservation();
        group.MapListReservations();
        group.MapGetAvailability();
        group.MapGetFrontDeskSummary();
        group.MapGetReservation();
        group.MapConfirmReservation();
        group.MapCheckInReservation();
        group.MapCheckOutReservation();
        group.MapCancelReservation();
        group.MapAssignRoom();
    }
}
