using Shouldly;
using StaySphere.Domain.Common;

namespace StaySphere.UnitTests.Domain;

public class MoneyTests
{
    [Fact]
    public void Add_DifferentCurrencies_Throws()
    {
        var eur = new Money(10m, "EUR");
        var usd = new Money(10m, "USD");

        Should.Throw<InvalidOperationException>(() => _ = eur + usd);
    }

    [Fact]
    public void Add_SameCurrency_SumsAmounts()
    {
        var a = new Money(10m, "EUR");
        var b = new Money(5.50m, "EUR");

        var result = a + b;

        result.Amount.ShouldBe(15.50m);
        result.Currency.ShouldBe("EUR");
    }

    [Fact]
    public void Constructor_WithInvalidCurrencyCode_Throws()
    {
        Should.Throw<ArgumentException>(() => new Money(10m, "EU"));
    }

    [Fact]
    public void Constructor_LowercasesCurrencyToUpper()
    {
        var money = new Money(10m, "eur");

        money.Currency.ShouldBe("EUR");
    }

    [Fact]
    public void GreaterThan_ComparesAmounts()
    {
        var a = new Money(20m, "EUR");
        var b = new Money(10m, "EUR");

        (a > b).ShouldBeTrue();
    }
}
