using System.Globalization;
using System.Text;

namespace SiSCLOUD.Pos.Domain;

public sealed record TicketLine(string Name, decimal Quantity, decimal UnitPrice, decimal Total, decimal DiscountPercent, string? Note);

public sealed record TicketPayment(string Name, decimal Amount);

public sealed record TicketModel(
    string TradeName,
    string LegalName,
    string Cuit,
    string Address,
    string? City,
    string? Phone,
    string Footer,
    string Number,
    DateTime When,
    string Terminal,
    string Cashier,
    string Customer,
    string? CustomerDocument,
    string? Table,
    IReadOnlyList<TicketLine> Lines,
    decimal Subtotal,
    decimal Discount,
    decimal Vat,
    decimal Total,
    IReadOnlyList<TicketPayment> Payments,
    decimal Change,
    string? Note,
    bool IsRefund);

public sealed record KitchenLine(string Name, decimal Quantity, string? Note);

public sealed record KitchenModel(
    string TradeName,
    string? Table,
    DateTime When,
    string Cashier,
    IReadOnlyList<KitchenLine> Lines);

public static class TicketFormatter
{
    public const int Width = 42;

    public static string Format(TicketModel ticket)
    {
        var text = new StringBuilder();
        Center(text, ticket.TradeName.ToUpper(Money.Culture));
        if (!string.IsNullOrWhiteSpace(ticket.LegalName) && !string.Equals(ticket.LegalName, ticket.TradeName, StringComparison.OrdinalIgnoreCase))
            Center(text, ticket.LegalName);
        if (!string.IsNullOrWhiteSpace(ticket.Cuit))
            Center(text, $"CUIT {ticket.Cuit}");
        if (!string.IsNullOrWhiteSpace(ticket.Address))
            Center(text, ticket.Address);
        if (!string.IsNullOrWhiteSpace(ticket.City))
            Center(text, ticket.City);
        if (!string.IsNullOrWhiteSpace(ticket.Phone))
            Center(text, ticket.Phone);
        Rule(text);
        Center(text, ticket.IsRefund ? "DEVOLUCIÓN" : "TICKET");
        Line(text, "Nro", ticket.Number);
        Line(text, "Fecha", ticket.When.ToString("dd/MM/yyyy HH:mm", Money.Culture));
        Line(text, "Caja", ticket.Terminal);
        Line(text, "Cajero", ticket.Cashier);
        if (!string.IsNullOrWhiteSpace(ticket.Table))
            Line(text, "Mesa", ticket.Table);
        Line(text, "Cliente", ticket.Customer);
        if (!string.IsNullOrWhiteSpace(ticket.CustomerDocument))
            Line(text, "Doc", ticket.CustomerDocument);
        Rule(text);
        foreach (var line in ticket.Lines)
        {
            var qty = Money.Qty(line.Quantity);
            var label = $"{qty} x {line.Name}";
            if (line.DiscountPercent > 0)
                label += $" (-{line.DiscountPercent:0.##}%)";
            text.AppendLine(Fit(label, Money.Format(line.Total)));
            if (!string.IsNullOrWhiteSpace(line.Note))
                text.AppendLine(Clip("  " + line.Note));
        }

        Rule(text);
        Line(text, "Subtotal", Money.Format(ticket.Subtotal));
        if (ticket.Discount != 0)
            Line(text, "Descuento", Money.Format(-ticket.Discount));
        Line(text, "IVA contenido", Money.Format(ticket.Vat));
        text.AppendLine(Fit("TOTAL", Money.Format(ticket.Total)));
        if (ticket.Payments.Count > 0)
        {
            Rule(text);
            foreach (var payment in ticket.Payments)
                Line(text, payment.Name, Money.Format(payment.Amount));
            if (ticket.Change > 0)
                Line(text, "Vuelto", Money.Format(ticket.Change));
        }

        if (!string.IsNullOrWhiteSpace(ticket.Note))
        {
            Rule(text);
            text.AppendLine(Clip(ticket.Note));
        }

        Rule(text);
        foreach (var row in Wrap(string.IsNullOrWhiteSpace(ticket.Footer) ? "Gracias por su compra" : ticket.Footer))
            Center(text, row);
        Center(text, "Documento no fiscal");
        Center(text, "IVA incluido en los precios");
        return text.ToString().TrimEnd() + Environment.NewLine;
    }

    public static string FormatKitchen(KitchenModel model)
    {
        var text = new StringBuilder();
        Center(text, "COMANDA");
        Center(text, model.TradeName);
        Rule(text);
        Line(text, "Hora", model.When.ToString("HH:mm", CultureInfo.GetCultureInfo("es-AR")));
        Line(text, "Mozo", model.Cashier);
        Line(text, "Mesa", string.IsNullOrWhiteSpace(model.Table) ? "Mostrador" : model.Table);
        Rule(text);
        foreach (var line in model.Lines)
        {
            text.AppendLine(Clip($"{Money.Qty(line.Quantity)}  {line.Name}"));
            if (!string.IsNullOrWhiteSpace(line.Note))
                text.AppendLine(Clip("   " + line.Note));
        }

        Rule(text);
        return text.ToString().TrimEnd() + Environment.NewLine;
    }

    private static void Line(StringBuilder text, string label, string value) => text.AppendLine(Fit(label, value));

    private static void Rule(StringBuilder text) => text.AppendLine(new string('-', Width));

    private static void Center(StringBuilder text, string value)
    {
        foreach (var row in Wrap(value))
        {
            var trimmed = row.Length > Width ? row[..Width] : row;
            var pad = Math.Max(0, (Width - trimmed.Length) / 2);
            text.AppendLine(new string(' ', pad) + trimmed);
        }
    }

    private static string Fit(string left, string right)
    {
        left = left.Trim();
        right = right.Trim();
        if (left.Length + right.Length + 1 <= Width)
            return left + new string(' ', Width - left.Length - right.Length) + right;

        var room = Math.Max(0, Width - right.Length - 1);
        var cut = left.Length <= room ? left : left[..room];
        return cut + " " + right;
    }

    private static string Clip(string value) => value.Length <= Width ? value : value[..Width];

    private static IEnumerable<string> Wrap(string value)
    {
        var words = value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            yield return "";
            yield break;
        }

        var line = words[0];
        for (var i = 1; i < words.Length; i++)
        {
            if (line.Length + 1 + words[i].Length <= Width)
                line += " " + words[i];
            else
            {
                yield return line;
                line = words[i];
            }
        }

        yield return line;
    }
}
