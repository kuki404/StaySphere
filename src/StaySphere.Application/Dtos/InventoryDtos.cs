using System.ComponentModel.DataAnnotations;

namespace StaySphere.Application.Dtos;

/// <summary>
/// Extends the availability ledger for a room type past however far it currently reaches, and
/// optionally adjusts the allotment of every row (existing or newly created) in the range by
/// Delta — the same operation a manager reaching for "open up more inventory" wants whether the
/// dates already have rows or not.
/// </summary>
public record AdjustAllotmentRequest(
    [Required] Guid PropertyId, [Required] Guid RoomTypeId, [Required] DateOnly FromDate, [Required] DateOnly ToDate, int Delta = 0)
    : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (FromDate > ToDate)
        {
            yield return new ValidationResult("From date must be on or before the to date.", [nameof(FromDate), nameof(ToDate)]);
        }

        if (ToDate.DayNumber - FromDate.DayNumber > 730)
        {
            yield return new ValidationResult("Range cannot exceed 730 days.", [nameof(ToDate)]);
        }
    }
}

public record AdjustAllotmentResultDto(int RowsCreated, int RowsAdjusted);
