using Shouldly;
using StaySphere.Domain.Common;
using StaySphere.Domain.Entities;
using StaySphere.Domain.Enums;
using StaySphere.Domain.Exceptions;

namespace StaySphere.UnitTests.Domain;

public class FolioTests
{
    [Fact]
    public void TotalCharges_SumsAcrossMultipleCharges()
    {
        var folio = Folio.Open(Guid.NewGuid(), Guid.NewGuid(), "EUR");
        folio.AddCharge(FolioCharge.Create(folio.Id, FolioChargeType.RoomNight, "Night 1", new Money(100m, "EUR")));
        folio.AddCharge(FolioCharge.Create(folio.Id, FolioChargeType.CityTax, "City tax", new Money(5m, "EUR")));

        folio.TotalCharges().Amount.ShouldBe(105m);
    }

    [Fact]
    public void AddCharge_AfterClose_Throws()
    {
        var folio = Folio.Open(Guid.NewGuid(), Guid.NewGuid(), "EUR");
        folio.Close();

        Should.Throw<DomainException>(() =>
            folio.AddCharge(FolioCharge.Create(folio.Id, FolioChargeType.Minibar, "Snack", new Money(5m, "EUR"))));
    }

    [Fact]
    public void Close_Twice_Throws()
    {
        var folio = Folio.Open(Guid.NewGuid(), Guid.NewGuid(), "EUR");
        folio.Close();

        Should.Throw<DomainException>(folio.Close);
    }

    [Fact]
    public void TotalCharges_WithNoCharges_IsZero()
    {
        var folio = Folio.Open(Guid.NewGuid(), Guid.NewGuid(), "EUR");

        folio.TotalCharges().Amount.ShouldBe(0m);
    }
}
