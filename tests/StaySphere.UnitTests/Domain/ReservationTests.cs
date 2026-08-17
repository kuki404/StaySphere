using Shouldly;
using StaySphere.Domain.Entities;
using StaySphere.Domain.Exceptions;

namespace StaySphere.UnitTests.Domain;

public class ReservationTests
{
    private static Reservation CreatePending() => Reservation.Create(
        Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
        DateOnly.FromDateTime(DateTime.Today), DateOnly.FromDateTime(DateTime.Today.AddDays(2)), roomCount: 1);

    [Fact]
    public void Create_WithCheckOutBeforeCheckIn_Throws()
    {
        var checkIn = DateOnly.FromDateTime(DateTime.Today.AddDays(2));
        var checkOut = DateOnly.FromDateTime(DateTime.Today);

        Should.Throw<ArgumentException>(() => Reservation.Create(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), checkIn, checkOut, 1));
    }

    [Fact]
    public void Create_WithZeroRoomCount_Throws()
    {
        var checkIn = DateOnly.FromDateTime(DateTime.Today);
        var checkOut = DateOnly.FromDateTime(DateTime.Today.AddDays(1));

        Should.Throw<ArgumentOutOfRangeException>(() => Reservation.Create(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), checkIn, checkOut, 0));
    }

    [Fact]
    public void CheckIn_WithoutConfirming_Throws()
    {
        var reservation = CreatePending();

        Should.Throw<DomainException>(reservation.CheckIn);
    }

    [Fact]
    public void CheckIn_AfterConfirm_Succeeds()
    {
        var reservation = CreatePending();
        reservation.Confirm();

        reservation.CheckIn();

        reservation.Status.ShouldBe(StaySphere.Domain.Enums.ReservationStatus.CheckedIn);
    }

    [Fact]
    public void CheckOut_WithoutCheckingIn_Throws()
    {
        var reservation = CreatePending();
        reservation.Confirm();

        Should.Throw<DomainException>(reservation.CheckOut);
    }

    [Fact]
    public void Cancel_AfterCheckOut_Throws()
    {
        var reservation = CreatePending();
        reservation.Confirm();
        reservation.CheckIn();
        reservation.CheckOut();

        Should.Throw<DomainException>(reservation.Cancel);
    }

    [Fact]
    public void MarkNoShow_WithoutConfirming_Throws()
    {
        var reservation = CreatePending();

        Should.Throw<DomainException>(reservation.MarkNoShow);
    }

    [Fact]
    public void NightCount_ForTwoNightStay_IsTwo()
    {
        var reservation = CreatePending();

        reservation.NightCount.ShouldBe(2);
    }

    [Fact]
    public void ConfirmationCode_IsGeneratedWithPrefix()
    {
        var reservation = CreatePending();

        reservation.ConfirmationCode.ShouldStartWith("SS-");
        reservation.ConfirmationCode.Length.ShouldBe(9);
    }
}
