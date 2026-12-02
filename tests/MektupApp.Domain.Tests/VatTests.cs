using MektupApp.Domain.Common;
using MektupApp.Domain.Letters;

namespace MektupApp.Domain.Tests;

public class VatTests
{
    [Theory]
    [InlineData(0, 290, 0)]
    [InlineData(0.20, 290, 58)]
    [InlineData(0.20, 312.45, 62.49)]   // 62,49 (kuruşa yuvarlanır)
    [InlineData(0.20, 0, 0)]
    [InlineData(0.10, 33.35, 3.34)]     // 3,335 → 3,34
    public void Vat_is_calculated_and_rounded_to_kurus(decimal rate, decimal amount, decimal expected) =>
        Assert.Equal(expected, new PriceList { VatRate = rate }.VatFor(amount));

    [Theory]
    [InlineData(-0.01)]
    [InlineData(1.01)]
    public void Vat_rate_must_be_between_0_and_100_percent(decimal rate) =>
        Assert.Throws<DomainException>(() => new PriceList { VatRate = rate }.Validate());

    [Theory]
    [InlineData(0, false)]
    [InlineData(0.30, true)]
    public void Mobile_payment_is_offered_only_with_a_surcharge(decimal rate, bool offered) =>
        Assert.Equal(offered, new PriceList { MobilePaymentSurchargeRate = rate }.MobilePaymentOffered);
}
