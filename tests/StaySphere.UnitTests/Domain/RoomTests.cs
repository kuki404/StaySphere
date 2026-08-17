using Shouldly;
using StaySphere.Domain.Entities;
using StaySphere.Domain.Enums;
using StaySphere.Domain.Exceptions;

namespace StaySphere.UnitTests.Domain;

public class RoomTests
{
    private static Room CreateRoom() => Room.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "101", floor: 1);

    [Fact]
    public void AdvanceHousekeeping_SkippingAStep_Throws()
    {
        var room = CreateRoom();

        Should.Throw<DomainException>(() => room.AdvanceHousekeeping(HousekeepingStatus.Clean));
    }

    [Fact]
    public void AdvanceHousekeeping_FullSequence_Succeeds()
    {
        var room = CreateRoom();

        room.AdvanceHousekeeping(HousekeepingStatus.Cleaning);
        room.AdvanceHousekeeping(HousekeepingStatus.Clean);
        room.AdvanceHousekeeping(HousekeepingStatus.Inspected);

        room.HousekeepingStatus.ShouldBe(HousekeepingStatus.Inspected);
    }

    [Fact]
    public void MarkDirtyAfterCheckout_ResetsFromAnyStatus()
    {
        var room = CreateRoom();
        room.AdvanceHousekeeping(HousekeepingStatus.Cleaning);
        room.AdvanceHousekeeping(HousekeepingStatus.Clean);
        room.AdvanceHousekeeping(HousekeepingStatus.Inspected);

        room.MarkDirtyAfterCheckout();

        room.HousekeepingStatus.ShouldBe(HousekeepingStatus.Dirty);
    }

    [Fact]
    public void SetOutOfOrder_WithoutReason_Throws()
    {
        var room = CreateRoom();

        Should.Throw<DomainException>(() => room.SetOutOfOrder(true));
    }

    [Fact]
    public void SetOutOfOrder_WithReason_Succeeds()
    {
        var room = CreateRoom();

        room.SetOutOfOrder(true, "Broken AC unit");

        room.IsOutOfOrder.ShouldBeTrue();
        room.OutOfOrderReason.ShouldBe("Broken AC unit");
    }
}
