using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using StaySphere.Api.Extensions;
using StaySphere.Application.Dtos;
using StaySphere.Application.Services;
using StaySphere.Domain.Enums;
using StaySphere.Infrastructure.Persistence;

namespace StaySphere.Api.Features.Payments;

public static class PaymentsEndpoints
{
    public static void MapPayments(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/folios").RequireRateLimiting("payments");

        group.MapGet("/{id:guid}", GetFolio)
            .Produces<FolioDto>()
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status403Forbidden);

        group.MapGet("/by-reservation/{reservationId:guid}", GetFolioByReservation)
            .Produces<FolioDto>()
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status403Forbidden);

        group.MapPost("/{id:guid}/charges", AddCharge)
            .Produces<FolioChargeDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status403Forbidden);

        group.MapPost("/{id:guid}/payments", TakePayment)
            .Produces<PaymentDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status403Forbidden);

        group.MapPost("/payments/{paymentId:guid}/refund", Refund)
            .Produces<PaymentDto>()
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status403Forbidden);
    }

    private static async Task<IResult> GetFolio(
        Guid id, IFolioService service, IAuthorizationService authorizationService, ClaimsPrincipal user, CancellationToken ct)
    {
        var result = await service.GetByIdAsync(id, ct);
        if (!result.Succeeded)
        {
            return result.ToProblem();
        }

        if (!await authorizationService.IsAuthorizedForPropertyAsync(user, result.Value!.PropertyId, StaffRole.Receptionist))
        {
            return TypedResults.Forbid();
        }

        return TypedResults.Ok(result.Value);
    }

    private static async Task<IResult> GetFolioByReservation(
        Guid reservationId, IFolioService service, IAuthorizationService authorizationService, ClaimsPrincipal user, CancellationToken ct)
    {
        var result = await service.GetByReservationIdAsync(reservationId, ct);
        if (!result.Succeeded)
        {
            return result.ToProblem();
        }

        if (!await authorizationService.IsAuthorizedForPropertyAsync(user, result.Value!.PropertyId, StaffRole.Receptionist))
        {
            return TypedResults.Forbid();
        }

        return TypedResults.Ok(result.Value);
    }

    private static async Task<IResult> AddCharge(
        Guid id, AddChargeRequest request, IFolioService service,
        IAuthorizationService authorizationService, ClaimsPrincipal user, StaySphereDbContext db, CancellationToken ct)
    {
        if (id != request.FolioId)
        {
            return TypedResults.BadRequest(new { error = "Route folio id and body folio id must match." });
        }

        if (!await IsAuthorizedForFolioAsync(db, authorizationService, user, id, StaffRole.Receptionist, ct))
        {
            return TypedResults.Forbid();
        }

        var result = await service.AddChargeAsync(request, ct);
        return result.Succeeded ? TypedResults.Created($"/api/folios/{id}/charges/{result.Value!.Id}", result.Value) : result.ToProblem();
    }

    private static async Task<IResult> TakePayment(
        Guid id, TakePaymentRequest request, HttpRequest httpRequest, IFolioService service,
        IAuthorizationService authorizationService, ClaimsPrincipal user, StaySphereDbContext db, CancellationToken ct)
    {
        if (id != request.FolioId)
        {
            return TypedResults.BadRequest(new { error = "Route folio id and body folio id must match." });
        }

        if (!await IsAuthorizedForFolioAsync(db, authorizationService, user, id, StaffRole.Receptionist, ct))
        {
            return TypedResults.Forbid();
        }

        var idempotencyKey = httpRequest.Headers["Idempotency-Key"].FirstOrDefault() ?? string.Empty;
        var result = await service.TakePaymentAsync(request, idempotencyKey, ct);
        return result.Succeeded ? TypedResults.Created($"/api/folios/{id}/payments/{result.Value!.Id}", result.Value) : result.ToProblem();
    }

    private static async Task<IResult> Refund(
        Guid paymentId, RefundRequest request, IFolioService service,
        IAuthorizationService authorizationService, ClaimsPrincipal user, StaySphereDbContext db, CancellationToken ct)
    {
        var folioId = await db.Payments.AsNoTracking().Where(p => p.Id == paymentId).Select(p => p.FolioId).FirstOrDefaultAsync(ct);
        if (folioId == Guid.Empty)
        {
            return TypedResults.NotFound(new { error = "Payment not found." });
        }

        // Accountant minimum — a refund is a financial correction, one tier above what a
        // Receptionist can do for a routine charge/payment.
        if (!await IsAuthorizedForFolioAsync(db, authorizationService, user, folioId, StaffRole.Accountant, ct))
        {
            return TypedResults.Forbid();
        }

        var result = await service.RefundAsync(paymentId, request.Amount, ct);
        return result.Succeeded ? TypedResults.Ok(result.Value) : result.ToProblem();
    }

    private static async Task<bool> IsAuthorizedForFolioAsync(
        StaySphereDbContext db, IAuthorizationService authorizationService, ClaimsPrincipal user,
        Guid folioId, StaffRole minimumRole, CancellationToken ct)
    {
        var propertyId = await db.Folios.AsNoTracking()
            .Where(f => f.Id == folioId)
            .Join(db.Reservations, f => f.ReservationId, r => r.Id, (f, r) => r.PropertyId)
            .FirstOrDefaultAsync(ct);

        return propertyId != Guid.Empty && await authorizationService.IsAuthorizedForPropertyAsync(user, propertyId, minimumRole);
    }
}
