using System.Globalization;

namespace SiSCLOUD.Pos.Domain;

public static class Money
{
    public static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("es-AR");

    public static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    public static string Format(decimal value) => value.ToString("C2", Culture);

    public static string Qty(decimal value) => value.ToString("0.###", Culture);

    public static bool TryParse(string? text, out decimal value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var cleaned = text.Trim().Replace("$", "").Trim();
        return decimal.TryParse(cleaned, NumberStyles.Number, Culture, out value)
            || decimal.TryParse(cleaned, NumberStyles.Number, CultureInfo.InvariantCulture, out value);
    }
}
