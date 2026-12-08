using Microsoft.EntityFrameworkCore;
using SiSCLOUD.Pos.Domain;
using SiSCLOUD.Pos.Infrastructure.Persistence;

namespace SiSCLOUD.Pos.Infrastructure.Services;

public sealed class ReportService
{
    private readonly IDbContextFactory<PosDbContext> _factory;

    public ReportService(IDbContextFactory<PosDbContext> factory) => _factory = factory;

    public async Task<IReadOnlyList<SaleHistoryRow>> SalesAsync(int terminalId, DateTime day, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var from = day.Date;
        var to = from.AddDays(1);
        var sales = await db.Sales.AsNoTracking()
            .Include(s => s.Customer)
            .Include(s => s.Table)
            .Where(s => s.TerminalId == terminalId && s.ClosedAt >= from && s.ClosedAt < to && (s.Status == SaleStatus.Cobrada || s.Status == SaleStatus.Anulada || s.Status == SaleStatus.Devuelta))
            .OrderByDescending(s => s.ClosedAt)
            .ToListAsync(ct);
        var users = await db.Users.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.DisplayName, ct);
        return sales.Select(s => new SaleHistoryRow(
            s.Id,
            s.TicketNumber,
            s.ClosedAt ?? s.OpenedAt,
            s.Customer?.Name ?? "Consumidor Final",
            s.Table is null ? "Mostrador" : string.IsNullOrWhiteSpace(s.Table.Name) ? $"Mesa {s.Table.Number}" : s.Table.Name.Trim(),
            users.GetValueOrDefault(s.ClosedByUserId ?? s.OpenedByUserId, ""),
            s.Total,
            StatusLabel(s.Status),
            s.Status)).ToList();
    }

    public async Task<ReportBundle> DailyAsync(int terminalId, DateTime day, CancellationToken ct = default)
    {
        var sales = await SalesAsync(terminalId, day, ct);
        var charged = sales.Where(s => s.StatusValue is SaleStatus.Cobrada or SaleStatus.Devuelta).ToList();
        await using var db = await _factory.CreateDbContextAsync(ct);
        var ids = charged.Select(s => s.Id).ToList();
        var payments = ids.Count == 0
            ? []
            : await db.SalePayments.AsNoTracking().Where(p => ids.Contains(p.SaleId)).ToListAsync(ct);
        var byPayment = payments
            .GroupBy(p => p.Name)
            .Select(g => new PaymentTotal(g.Key, g.Sum(x => x.Amount), g.Count()))
            .OrderByDescending(p => p.Amount)
            .ToList();
        var lines = ids.Count == 0
            ? []
            : await db.SaleLines.AsNoTracking().Where(l => ids.Contains(l.SaleId)).Select(l => new { l.Name, l.Quantity, l.Total }).ToListAsync(ct);
        var top = lines
            .GroupBy(l => l.Name)
            .Select(g => new TopProduct(g.Key, g.Sum(x => x.Quantity), g.Sum(x => x.Total)))
            .OrderByDescending(p => p.Total)
            .Take(8)
            .ToList();
        var total = charged.Sum(s => s.Total);
        return new ReportBundle(
            day.Date,
            charged.Count,
            total,
            charged.Count == 0 ? 0 : Money.Round(total / charged.Count),
            payments.Where(p => p.Kind == PaymentKind.Efectivo).Sum(p => p.Amount),
            byPayment,
            top,
            sales);
    }

    private static string StatusLabel(SaleStatus status) => status switch
    {
        SaleStatus.Cobrada => "Cobrada",
        SaleStatus.Anulada => "Anulada",
        SaleStatus.Devuelta => "Devuelta",
        SaleStatus.EnEspera => "En espera",
        _ => "Abierta"
    };
}
