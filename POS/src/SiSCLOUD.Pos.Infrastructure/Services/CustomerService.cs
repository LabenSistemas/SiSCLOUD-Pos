using Microsoft.EntityFrameworkCore;
using SiSCLOUD.Pos.Domain;
using SiSCLOUD.Pos.Infrastructure.Persistence;

namespace SiSCLOUD.Pos.Infrastructure.Services;

public sealed class CustomerService
{
    private readonly IDbContextFactory<PosDbContext> _factory;
    private readonly IClock _clock;

    public CustomerService(IDbContextFactory<PosDbContext> factory, IClock clock)
    {
        _factory = factory;
        _clock = clock;
    }

    public async Task<IReadOnlyList<CustomerRow>> SearchAsync(string? term, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var query = db.Customers.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(term))
        {
            var text = term.Trim();
            query = query.Where(c => c.Name.Contains(text) || (c.Document != null && c.Document.Contains(text)));
        }

        var customers = await query.OrderByDescending(c => c.IsDefault).ThenBy(c => c.Name).Take(300).ToListAsync(ct);
        var balances = await BalancesAsync(db, customers.Select(c => c.Id).ToList(), ct);
        return customers.Select(c => new CustomerRow(
            c.Id,
            c.Name,
            c.Document,
            Label(c.VatCondition),
            c.PriceList,
            c.AllowCurrentAccount,
            c.IsDefault,
            c.IsActive,
            balances.GetValueOrDefault(c.Id),
            c.VatCondition)).ToList();
    }

    public async Task SaveAsync(CustomerEditor editor, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(editor.Name))
            throw new DomainException("El cliente necesita un nombre.");
        if (editor.PriceList is not (1 or 2))
            throw new DomainException("La lista de precios tiene que ser 1 o 2.");

        var document = string.IsNullOrWhiteSpace(editor.Document) ? null : editor.Document.Trim();
        if (document != null && document.Count(char.IsDigit) == 11)
            document = Documents.NormalizeCuit(document);

        await using var db = await _factory.CreateDbContextAsync(ct);
        var customer = editor.Id is int id
            ? await db.Customers.FirstAsync(c => c.Id == id, ct)
            : new Customer();
        if (customer.IsDefault && !editor.IsActive)
            throw new DomainException("El consumidor final predeterminado no se puede desactivar.");
        if (customer.IsDefault)
            editor = editor with { AllowCurrentAccount = false, Name = customer.Name };

        customer.Name = customer.IsDefault ? customer.Name : editor.Name.Trim();
        customer.Document = document;
        customer.VatCondition = customer.IsDefault ? VatCondition.ConsumidorFinal : editor.VatCondition;
        customer.Phone = editor.Phone.Trim();
        customer.Email = editor.Email.Trim();
        customer.Address = editor.Address.Trim();
        customer.PriceList = editor.PriceList;
        customer.AllowCurrentAccount = !customer.IsDefault && editor.AllowCurrentAccount;
        customer.IsActive = customer.IsDefault || editor.IsActive;
        if (editor.Id is null)
            db.Customers.Add(customer);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<LedgerRow>> LedgerAsync(int customerId, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var entries = await db.LedgerEntries.AsNoTracking()
            .Where(e => e.CustomerId == customerId)
            .OrderBy(e => e.CreatedAt)
            .ThenBy(e => e.Id)
            .ToListAsync(ct);
        var rows = new List<LedgerRow>();
        decimal balance = 0;
        foreach (var entry in entries)
        {
            balance += entry.Kind == LedgerKind.Debito ? entry.Amount : -entry.Amount;
            rows.Add(new LedgerRow(entry.CreatedAt, entry.Kind == LedgerKind.Debito ? "Venta" : "Pago", entry.Amount, balance, entry.Note));
        }

        rows.Reverse();
        return rows;
    }

    public async Task CollectAsync(int customerId, int userId, int terminalId, decimal amount, PaymentKind kind, string? note, CancellationToken ct = default)
    {
        if (amount <= 0)
            throw new DomainException("El cobro tiene que ser mayor a cero.");
        if (kind == PaymentKind.CuentaCorriente)
            throw new DomainException("Elegí efectivo, tarjeta, transferencia o QR.");

        await using var db = await _factory.CreateDbContextAsync(ct);
        var customer = await db.Customers.FirstAsync(c => c.Id == customerId, ct);
        if (!customer.AllowCurrentAccount)
            throw new DomainException("Ese cliente no tiene cuenta corriente.");

        var shift = await db.CashShifts.FirstOrDefaultAsync(s => s.TerminalId == terminalId && s.ClosedAt == null, ct)
            ?? throw new DomainException("Abrí la caja para registrar el cobro.");
        db.LedgerEntries.Add(new LedgerEntry
        {
            CustomerId = customerId,
            UserId = userId,
            Kind = LedgerKind.Credito,
            Amount = Money.Round(amount),
            Note = string.IsNullOrWhiteSpace(note) ? "Cobro de cuenta" : note.Trim(),
            CreatedAt = _clock.Now
        });
        if (kind == PaymentKind.Efectivo)
        {
            db.CashMovements.Add(new CashMovement
            {
                ShiftId = shift.Id,
                UserId = userId,
                Kind = CashMovementKind.Ingreso,
                Amount = Money.Round(amount),
                Reason = $"Cobro de cuenta · {customer.Name}",
                CreatedAt = _clock.Now
            });
        }

        await db.SaveChangesAsync(ct);
    }

    public static string Label(VatCondition condition) => condition switch
    {
        VatCondition.ResponsableInscripto => "Responsable inscripto",
        VatCondition.Monotributo => "Monotributo",
        VatCondition.Exento => "Exento",
        _ => "Consumidor final"
    };

    private static async Task<Dictionary<int, decimal>> BalancesAsync(PosDbContext db, IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        if (ids.Count == 0)
            return [];

        var entries = await db.LedgerEntries.AsNoTracking().Where(e => ids.Contains(e.CustomerId)).ToListAsync(ct);
        return entries.GroupBy(e => e.CustomerId).ToDictionary(
            g => g.Key,
            g => g.Sum(e => e.Kind == LedgerKind.Debito ? e.Amount : -e.Amount));
    }
}
