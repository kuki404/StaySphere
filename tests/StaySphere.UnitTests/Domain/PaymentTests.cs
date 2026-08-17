using Shouldly;
using StaySphere.Domain.Common;
using StaySphere.Domain.Entities;
using StaySphere.Domain.Enums;
using StaySphere.Domain.Exceptions;

namespace StaySphere.UnitTests.Domain;

public class PaymentTests
{
    private static Payment CreateCapturedPayment(decimal amount = 100m)
    {
        var payment = Payment.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), new Money(amount, "EUR"), PaymentMethod.Card, Guid.NewGuid().ToString());
        payment.MarkCaptured("sim_ref_1", "4242", "Visa");
        return payment;
    }

    [Fact]
    public void Refund_ExceedingCapturedAmount_Throws()
    {
        var payment = CreateCapturedPayment(100m);

        Should.Throw<DomainException>(() => payment.Refund(new Money(150m, "EUR")));
    }

    [Fact]
    public void Refund_FullAmount_MarksRefunded()
    {
        var payment = CreateCapturedPayment(100m);

        payment.Refund(new Money(100m, "EUR"));

        payment.Status.ShouldBe(PaymentStatus.Refunded);
        payment.RefundedAmount.Amount.ShouldBe(100m);
    }

    [Fact]
    public void Refund_PartialAmount_KeepsCapturedStatus()
    {
        var payment = CreateCapturedPayment(100m);

        payment.Refund(new Money(40m, "EUR"));

        payment.Status.ShouldBe(PaymentStatus.Captured);
        payment.RefundedAmount.Amount.ShouldBe(40m);
    }

    [Fact]
    public void Refund_TwiceExceedingTotal_ThrowsOnSecondCall()
    {
        var payment = CreateCapturedPayment(100m);
        payment.Refund(new Money(60m, "EUR"));

        Should.Throw<DomainException>(() => payment.Refund(new Money(60m, "EUR")));
    }

    [Fact]
    public void Refund_BeforeCapture_Throws()
    {
        var payment = Payment.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), new Money(100m, "EUR"), PaymentMethod.Card, Guid.NewGuid().ToString());

        Should.Throw<DomainException>(() => payment.Refund(new Money(10m, "EUR")));
    }

    [Fact]
    public void CreatePending_WithNonPositiveAmount_Throws()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => Payment.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), new Money(0m, "EUR"), PaymentMethod.Card, Guid.NewGuid().ToString()));
    }
}
