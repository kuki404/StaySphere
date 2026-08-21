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

    /// <summary>
    /// Regression test for a real bug: AdvanceHousekeeping had no transition out of Inspected, so
    /// a room that reached the end of the cycle was permanently stuck — proven live against the
    /// running app, where every one of the four possible next-status calls from Inspected returned
    /// 409. The fix adds an explicit Inspected -> Dirty reset (new guest checked into/used the room)
    /// without opening up arbitrary backward jumps.
    /// </summary>
    [Fact]
    public void AdvanceHousekeeping_FullCycle_WrapsAroundFromInspectedToDirty()
    {
        var room = CreateRoom();

        room.AdvanceHousekeeping(HousekeepingStatus.Cleaning);
        room.AdvanceHousekeeping(HousekeepingStatus.Clean);
        room.AdvanceHousekeeping(HousekeepingStatus.Inspected);
        room.AdvanceHousekeeping(HousekeepingStatus.Dirty);

        room.HousekeepingStatus.ShouldBe(HousekeepingStatus.Dirty);

        // And the room is fully usable again — not stuck a second time.
        room.AdvanceHousekeeping(HousekeepingStatus.Cleaning);
        room.HousekeepingStatus.ShouldBe(HousekeepingStatus.Cleaning);
    }

    [Fact]
    public void AdvanceHousekeeping_FromCleaningToDirty_Succeeds()
    {
        var room = CreateRoom();
        room.AdvanceHousekeeping(HousekeepingStatus.Cleaning);

        room.AdvanceHousekeeping(HousekeepingStatus.Dirty);

        room.HousekeepingStatus.ShouldBe(HousekeepingStatus.Dirty);
    }

    [Fact]
    public void AdvanceHousekeeping_FromCleanToDirty_StillThrows()
    {
        // Only Inspected and Cleaning reset to Dirty — Clean is not an explicitly allowed reset
        // point, so this must remain rejected rather than silently becoming a third escape hatch.
        var room = CreateRoom();
        room.AdvanceHousekeeping(HousekeepingStatus.Cleaning);
        room.AdvanceHousekeeping(HousekeepingStatus.Clean);

        Should.Throw<DomainException>(() => room.AdvanceHousekeeping(HousekeepingStatus.Dirty));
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
