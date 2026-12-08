using Microsoft.EntityFrameworkCore;
using SiSCLOUD.Pos.Domain;
using SiSCLOUD.Pos.Infrastructure.Persistence;

namespace SiSCLOUD.Pos.Infrastructure.Services;

public sealed class CashService
{
    private readonly IDbContextFactory<PosDbContext> _factory;
    private readonly IClock _clock;

    public CashService(IDbContextFactory<PosDbContext> factory, IClock clock)
    {
        _factory = factory;
        _clock = clock;
    }

    public async Task<CashSummary?> CurrentAsync(int terminalId, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var shift = await OpenShiftAsync(db, terminalId, ct);
        return shift is null ? null : await SummarizeAsync(db, shift, ct);
    }

    public async Task<IReadOnlyList<CashMovementRow>> MovementsAsync(int terminalId, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var shift = await OpenShiftAsync(db, terminalId, ct);
        if (shift is null)
            return [];

        var sales = await db.Sales.AsNoTracking().Include(s => s.Payments)
            .Where(s => s.CashShiftId == shift.Id && (s.Status == SaleStatus.Cobrada || s.Status == SaleStatus.Devuelta))
            .ToListAsync(ct);
        var userIds = sales.Select(s => s.ClosedByUserId ?? s.OpenedByUserId).Distinct().ToList();
        var names = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, ct);
        var moves = await db.CashMovements.AsNoTracking().Include(m => m.User)
            .Where(m => m.ShiftId == shift.Id)
            .ToListAsync(ct);

        var entries = new List<(DateTime When, string Concept, decimal Net, string User)>();
        foreach (var sale in sales)
        {
            var net = sale.Payments.Where(p => p.Kind == PaymentKind.Efectivo).Sum(p => p.Amount) - sale.ChangeAmount;
            if (net == 0)
                continue;
            var concept = sale.OriginalSaleId is null
                ? $"Venta {sale.TicketNumber}"
                : $"Devolución {sale.TicketNumber}";
            names.TryGetValue(sale.ClosedByUserId ?? sale.OpenedByUserId, out var cashier);
            entries.Add((sale.ClosedAt ?? sale.OpenedAt, concept, net, cashier ?? ""));
        }

        foreach (var move in moves)
        {
            var net = move.Kind == CashMovementKind.Ingreso ? move.Amount : -move.Amount;
            entries.Add((move.CreatedAt, move.Reason, net, move.User?.DisplayName ?? ""));
        }

        var balance = shift.OpeningAmount;
        var rows = new List<CashMovementRow>
        {
            new(shift.OpenedAt, "Fondo inicial", shift.OpeningAmount == 0 ? null : shift.OpeningAmount, null, balance, shift.OpenedBy?.DisplayName ?? "")
        };
        foreach (var entry in entries.OrderBy(e => e.When).ThenBy(e => e.Concept))
        {
            balance += entry.Net;
            rows.Add(new(
                entry.When,
                entry.Concept,
                entry.Net > 0 ? entry.Net : null,
                entry.Net < 0 ? -entry.Net : null,
                balance,
                entry.User));
        }

        return rows;
    }

    public async Task<CashSummary> OpenAsync(int terminalId, int userId, decimal opening, string? note, CancellationToken ct = default)
    {
        if (opening < 0)
            throw new DomainException("El fondo de apertura no puede ser negativo.");

        await using var db = await _factory.CreateDbContextAsync(ct);
        if (await OpenShiftAsync(db, terminalId, ct) != null)
            throw new DomainException("La caja ya está abierta.");

        var user = await db.Users.FirstAsync(u => u.Id == userId, ct);
        var shift = new CashShift
        {
            TerminalId = terminalId,
            OpenedByUserId = userId,
            OpenedBy = user,
            OpeningAmount = Money.Round(opening),
            OpenedAt = _clock.Now,
            Note = (note ?? "").Trim()
        };
        db.CashShifts.Add(shift);
        await db.SaveChangesAsync(ct);
        return await SummarizeAsync(db, shift, ct);
    }

    public async Task<CashSummary> MoveAsync(int terminalId, int userId, CashMovementKind kind, decimal amount, string reason, CancellationToken ct = default)
    {
        if (amount <= 0)
            throw new DomainException("El importe tiene que ser mayor a cero.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainException("Escribí el motivo del movimiento.");

        await using var db = await _factory.CreateDbContextAsync(ct);
        var shift = await OpenShiftAsync(db, terminalId, ct) ?? throw new DomainException("La caja está cerrada.");
        var summary = await SummarizeAsync(db, shift, ct);
        if (kind == CashMovementKind.Egreso && amount > summary.Expected)
            throw new DomainException("La caja no tiene ese efectivo.");

        db.CashMovements.Add(new CashMovement
        {
            ShiftId = shift.Id,
            UserId = userId,
            Kind = kind,
            Amount = Money.Round(amount),
            Reason = reason.Trim(),
            CreatedAt = _clock.Now
        });
        await db.SaveChangesAsync(ct);
        return await SummarizeAsync(db, shift, ct);
    }

    public async Task<string> CloseAsync(int terminalId, int userId, decimal counted, string? note, CancellationToken ct = default)
    {
        if (counted < 0)
            throw new DomainException("El arqueo no puede ser negativo.");

        await using var db = await _factory.CreateDbContextAsync(ct);
        var shift = await db.CashShifts.Include(s => s.OpenedBy).Include(s => s.Terminal)
            .FirstOrDefaultAsync(s => s.TerminalId == terminalId && s.ClosedAt == null, ct)
            ?? throw new DomainException("La caja está cerrada.");

        var pending = await db.Sales.Include(s => s.Lines)
            .Where(s => s.TerminalId == terminalId && (s.Status == SaleStatus.Abierta || s.Status == SaleStatus.EnEspera))
            .ToListAsync(ct);
        if (pending.Any(s => s.Lines.Count > 0))
            throw new DomainException("Hay ventas abiertas o en espera. Cobrálas o cancelalas antes de cerrar la caja.");

        foreach (var sale in pending)
        {
            sale.Status = SaleStatus.Anulada;
            if (sale.TableId is int tableId)
            {
                var table = await db.Tables.FirstOrDefaultAsync(t => t.Id == tableId, ct);
                if (table != null)
                    table.State = TableState.Libre;
            }
        }

        var summary = await SummarizeAsync(db, shift, ct);
        shift.CountedAmount = Money.Round(counted);
        shift.ExpectedAmount = summary.Expected;
        shift.Difference = Money.Round(counted - summary.Expected);
        shift.ClosedAt = _clock.Now;
        shift.ClosedByUserId = userId;
        if (!string.IsNullOrWhiteSpace(note))
            shift.Note = note.Trim();
        await db.SaveChangesAsync(ct);

        var company = await db.Companies.AsNoTracking().Select(c => c.TradeName).FirstAsync(ct);
        var closer = await db.Users.Where(u => u.Id == userId).Select(u => u.DisplayName).FirstAsync(ct);
        return CashFormatter.Format(company, shift.Terminal?.Description ?? "Caja", shift.OpenedAt, shift.ClosedAt.Value, shift.OpenedBy?.DisplayName ?? "", closer, summary.Opening, summary.CashSales, summary.Income, summary.Expense, summary.Expected, shift.CountedAmount.Value, shift.Difference.Value, summary.TicketCount);
    }

    private static async Task<CashShift?> OpenShiftAsync(PosDbContext db, int terminalId, CancellationToken ct) =>
        await db.CashShifts.Include(s => s.OpenedBy).FirstOrDefaultAsync(s => s.TerminalId == terminalId && s.ClosedAt == null, ct);

    private static async Task<CashSummary> SummarizeAsync(PosDbContext db, CashShift shift, CancellationToken ct)
    {
        var cash = await db.SalePayments
            .Where(p => p.Sale!.CashShiftId == shift.Id && (p.Sale.Status == SaleStatus.Cobrada || p.Sale.Status == SaleStatus.Devuelta) && p.Kind == PaymentKind.Efectivo)
            .Select(p => p.Amount)
            .ToListAsync(ct);
        var change = await db.Sales
            .Where(s => s.CashShiftId == shift.Id && (s.Status == SaleStatus.Cobrada || s.Status == SaleStatus.Devuelta))
            .Select(s => s.ChangeAmount)
            .ToListAsync(ct);
        var movements = await db.CashMovements.Where(m => m.ShiftId == shift.Id).ToListAsync(ct);
        var income = movements.Where(m => m.Kind == CashMovementKind.Ingreso).Sum(m => m.Amount);
        var expense = movements.Where(m => m.Kind == CashMovementKind.Egreso).Sum(m => m.Amount);
        var sales = cash.Sum() - change.Sum();
        var tickets = await db.Sales.CountAsync(s => s.CashShiftId == shift.Id && s.Status == SaleStatus.Cobrada, ct);
        return new CashSummary(
            shift.Id,
            shift.OpenedAt,
            shift.OpenedBy?.DisplayName ?? "",
            shift.OpeningAmount,
            sales,
            income,
            expense,
            shift.OpeningAmount + sales + income - expense,
            tickets);
    }
}

public static class CashFormatter
{
    public static string Format(
        string tradeName,
        string terminal,
        DateTime opened,
        DateTime closed,
        string openedBy,
        string closedBy,
        decimal opening,
        decimal cashSales,
        decimal income,
        decimal expense,
        decimal expected,
        decimal counted,
        decimal difference,
        int tickets)
    {
        string Line(string label, string value)
        {
            var right = value.Trim();
            var left = label.Trim();
            if (left.Length + right.Length + 1 > 42)
                left = left[..Math.Max(0, 41 - right.Length)];
            return left + new string(' ', 42 - left.Length - right.Length) + right;
        }

        var diff = difference == 0 ? "Caja exacta" : difference > 0 ? "Sobrante" : "Faltante";
        return string.Join(Environment.NewLine, new[]
        {
            tradeName.ToUpper(Money.Culture),
            "CIERRE DE CAJA",
            new string('-', 42),
            Line("Caja", terminal),
            Line("Apertura", opened.ToString("dd/MM/yyyy HH:mm", Money.Culture)),
            Line("Cierre", closed.ToString("dd/MM/yyyy HH:mm", Money.Culture)),
            Line("Abrió", openedBy),
            Line("Cerró", closedBy),
            Line("Tickets", tickets.ToString(Money.Culture)),
            new string('-', 42),
            Line("Fondo", Money.Format(opening)),
            Line("Ventas efectivo", Money.Format(cashSales)),
            Line("Ingresos", Money.Format(income)),
            Line("Egresos", Money.Format(expense)),
            Line("Esperado", Money.Format(expected)),
            Line("Contado", Money.Format(counted)),
            Line(diff, Money.Format(difference)),
            new string('-', 42)
        }) + Environment.NewLine;
    }
}
