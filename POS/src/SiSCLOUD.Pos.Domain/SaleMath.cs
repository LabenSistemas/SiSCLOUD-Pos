namespace SiSCLOUD.Pos.Domain;

public sealed record PaymentDraft(PaymentKind Kind, decimal Amount, string? Reference);

public sealed record LineCalcInput(decimal Quantity, decimal UnitPrice, decimal DiscountPercent, decimal VatRate);

public sealed record LineCalcResult(
    decimal Gross,
    decimal Discount,
    decimal Subtotal,
    decimal TicketShare,
    decimal Payable,
    decimal Net,
    decimal Vat);

public sealed record TicketCalcResult(
    IReadOnlyList<LineCalcResult> Lines,
    decimal Subtotal,
    decimal LineDiscount,
    decimal TicketDiscount,
    decimal Vat,
    decimal Total);

public static class SaleMath
{
    public static decimal DiscountCap(decimal productCap, decimal terminalCap) =>
        Math.Min(Math.Clamp(productCap, 0, 100), Math.Clamp(terminalCap, 0, 100));

    public static void EnsureDiscount(decimal percent, decimal cap)
    {
        if (percent < 0 || percent > 100)
            throw new DomainException("El descuento tiene que estar entre 0 y 100.");

        if (percent > cap + 0.0001m)
            throw new DomainException($"El descuento supera el tope de {cap:0.##}%.");
    }

    public static TicketCalcResult Calculate(IReadOnlyList<LineCalcInput> lines, decimal ticketDiscountPercent)
    {
        if (ticketDiscountPercent < 0 || ticketDiscountPercent > 100)
            throw new DomainException("El descuento del ticket tiene que estar entre 0 y 100.");

        if (ticketDiscountPercent > 0 && lines.Any(l => l.Quantity < 0))
            throw new DomainException("No se puede descontar el ticket si hay cantidades negativas.");

        var built = new List<(decimal Gross, decimal Discount, decimal Subtotal, decimal VatRate)>(lines.Count);
        foreach (var line in lines)
        {
            if (line.Quantity == 0)
                throw new DomainException("La cantidad no puede ser cero.");
            if (line.UnitPrice < 0)
                throw new DomainException("El precio no puede ser negativo.");
            if (line.DiscountPercent < 0 || line.DiscountPercent > 100)
                throw new DomainException("El descuento de la línea tiene que estar entre 0 y 100.");
            if (line.Quantity < 0 && line.DiscountPercent > 0)
                throw new DomainException("Una devolución de línea no lleva descuento.");

            var gross = Money.Round(line.Quantity * line.UnitPrice);
            var discount = Money.Round(gross * line.DiscountPercent / 100m);
            built.Add((gross, discount, gross - discount, line.VatRate));
        }

        var subtotal = built.Sum(x => x.Subtotal);
        var lineDiscount = built.Sum(x => x.Discount);
        var ticketDiscount = subtotal == 0 ? 0 : Money.Round(subtotal * ticketDiscountPercent / 100m);
        var shares = Allocate(built.Select(x => x.Subtotal).ToList(), ticketDiscount);

        var results = new List<LineCalcResult>(built.Count);
        decimal vat = 0;
        for (var i = 0; i < built.Count; i++)
        {
            var payable = built[i].Subtotal - shares[i];
            var (net, lineVat) = SplitVat(payable, built[i].VatRate);
            vat += lineVat;
            results.Add(new LineCalcResult(built[i].Gross, built[i].Discount, built[i].Subtotal, shares[i], payable, net, lineVat));
        }

        return new TicketCalcResult(results, subtotal, lineDiscount, ticketDiscount, vat, subtotal - ticketDiscount);
    }

    public static (decimal Net, decimal Vat) SplitVat(decimal grossWithVat, decimal vatRate)
    {
        if (vatRate <= 0)
            return (grossWithVat, 0);

        var net = Money.Round(grossWithVat / (1 + vatRate / 100m));
        return (net, grossWithVat - net);
    }

    public static decimal[] Allocate(IReadOnlyList<decimal> bases, decimal amount)
    {
        var result = new decimal[bases.Count];
        if (bases.Count == 0 || amount == 0)
            return result;

        var sum = bases.Sum();
        if (sum == 0)
            return result;

        var assigned = 0m;
        for (var i = 0; i < bases.Count - 1; i++)
        {
            result[i] = Money.Round(amount * bases[i] / sum);
            assigned += result[i];
        }

        result[^1] = amount - assigned;
        return result;
    }

    public static decimal ChangeDue(decimal total, IReadOnlyList<PaymentDraft> payments, bool allowCurrentAccount)
    {
        if (total <= 0)
            throw new DomainException("El total tiene que ser mayor a cero.");
        if (payments.Count == 0)
            throw new DomainException("Agregá al menos un medio de pago.");
        if (payments.Any(p => p.Amount <= 0))
            throw new DomainException("Cada pago tiene que ser mayor a cero.");

        var hasAccount = payments.Any(p => p.Kind == PaymentKind.CuentaCorriente);
        if (hasAccount && !allowCurrentAccount)
            throw new DomainException("Elegí un cliente con cuenta corriente habilitada.");

        var other = payments.Where(p => p.Kind != PaymentKind.Efectivo).Sum(p => p.Amount);
        var cash = payments.Where(p => p.Kind == PaymentKind.Efectivo).Sum(p => p.Amount);
        if (other - total > 0.001m)
            throw new DomainException("Los pagos que no son efectivo no pueden superar el total.");
        if (cash + other + 0.001m < total)
            throw new DomainException("El pago no cubre el total.");

        var change = Money.Round(cash + other - total);
        if (hasAccount && change > 0)
            throw new DomainException("La cuenta corriente no se combina con vuelto. Cubrí el total justo.");

        return change;
    }
}
