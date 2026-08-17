using Shouldly;
using StaySphere.Domain.Entities;
using StaySphere.Domain.Exceptions;

namespace StaySphere.UnitTests.Domain;

public class RoomTypeInventoryTests
{
    private static RoomTypeInventory CreateLedgerRow(int allotment) =>
        RoomTypeInventory.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DateOnly.FromDateTime(DateTime.Today), allotment);

    [Fact]
    public void Sell_WithinAllotment_Succeeds()
    {
        var inventory = CreateLedgerRow(allotment: 5);

        inventory.Sell(3);

        inventory.Sold.ShouldBe(3);
        inventory.Available.ShouldBe(2);
    }

    [Fact]
    public void Sell_ExceedingAllotment_Throws()
    {
        var inventory = CreateLedgerRow(allotment: 2);
        inventory.Sell(2);

        Should.Throw<DomainException>(() => inventory.Sell(1));
    }

    [Fact]
    public void Release_MoreThanSold_Throws()
    {
        var inventory = CreateLedgerRow(allotment: 5);
        inventory.Sell(1);

        Should.Throw<DomainException>(() => inventory.Release(2));
    }

    [Fact]
    public void Release_ReturnsInventory()
    {
        var inventory = CreateLedgerRow(allotment: 5);
        inventory.Sell(3);

        inventory.Release(3);

        inventory.Sold.ShouldBe(0);
        inventory.Available.ShouldBe(5);
    }

    [Fact]
    public void AdjustAllotment_BelowNegative_Throws()
    {
        var inventory = CreateLedgerRow(allotment: 2);

        Should.Throw<DomainException>(() => inventory.AdjustAllotment(-3));
    }

    [Fact]
    public void AdjustAllotment_CanGoBelowSold_ForOutOfOrderRoom()
    {
        // An already-sold room breaking is a legitimate overbooked state the domain must be able
        // to represent, not refuse — see RoomTypeInventory.AdjustAllotment's doc comment.
        var inventory = CreateLedgerRow(allotment: 3);
        inventory.Sell(3);

        inventory.AdjustAllotment(-1);

        inventory.Allotment.ShouldBe(2);
        inventory.Available.ShouldBe(-1);
    }
}
