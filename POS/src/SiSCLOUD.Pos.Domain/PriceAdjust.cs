namespace SiSCLOUD.Pos.Domain;

public static class PriceAdjust
{
    public static decimal? Apply(decimal current, string? input, bool percent, bool whole)
    {
        if (string.IsNullOrWhiteSpace(input))
            return null;

        var text = input.Trim().TrimEnd('%').Trim();
        if (!Money.TryParse(text, out var value))
            throw new DomainException("Hay un importe que no se puede leer.");

        var next = percent ? current * (1m + value / 100m) : value;
        if (next < 0)
            throw new DomainException("El precio o el costo no puede quedar negativo.");

        return whole
            ? Math.Round(next, 0, MidpointRounding.AwayFromZero)
            : Money.Round(next);
    }
}
