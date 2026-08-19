using Microsoft.Extensions.Logging;

namespace StaySphere.Infrastructure.Observability;

/// <summary>
/// Source-generated logging for the hot paths — booking creation and payment capture, both called
/// on every guest-facing write, unlike GlobalExceptionHandler's rare-error-branch LogError, which
/// stays as plain interpolated logging per dotnet-observability's guidance. Interpolated-string
/// logging allocates and formats even when the log level is disabled; these compile-time-checked
/// templates skip that cost.
/// </summary>
public static partial class Log
{
    [LoggerMessage(Level = LogLevel.Information,
        Message = "Reservation {ReservationId} created for property {PropertyId}, room type {RoomTypeId}, {NightCount} nights.")]
    public static partial void ReservationCreated(this ILogger logger, Guid reservationId, Guid propertyId, Guid roomTypeId, int nightCount);

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "Reservation request rejected: property {PropertyId}, room type {RoomTypeId} not fully available for the requested range.")]
    public static partial void ReservationRejectedNotAvailable(this ILogger logger, Guid propertyId, Guid roomTypeId);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Payment {PaymentId} captured on folio {FolioId}: {Amount} {Currency}.")]
    public static partial void PaymentCaptured(this ILogger logger, Guid paymentId, Guid folioId, decimal amount, string currency);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Payment declined on folio {FolioId}: {Reason}")]
    public static partial void PaymentDeclined(this ILogger logger, Guid folioId, string reason);

    [LoggerMessage(Level = LogLevel.Error, Message = "Payment gateway timeout on folio {FolioId}, idempotency key {IdempotencyKey}.")]
    public static partial void PaymentGatewayTimeout(this ILogger logger, Guid folioId, string idempotencyKey);
}
