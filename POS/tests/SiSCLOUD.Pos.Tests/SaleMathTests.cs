using SiSCLOUD.Pos.Domain;

namespace SiSCLOUD.Pos.Tests;

public class SaleMathTests
{
    [Fact]
    public void Ticket_splits_vat_and_keeps_cents()
    {
        var result = SaleMath.Calculate(
        [
            new LineCalcInput(2, 10m, 0, 21),
            new LineCalcInput(1, 5m, 10, 10.5m)
        ], 10);

        Assert.Equal(24.50m, result.Subtotal);
        Assert.Equal(0.50m, result.LineDiscount);
        Assert.Equal(2.45m, result.TicketDiscount);
        Assert.Equal(22.05m, result.Total);
        Assert.Equal(3.50m, result.Vat);
        Assert.Equal(22.05m, result.Lines.Sum(l => l.Net + l.Vat));
    }

    [Fact]
    public void Discount_cap_uses_the_smaller_limit()
    {
        Assert.Equal(10m, SaleMath.DiscountCap(10, 30));
        SaleMath.EnsureDiscount(10, 10);
        var error = Assert.Throws<DomainException>(() => SaleMath.EnsureDiscount(11, 10));
        Assert.Contains("tope", error.Message);
    }

    [Fact]
    public void Change_comes_only_from_cash()
    {
        var change = SaleMath.ChangeDue(22.05m,
        [
            new PaymentDraft(PaymentKind.Debito, 20m, null),
            new PaymentDraft(PaymentKind.Efectivo, 5m, null)
        ], false);

        Assert.Equal(2.95m, change);
        Assert.Throws<DomainException>(() => SaleMath.ChangeDue(22.05m, [new PaymentDraft(PaymentKind.Debito, 23m, null)], false));
    }

    [Fact]
    public void Current_account_rejects_change_and_missing_customer()
    {
        Assert.Throws<DomainException>(() => SaleMath.ChangeDue(100m,
        [
            new PaymentDraft(PaymentKind.CuentaCorriente, 100m, null),
            new PaymentDraft(PaymentKind.Efectivo, 1m, null)
        ], true));

        Assert.Throws<DomainException>(() => SaleMath.ChangeDue(100m, [new PaymentDraft(PaymentKind.CuentaCorriente, 100m, null)], false));
        Assert.Equal(0m, SaleMath.ChangeDue(100m, [new PaymentDraft(PaymentKind.CuentaCorriente, 100m, null)], true));
    }

    [Fact]
    public void Cuit_check_digit_accepts_the_sample_company()
    {
        Assert.True(Documents.IsValidCuit("30712345671"));
        Assert.Equal("30-71234567-1", Documents.NormalizeCuit("30712345671"));
        Assert.False(Documents.IsValidCuit("30712345670"));
    }

    [Fact]
    public void Password_roundtrip()
    {
        var hash = PasswordHasher.Hash("Admin123!");
        Assert.True(PasswordHasher.Verify("Admin123!", hash));
        Assert.False(PasswordHasher.Verify("otra", hash));
    }

    [Fact]
    public void Ticket_text_shows_total_and_non_fiscal_legend()
    {
        var text = TicketFormatter.Format(new TicketModel(
            "La Ben", "La Ben", "30-71234567-1", "Av. San Martín 1200", "Buenos Aires", null,
            "Gracias", "0001-00000001", new DateTime(2026, 12, 3, 15, 40, 0), "Caja 1", "Ana",
            "Consumidor Final", null, null,
            [new TicketLine("Café", 2, 2800, 5600, 0, null)],
            5600, 0, 971.90m, 5600,
            [new TicketPayment("Efectivo", 6000)],
            400, null, false));

        Assert.Contains("TOTAL", text);
        Assert.Contains("5.600,00", text);
        Assert.Contains("Documento no fiscal", text);
        Assert.Contains("0001-00000001", text);
    }

    [Fact]
    public void Bulk_price_uses_percent_or_a_fixed_amount_and_rounds()
    {
        Assert.Equal(3080m, PriceAdjust.Apply(2800m, "10", percent: true, whole: false));
        Assert.Equal(990m, PriceAdjust.Apply(900m, "10", percent: true, whole: false));
        Assert.Equal(3094m, PriceAdjust.Apply(2800m, "10,5", percent: true, whole: false));
        Assert.Equal(994.50m, PriceAdjust.Apply(900m, "10,5", percent: true, whole: false));
        Assert.Equal(995m, PriceAdjust.Apply(900m, "10,5", percent: true, whole: true));
        Assert.Equal(1500m, PriceAdjust.Apply(2800m, "1500", percent: false, whole: false));
        Assert.Equal(11m, PriceAdjust.Apply(10m, "10,5", percent: false, whole: true));
        Assert.Null(PriceAdjust.Apply(10m, "  ", percent: true, whole: false));
        Assert.Throws<DomainException>(() => PriceAdjust.Apply(100m, "-101", percent: true, whole: false));
    }
}
