using Shouldly;
using StaySphere.Domain.Entities;
using StaySphere.Domain.Exceptions;

namespace StaySphere.UnitTests.Domain;

public class ShiftTests
{
    private static readonly DateTime BaseStart = new(2026, 8, 17, 9, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Create_WithEndBeforeStart_Throws()
    {
        Should.Throw<ArgumentException>(() => Shift.Create(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), BaseStart.AddHours(8), BaseStart, "Receptionist"));
    }

    [Fact]
    public void Create_LongerThanMaxHours_Throws()
    {
        Should.Throw<DomainException>(() => Shift.Create(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), BaseStart, BaseStart.AddHours(Shift.MaxShiftHours + 1), "Receptionist"));
    }

    [Fact]
    public void OverlapsWith_OverlappingRange_ReturnsTrue()
    {
        var shift = Shift.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), BaseStart, BaseStart.AddHours(8), "Receptionist");

        shift.OverlapsWith(BaseStart.AddHours(4), BaseStart.AddHours(12)).ShouldBeTrue();
    }

    [Fact]
    public void OverlapsWith_AdjacentRange_ReturnsFalse()
    {
        var shift = Shift.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), BaseStart, BaseStart.AddHours(8), "Receptionist");

        shift.OverlapsWith(BaseStart.AddHours(8), BaseStart.AddHours(16)).ShouldBeFalse();
    }

    [Fact]
    public void RestHoursBefore_ComputesGapCorrectly()
    {
        var shift = Shift.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), BaseStart, BaseStart.AddHours(8), "Receptionist");

        var restHours = shift.RestHoursBefore(BaseStart.AddHours(8 + 10));

        restHours.ShouldBe(10);
    }

    [Fact]
    public void Complete_WithoutStarting_Throws()
    {
        var shift = Shift.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), BaseStart, BaseStart.AddHours(8), "Receptionist");

        Should.Throw<DomainException>(shift.Complete);
    }

    [Fact]
    public void Start_ThenComplete_Succeeds()
    {
        var shift = Shift.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), BaseStart, BaseStart.AddHours(8), "Receptionist");

        shift.Start();
        shift.Complete();

        shift.Status.ShouldBe(StaySphere.Domain.Enums.ShiftStatus.Completed);
    }
}
