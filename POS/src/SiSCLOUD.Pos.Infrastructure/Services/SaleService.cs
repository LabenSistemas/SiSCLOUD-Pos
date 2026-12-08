using Microsoft.EntityFrameworkCore;
using SiSCLOUD.Pos.Domain;
using SiSCLOUD.Pos.Infrastructure.Persistence;

namespace SiSCLOUD.Pos.Infrastructure.Services;

public sealed class SaleService
{
    private readonly IDbContextFactory<PosDbContext> _factory;
    private readonly IClock _clock;

    public SaleService(IDbContextFactory<PosDbContext> factory, IClock clock)
    {
        _factory = factory;
        _clock = clock;
    }

    public async Task<SaleSnapshot?> CurrentCounterAsync(int terminalId, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var id = await db.Sales
            .Where(s => s.TerminalId == terminalId && s.TableId == null && s.Status == SaleStatus.Abierta)
            .Select(s => (int?)s.Id)
            .FirstOrDefaultAsync(ct);
        return id is null ? null : await SnapshotAsync(db, id.Value, ct);
    }

    public async Task<SaleSnapshot> OpenTableAsync(int terminalId, int userId, int tableId, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var sale = await OpenTableSaleAsync(db, terminalId, userId, tableId, ct);
        await db.SaveChangesAsync(ct);
        return await SnapshotAsync(db, sale.Id, ct);
    }

    public async Task<SaleSnapshot> GetAsync(int saleId, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await SnapshotAsync(db, saleId, ct);
    }

    public async Task<IReadOnlyList<ParkedSaleRow>> ParkedAsync(int terminalId, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await db.Sales.AsNoTracking()
            .Where(s => s.TerminalId == terminalId && s.Status == SaleStatus.EnEspera)
            .OrderByDescending(s => s.OpenedAt)
            .Select(s => new ParkedSaleRow(
                s.Id,
                s.OpenedAt,
                s.Customer != null ? s.Customer.Name : "Consumidor Final",
                s.Total,
                s.Lines.Count))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<PosProductRow>> ProductsAsync(int? familyId, string? term, int priceList, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var query = db.Products.AsNoTracking().Include(p => p.Family)
            .Where(p => p.IsActive && p.Kind != ProductKind.Insumo && p.Price > 0);
        if (familyId is int family)
            query = query.Where(p => p.FamilyId == family);
        if (!string.IsNullOrWhiteSpace(term))
        {
            var text = term.Trim();
            query = query.Where(p => p.Name.Contains(text) || p.Description.Contains(text) || p.Code.Contains(text) || (p.Barcode != null && p.Barcode.Contains(text)));
        }

        var rows = await query.OrderBy(p => p.Name).Take(300).ToListAsync(ct);
        return rows.Select(p => ToPos(p, priceList)).ToList();
    }

    public async Task<PosProductRow?> FindExactAsync(string term, int priceList, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(term))
            return null;

        var text = term.Trim();
        await using var db = await _factory.CreateDbContextAsync(ct);
        var product = await db.Products.AsNoTracking().Include(p => p.Family)
            .FirstOrDefaultAsync(p => p.IsActive && p.Kind != ProductKind.Insumo && (p.Barcode == text || p.Code == text), ct);
        return product is null ? null : ToPos(product, priceList);
    }

    public async Task<IReadOnlyList<PosProductRow>> FindExactAllAsync(string term, int priceList, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(term))
            return [];

        var text = term.Trim();
        await using var db = await _factory.CreateDbContextAsync(ct);
        var products = await db.Products.AsNoTracking().Include(p => p.Family)
            .Where(p => p.IsActive && p.Kind != ProductKind.Insumo && (p.Barcode == text || p.Code == text))
            .OrderBy(p => p.Name)
            .ToListAsync(ct);
        return products.Select(p => ToPos(p, priceList)).ToList();
    }

    public async Task<SaleSnapshot> AddProductAsync(int terminalId, int userId, int? saleId, int? tableId, int productId, decimal quantity, CancellationToken ct = default)
    {
        if (quantity <= 0)
            throw new DomainException("La cantidad tiene que ser mayor a cero.");

        await using var db = await _factory.CreateDbContextAsync(ct);
        await RequireShiftAsync(db, terminalId, ct);
        var sale = await ResolveSaleAsync(db, terminalId, userId, saleId, tableId, ct);
        var terminal = await db.Terminals.FirstAsync(t => t.Id == terminalId, ct);
        var product = await db.Products.FirstAsync(p => p.Id == productId, ct);
        if (!product.IsSellable)
            throw new DomainException("Ese producto no se puede vender.");

        var customer = sale.CustomerId is int customerId
            ? await db.Customers.FirstAsync(c => c.Id == customerId, ct)
            : null;
        var price = customer?.PriceList == 2 && product.Price2 > 0 ? product.Price2 : product.Price;
        var discount = await PromoPercentAsync(db, product, terminal, ct);
        var qty = decimal.Round(quantity, 3, MidpointRounding.AwayFromZero);

        if (terminal.GroupIdenticalLines)
        {
            var existing = sale.Lines.FirstOrDefault(l =>
                l.ProductId == product.Id &&
                l.UnitPrice == price &&
                l.DiscountPercent == discount &&
                string.IsNullOrEmpty(l.Note) &&
                !l.SentToKitchen);
            if (existing != null)
            {
                existing.Quantity += qty;
                await EnsureReservedStockAsync(db, product, sale, terminal, ct);
                Recalculate(sale);
                await db.SaveChangesAsync(ct);
                return await SnapshotAsync(db, sale.Id, ct);
            }
        }

        sale.Lines.Add(new SaleLine
        {
            ProductId = product.Id,
            Position = sale.Lines.Count == 0 ? 1 : sale.Lines.Max(l => l.Position) + 1,
            Code = product.Code,
            Name = product.Name,
            Unit = product.Unit,
            Quantity = qty,
            UnitPrice = price,
            DiscountPercent = discount,
            VatRate = product.VatRate
        });
        await EnsureReservedStockAsync(db, product, sale, terminal, ct);
        Recalculate(sale);
        await db.SaveChangesAsync(ct);
        return await SnapshotAsync(db, sale.Id, ct);
    }

    public async Task<SaleSnapshot> SetQuantityAsync(int saleId, int lineId, decimal quantity, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var sale = await LoadEditableAsync(db, saleId, ct);
        var terminal = await db.Terminals.FirstAsync(t => t.Id == sale.TerminalId, ct);
        if (!terminal.AllowQtyEdit)
            throw new DomainException("Esta caja no permite cambiar cantidades.");

        var line = Line(sale, lineId);
        if (quantity == 0)
        {
            sale.Lines.Remove(line);
            db.SaleLines.Remove(line);
        }
        else
        {
            if (quantity < 0 && !terminal.AllowNegativeQty)
                throw new DomainException("Esta caja no permite cantidades negativas.");
            line.Quantity = decimal.Round(quantity, 3, MidpointRounding.AwayFromZero);
            if (line.Quantity < 0)
                line.DiscountPercent = 0;
        }

        var product = await db.Products.FirstAsync(p => p.Id == line.ProductId, ct);
        await EnsureReservedStockAsync(db, product, sale, terminal, ct);
        Recalculate(sale);
        await db.SaveChangesAsync(ct);
        return await SnapshotAsync(db, sale.Id, ct);
    }

    public async Task<SaleSnapshot> SetLineDiscountAsync(int saleId, int lineId, decimal percent, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var sale = await LoadEditableAsync(db, saleId, ct);
        var terminal = await db.Terminals.FirstAsync(t => t.Id == sale.TerminalId, ct);
        var line = Line(sale, lineId);
        var product = await db.Products.FirstAsync(p => p.Id == line.ProductId, ct);
        var cap = SaleMath.DiscountCap(product.MaxDiscountPercent, terminal.MaxDiscountPercent);
        SaleMath.EnsureDiscount(percent, cap);
        line.DiscountPercent = percent;
        Recalculate(sale);
        await db.SaveChangesAsync(ct);
        return await SnapshotAsync(db, sale.Id, ct);
    }

    public async Task<SaleSnapshot> SetTicketDiscountAsync(int saleId, decimal percent, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var sale = await LoadEditableAsync(db, saleId, ct);
        var terminal = await db.Terminals.FirstAsync(t => t.Id == sale.TerminalId, ct);
        SaleMath.EnsureDiscount(percent, terminal.MaxDiscountPercent);
        sale.TicketDiscountPercent = percent;
        Recalculate(sale);
        await db.SaveChangesAsync(ct);
        return await SnapshotAsync(db, sale.Id, ct);
    }

    public async Task<SaleSnapshot> SetPriceAsync(int saleId, int lineId, decimal price, CancellationToken ct = default)
    {
        if (price < 0)
            throw new DomainException("El precio no puede ser negativo.");

        await using var db = await _factory.CreateDbContextAsync(ct);
        var sale = await LoadEditableAsync(db, saleId, ct);
        var terminal = await db.Terminals.FirstAsync(t => t.Id == sale.TerminalId, ct);
        if (!terminal.AllowPriceEdit)
            throw new DomainException("Esta caja no permite cambiar el precio en la venta.");

        Line(sale, lineId).UnitPrice = Money.Round(price);
        Recalculate(sale);
        await db.SaveChangesAsync(ct);
        return await SnapshotAsync(db, sale.Id, ct);
    }

    public async Task<SaleSnapshot> SetLineNoteAsync(int saleId, int lineId, string? note, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var sale = await LoadEditableAsync(db, saleId, ct);
        Line(sale, lineId).Note = Trim(note, 160);
        await db.SaveChangesAsync(ct);
        return await SnapshotAsync(db, sale.Id, ct);
    }

    public async Task<SaleSnapshot> SetNoteAsync(int saleId, string? note, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var sale = await LoadEditableAsync(db, saleId, ct);
        sale.Note = Trim(note, 240);
        await db.SaveChangesAsync(ct);
        return await SnapshotAsync(db, sale.Id, ct);
    }

    public async Task<SaleSnapshot> RemoveLineAsync(int saleId, int lineId, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var sale = await LoadEditableAsync(db, saleId, ct);
        var line = Line(sale, lineId);
        sale.Lines.Remove(line);
        db.SaleLines.Remove(line);
        Recalculate(sale);
        await db.SaveChangesAsync(ct);
        return await SnapshotAsync(db, sale.Id, ct);
    }

    public async Task<SaleSnapshot> ClearLinesAsync(int saleId, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var sale = await LoadEditableAsync(db, saleId, ct);
        if (sale.Lines.Count > 0)
        {
            db.SaleLines.RemoveRange(sale.Lines);
            sale.Lines.Clear();
            Recalculate(sale);
            await db.SaveChangesAsync(ct);
        }

        return await SnapshotAsync(db, sale.Id, ct);
    }

    public async Task<SaleSnapshot> SetCustomerAsync(int saleId, int customerId, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var sale = await LoadEditableAsync(db, saleId, ct);
        var customer = await db.Customers.FirstOrDefaultAsync(c => c.Id == customerId && c.IsActive, ct)
            ?? throw new DomainException("No encuentro ese cliente.");
        sale.CustomerId = customer.Id;
        await db.SaveChangesAsync(ct);
        return await SnapshotAsync(db, sale.Id, ct);
    }

    public async Task<SaleSnapshot> ParkAsync(int saleId, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var sale = await LoadEditableAsync(db, saleId, ct);
        if (sale.TableId != null)
            throw new DomainException("La mesa ya guarda el pedido. Para volver al mostrador usá F9.");
        if (sale.Lines.Count == 0)
            throw new DomainException("No hay nada para dejar en espera.");

        sale.Status = SaleStatus.EnEspera;
        await db.SaveChangesAsync(ct);
        return await SnapshotAsync(db, sale.Id, ct);
    }

    public async Task<SaleSnapshot> RecallAsync(int terminalId, int saleId, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var parked = await db.Sales.Include(s => s.Lines).FirstOrDefaultAsync(s => s.Id == saleId && s.Status == SaleStatus.EnEspera, ct)
            ?? throw new DomainException("Esa venta ya no está en espera.");
        var current = await db.Sales.Include(s => s.Lines)
            .FirstOrDefaultAsync(s => s.TerminalId == terminalId && s.TableId == null && s.Status == SaleStatus.Abierta, ct);
        if (current != null && current.Id != parked.Id && current.Lines.Count > 0)
            throw new DomainException("Cobrà, cancelá o poné en espera la venta del mostrador.");
        if (current != null && current.Id != parked.Id)
            current.Status = SaleStatus.Anulada;

        parked.Status = SaleStatus.Abierta;
        parked.TableId = null;
        parked.TerminalId = terminalId;
        await db.SaveChangesAsync(ct);
        return await SnapshotAsync(db, parked.Id, ct);
    }

    public async Task CancelAsync(int saleId, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var sale = await db.Sales.Include(s => s.Lines).FirstOrDefaultAsync(s => s.Id == saleId, ct)
            ?? throw new DomainException("No encuentro la venta.");
        if (sale.Status is not (SaleStatus.Abierta or SaleStatus.EnEspera))
            throw new DomainException("Solo se puede cancelar una venta abierta o en espera.");

        sale.Status = SaleStatus.Anulada;
        if (sale.TableId is int tableId)
            await FreeTableAsync(db, tableId, ct);
        await db.SaveChangesAsync(ct);
    }

    public async Task MarkBillAsync(int tableId, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var table = await db.Tables.FirstOrDefaultAsync(t => t.Id == tableId, ct)
            ?? throw new DomainException("No encuentro la mesa.");
        if (table.State == TableState.Libre)
            throw new DomainException("La mesa no tiene un pedido abierto.");
        table.State = TableState.PidioCuenta;
        await db.SaveChangesAsync(ct);
    }

    public async Task<string> PayAsync(int saleId, int userId, IReadOnlyList<PaymentDraft> payments, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var sale = await LoadEditableAsync(db, saleId, ct);
        if (sale.Lines.Count == 0)
            throw new DomainException("El ticket está vacío.");

        var terminal = await db.Terminals.FirstAsync(t => t.Id == sale.TerminalId, ct);
        var shift = await RequireShiftAsync(db, sale.TerminalId, ct);
        Recalculate(sale);
        var customer = sale.CustomerId is int customerId
            ? await db.Customers.FirstAsync(c => c.Id == customerId, ct)
            : null;
        var change = SaleMath.ChangeDue(sale.Total, payments, customer?.AllowCurrentAccount == true);
        var methods = await db.PaymentMethods.Where(m => m.IsActive).ToListAsync(ct);

        foreach (var group in sale.Lines.GroupBy(l => l.ProductId))
        {
            var product = await db.Products.FirstAsync(p => p.Id == group.Key, ct);
            var qty = group.Sum(l => l.Quantity);
            if (!product.TrackStock || qty == 0)
                continue;
            if (qty > 0)
            {
                var others = await ReservedByOthersAsync(db, product.Id, sale.Id, ct);
                if (product.Stock - others < qty && !terminal.AllowNegativeQty)
                    throw new DomainException($"No hay stock suficiente de {product.Name}. Disponible: {Money.Qty(Math.Max(0, product.Stock - others))}.");
            }

            product.Stock -= qty;
            db.StockMovements.Add(new StockMovement
            {
                ProductId = product.Id,
                UserId = userId,
                Kind = StockMovementKind.Venta,
                Quantity = -qty,
                BalanceAfter = product.Stock,
                Reason = "Venta",
                CreatedAt = _clock.Now,
                SaleId = sale.Id
            });
        }

        foreach (var draft in payments)
        {
            var method = methods.FirstOrDefault(m => m.Kind == draft.Kind)
                ?? throw new DomainException("Ese medio de pago no está habilitado.");
            sale.Payments.Add(new SalePayment
            {
                Kind = draft.Kind,
                Name = method.Name,
                Amount = Money.Round(draft.Amount),
                Reference = draft.Reference?.Trim() ?? ""
            });
        }

        var onAccount = payments.Where(p => p.Kind == PaymentKind.CuentaCorriente).Sum(p => p.Amount);
        if (onAccount > 0 && customer != null)
        {
            db.LedgerEntries.Add(new LedgerEntry
            {
                CustomerId = customer.Id,
                SaleId = sale.Id,
                UserId = userId,
                Kind = LedgerKind.Debito,
                Amount = Money.Round(onAccount),
                Note = "Venta en cuenta corriente",
                CreatedAt = _clock.Now
            });
        }

        sale.ChangeAmount = change;
        sale.Status = SaleStatus.Cobrada;
        sale.CashShiftId = shift.Id;
        sale.ClosedByUserId = userId;
        sale.ClosedAt = _clock.Now;
        sale.TicketNumber = $"{terminal.PointOfSale:0000}-{terminal.NextNumber:00000000}";
        terminal.NextNumber++;
        if (sale.TableId is int tableId)
            await FreeTableAsync(db, tableId, ct);

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return await TicketTextAsync(sale.Id, ct);
    }

    public async Task VoidAsync(int saleId, int userId, UserRole role, CancellationToken ct = default)
    {
        if (!Access.CanVoid(role))
            throw new DomainException("Solo un encargado o un administrador puede anular un ticket.");

        await using var db = await _factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var sale = await db.Sales.Include(s => s.Lines).Include(s => s.Payments)
            .FirstOrDefaultAsync(s => s.Id == saleId, ct)
            ?? throw new DomainException("No encuentro el ticket.");
        if (sale.Status != SaleStatus.Cobrada)
            throw new DomainException("Solo se puede anular un ticket cobrado.");
        if (sale.OriginalSaleId != null)
            throw new DomainException("Una devolución se anula desde el ticket original, si sigue en esta caja.");

        var shift = await RequireShiftAsync(db, sale.TerminalId, ct);
        if (sale.CashShiftId != shift.Id)
            throw new DomainException("Solo se anula un ticket de la caja que está abierta.");

        foreach (var group in sale.Lines.GroupBy(l => l.ProductId))
        {
            var product = await db.Products.FirstAsync(p => p.Id == group.Key, ct);
            if (!product.TrackStock)
                continue;
            product.Stock += group.Sum(l => l.Quantity);
            db.StockMovements.Add(new StockMovement
            {
                ProductId = product.Id,
                UserId = userId,
                Kind = StockMovementKind.Anulacion,
                Quantity = group.Sum(l => l.Quantity),
                BalanceAfter = product.Stock,
                Reason = $"Anulación {sale.TicketNumber}",
                CreatedAt = _clock.Now,
                SaleId = sale.Id
            });
        }

        await ReverseAccountAsync(db, sale, userId, "Anulación de ticket", ct);
        sale.Status = SaleStatus.Anulada;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    public async Task<string> RefundAsync(int saleId, int userId, UserRole role, CancellationToken ct = default)
    {
        if (!Access.CanVoid(role))
            throw new DomainException("Solo un encargado o un administrador puede devolver un ticket.");

        await using var db = await _factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var original = await db.Sales.Include(s => s.Lines).Include(s => s.Payments)
            .FirstOrDefaultAsync(s => s.Id == saleId, ct)
            ?? throw new DomainException("No encuentro el ticket.");
        if (original.Status != SaleStatus.Cobrada || original.OriginalSaleId != null)
            throw new DomainException("Solo se puede devolver un ticket cobrado.");
        if (await db.Sales.AnyAsync(s => s.OriginalSaleId == original.Id && s.Status == SaleStatus.Cobrada, ct))
            throw new DomainException("Ese ticket ya fue devuelto.");

        var shift = await RequireShiftAsync(db, original.TerminalId, ct);
        var terminal = await db.Terminals.FirstAsync(t => t.Id == original.TerminalId, ct);
        var refund = new Sale
        {
            TerminalId = original.TerminalId,
            OpenedByUserId = userId,
            ClosedByUserId = userId,
            CustomerId = original.CustomerId,
            CashShiftId = shift.Id,
            Status = SaleStatus.Cobrada,
            OpenedAt = _clock.Now,
            ClosedAt = _clock.Now,
            Note = $"Devolución de {original.TicketNumber}",
            OriginalSaleId = original.Id,
            TicketNumber = $"{terminal.PointOfSale:0000}-{terminal.NextNumber:00000000}"
        };
        terminal.NextNumber++;

        foreach (var line in original.Lines.OrderBy(l => l.Position))
        {
            refund.Lines.Add(new SaleLine
            {
                ProductId = line.ProductId,
                Position = line.Position,
                Code = line.Code,
                Name = line.Name,
                Unit = line.Unit,
                Quantity = -line.Quantity,
                UnitPrice = line.UnitPrice,
                DiscountPercent = line.DiscountPercent,
                VatRate = line.VatRate,
                Gross = -line.Gross,
                DiscountAmount = -line.DiscountAmount,
                NetAmount = -line.NetAmount,
                VatAmount = -line.VatAmount,
                Total = -line.Total,
                Payable = -line.Payable,
                Note = line.Note
            });
            var product = await db.Products.FirstAsync(p => p.Id == line.ProductId, ct);
            if (!product.TrackStock)
                continue;
            product.Stock += line.Quantity;
            db.StockMovements.Add(new StockMovement
            {
                ProductId = product.Id,
                UserId = userId,
                Kind = StockMovementKind.Devolucion,
                Quantity = line.Quantity,
                BalanceAfter = product.Stock,
                Reason = $"Devolución {original.TicketNumber}",
                CreatedAt = _clock.Now
            });
        }

        var netCash = original.Payments.Where(p => p.Kind == PaymentKind.Efectivo).Sum(p => p.Amount) - original.ChangeAmount;
        foreach (var payment in original.Payments.Where(p => p.Kind != PaymentKind.Efectivo))
        {
            refund.Payments.Add(new SalePayment
            {
                Kind = payment.Kind,
                Name = payment.Name,
                Amount = -payment.Amount,
                Reference = payment.Reference
            });
        }

        if (netCash != 0)
        {
            refund.Payments.Add(new SalePayment
            {
                Kind = PaymentKind.Efectivo,
                Name = original.Payments.FirstOrDefault(p => p.Kind == PaymentKind.Efectivo)?.Name ?? "Efectivo",
                Amount = -netCash
            });
        }

        refund.Subtotal = -original.Subtotal;
        refund.DiscountTotal = -original.DiscountTotal;
        refund.VatTotal = -original.VatTotal;
        refund.Total = -original.Total;
        db.Sales.Add(refund);
        original.Status = SaleStatus.Devuelta;
        await db.SaveChangesAsync(ct);

        var onAccount = original.Payments.Where(p => p.Kind == PaymentKind.CuentaCorriente).Sum(p => p.Amount);
        if (onAccount > 0 && original.CustomerId is int customerId)
        {
            db.LedgerEntries.Add(new LedgerEntry
            {
                CustomerId = customerId,
                SaleId = refund.Id,
                UserId = userId,
                Kind = LedgerKind.Credito,
                Amount = onAccount,
                Note = $"Devolución {original.TicketNumber}",
                CreatedAt = _clock.Now
            });
            db.StockMovements.Local.ToList();
            await db.SaveChangesAsync(ct);
        }

        foreach (var movement in db.StockMovements.Local.Where(m => m.SaleId == null && m.Reason.StartsWith("Devolución")))
            movement.SaleId = refund.Id;

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return await TicketTextAsync(refund.Id, ct);
    }

    public async Task<string> TicketTextAsync(int saleId, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var sale = await db.Sales.AsNoTracking()
            .Include(s => s.Lines)
            .Include(s => s.Payments)
            .Include(s => s.Customer)
            .Include(s => s.Table!).ThenInclude(t => t.Zone)
            .FirstOrDefaultAsync(s => s.Id == saleId, ct)
            ?? throw new DomainException("No encuentro el ticket.");
        var company = await db.Companies.AsNoTracking().FirstAsync(ct);
        var terminal = await db.Terminals.AsNoTracking().FirstAsync(t => t.Id == sale.TerminalId, ct);
        var cashierId = sale.ClosedByUserId ?? sale.OpenedByUserId;
        var cashier = await db.Users.AsNoTracking().Where(u => u.Id == cashierId).Select(u => u.DisplayName).FirstAsync(ct);
        var model = new TicketModel(
            company.TradeName,
            company.LegalName,
            company.Cuit,
            company.Address,
            company.City,
            company.Phone,
            company.Footer,
            sale.TicketNumber ?? "Borrador",
            sale.ClosedAt ?? sale.OpenedAt,
            terminal.Description,
            cashier,
            sale.Customer?.Name ?? "Consumidor Final",
            sale.Customer?.Document,
            TableLabel(sale.Table),
            sale.Lines.OrderBy(l => l.Position).Select(l => new TicketLine(l.Name, l.Quantity, l.UnitPrice, l.Total, l.DiscountPercent, l.Note)).ToList(),
            sale.Subtotal,
            sale.Subtotal - sale.Total,
            sale.VatTotal,
            sale.Total,
            sale.Payments.Select(p => new TicketPayment(p.Name, p.Amount)).ToList(),
            sale.ChangeAmount,
            sale.Note,
            sale.OriginalSaleId != null);
        return TicketFormatter.Format(model);
    }

    public async Task<string> KitchenAsync(int saleId, int userId, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var sale = await LoadEditableAsync(db, saleId, ct);
        var pending = sale.Lines.Where(l => !l.SentToKitchen).OrderBy(l => l.Position).ToList();
        if (pending.Count == 0)
            throw new DomainException("No hay productos nuevos para la comanda.");

        var company = await db.Companies.AsNoTracking().Select(c => c.TradeName).FirstAsync(ct);
        var cashier = await db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.DisplayName).FirstAsync(ct);
        var table = sale.TableId is int tableId
            ? await db.Tables.Include(t => t.Zone).FirstOrDefaultAsync(t => t.Id == tableId, ct)
            : null;
        foreach (var line in pending)
            line.SentToKitchen = true;
        await db.SaveChangesAsync(ct);
        return TicketFormatter.FormatKitchen(new KitchenModel(
            company,
            TableLabel(table),
            _clock.Now,
            cashier,
            pending.Select(l => new KitchenLine(l.Name, l.Quantity, l.Note)).ToList()));
    }

    private async Task<Sale> ResolveSaleAsync(PosDbContext db, int terminalId, int userId, int? saleId, int? tableId, CancellationToken ct)
    {
        if (saleId is int existingId)
            return await LoadEditableAsync(db, existingId, ct);

        if (tableId is int openTable)
            return await OpenTableSaleAsync(db, terminalId, userId, openTable, ct);

        var current = await db.Sales.Include(s => s.Lines)
            .FirstOrDefaultAsync(s => s.TerminalId == terminalId && s.TableId == null && s.Status == SaleStatus.Abierta, ct);
        if (current != null)
            return current;

        return await CreateSaleAsync(db, terminalId, userId, null, ct);
    }

    private async Task<Sale> OpenTableSaleAsync(PosDbContext db, int terminalId, int userId, int tableId, CancellationToken ct)
    {
        var table = await db.Tables.FirstOrDefaultAsync(t => t.Id == tableId, ct)
            ?? throw new DomainException("No encuentro la mesa.");
        var current = await db.Sales.Include(s => s.Lines)
            .FirstOrDefaultAsync(s => s.TableId == tableId && s.Status == SaleStatus.Abierta, ct);
        if (current != null)
        {
            if (table.State == TableState.Libre)
                table.State = TableState.Ocupada;
            return current;
        }

        await RequireShiftAsync(db, terminalId, ct);
        var sale = await CreateSaleAsync(db, terminalId, userId, tableId, ct);
        table.State = TableState.Ocupada;
        await db.SaveChangesAsync(ct);
        return sale;
    }

    private async Task<Sale> CreateSaleAsync(PosDbContext db, int terminalId, int userId, int? tableId, CancellationToken ct)
    {
        var terminal = await db.Terminals.FirstAsync(t => t.Id == terminalId, ct);
        var sale = new Sale
        {
            TerminalId = terminalId,
            OpenedByUserId = userId,
            CustomerId = terminal.DefaultCustomerId,
            TableId = tableId,
            Status = SaleStatus.Abierta,
            OpenedAt = _clock.Now
        };
        db.Sales.Add(sale);
        await db.SaveChangesAsync(ct);
        return sale;
    }

    private static async Task<Sale> LoadEditableAsync(PosDbContext db, int saleId, CancellationToken ct)
    {
        var sale = await db.Sales.Include(s => s.Lines).FirstOrDefaultAsync(s => s.Id == saleId, ct)
            ?? throw new DomainException("No encuentro la venta.");
        if (sale.Status is not (SaleStatus.Abierta or SaleStatus.EnEspera))
            throw new DomainException("La venta ya está cerrada.");
        if (sale.Status == SaleStatus.EnEspera)
            throw new DomainException("La venta está en espera. Retomala antes de modificarla.");
        return sale;
    }

    private static SaleLine Line(Sale sale, int lineId) =>
        sale.Lines.FirstOrDefault(l => l.Id == lineId) ?? throw new DomainException("No encuentro la línea.");

    private static async Task<CashShift> RequireShiftAsync(PosDbContext db, int terminalId, CancellationToken ct) =>
        await db.CashShifts.FirstOrDefaultAsync(s => s.TerminalId == terminalId && s.ClosedAt == null, ct)
        ?? throw new DomainException("Abrí la caja antes de vender.");

    private async Task<decimal> PromoPercentAsync(PosDbContext db, Product product, PosTerminal terminal, CancellationToken ct)
    {
        var now = _clock.Now;
        var promos = await db.Promotions.AsNoTracking()
            .Where(p => p.IsActive && (p.StartsOn == null || p.StartsOn <= now) && (p.EndsOn == null || p.EndsOn >= now))
            .Where(p => p.ProductId == product.Id || (p.ProductId == null && p.FamilyId == product.FamilyId))
            .Select(p => p.Percent)
            .ToListAsync(ct);
        var best = promos.Count == 0 ? 0 : promos.Max();
        var cap = SaleMath.DiscountCap(product.MaxDiscountPercent, terminal.MaxDiscountPercent);
        return Math.Min(best, cap);
    }

    private static async Task EnsureReservedStockAsync(PosDbContext db, Product product, Sale sale, PosTerminal terminal, CancellationToken ct)
    {
        if (!product.TrackStock)
            return;

        var mine = sale.Lines.Where(l => l.ProductId == product.Id).Sum(l => l.Quantity);
        if (mine <= 0 || terminal.AllowNegativeQty)
            return;

        var others = await ReservedByOthersAsync(db, product.Id, sale.Id, ct);
        if (product.Stock - others < mine)
            throw new DomainException($"No hay stock suficiente de {product.Name}. Disponible: {Money.Qty(Math.Max(0, product.Stock - others))}.");
    }

    private static async Task<decimal> ReservedByOthersAsync(PosDbContext db, int productId, int saleId, CancellationToken ct)
    {
        var quantities = await db.SaleLines
            .Where(l => l.ProductId == productId && l.SaleId != saleId && (l.Sale!.Status == SaleStatus.Abierta || l.Sale.Status == SaleStatus.EnEspera))
            .Select(l => l.Quantity)
            .ToListAsync(ct);
        return quantities.Sum();
    }

    private static async Task FreeTableAsync(PosDbContext db, int tableId, CancellationToken ct)
    {
        var table = await db.Tables.FirstOrDefaultAsync(t => t.Id == tableId, ct);
        if (table != null)
            table.State = TableState.Libre;
    }

    private async Task ReverseAccountAsync(PosDbContext db, Sale sale, int userId, string note, CancellationToken ct)
    {
        var amount = sale.Payments.Where(p => p.Kind == PaymentKind.CuentaCorriente).Sum(p => p.Amount);
        if (amount <= 0 || sale.CustomerId is not int customerId)
            return;

        db.LedgerEntries.Add(new LedgerEntry
        {
            CustomerId = customerId,
            SaleId = sale.Id,
            UserId = userId,
            Kind = LedgerKind.Credito,
            Amount = amount,
            Note = note,
            CreatedAt = _clock.Now
        });
        await Task.CompletedTask;
        _ = ct;
    }

    private static void Recalculate(Sale sale)
    {
        var ordered = sale.Lines.OrderBy(l => l.Position).ThenBy(l => l.Id).ToList();
        var result = SaleMath.Calculate(
            ordered.Select(l => new LineCalcInput(l.Quantity, l.UnitPrice, l.DiscountPercent, l.VatRate)).ToList(),
            sale.TicketDiscountPercent);
        for (var i = 0; i < ordered.Count; i++)
        {
            var line = ordered[i];
            var calc = result.Lines[i];
            line.Gross = calc.Gross;
            line.DiscountAmount = calc.Discount;
            line.Total = calc.Subtotal;
            line.Payable = calc.Payable;
            line.NetAmount = calc.Net;
            line.VatAmount = calc.Vat;
        }

        sale.Subtotal = result.Subtotal;
        sale.DiscountTotal = result.LineDiscount + result.TicketDiscount;
        sale.VatTotal = result.Vat;
        sale.Total = result.Total;
    }

    private static async Task<SaleSnapshot> SnapshotAsync(PosDbContext db, int saleId, CancellationToken ct)
    {
        var sale = await db.Sales.AsNoTracking()
            .Include(s => s.Lines)
            .Include(s => s.Customer)
            .Include(s => s.OpenedBy)
            .Include(s => s.Table!).ThenInclude(t => t.Zone)
            .FirstAsync(s => s.Id == saleId, ct);
        var openedBy = sale.OpenedBy is null
            ? ""
            : (string.IsNullOrWhiteSpace(sale.OpenedBy.DisplayName) ? sale.OpenedBy.Username : sale.OpenedBy.DisplayName.Trim());
        return new SaleSnapshot(
            sale.Id,
            sale.Status,
            sale.TableId,
            TableLabel(sale.Table),
            sale.CustomerId,
            sale.Customer?.Name ?? "Consumidor Final",
            sale.Customer?.AllowCurrentAccount == true,
            sale.Customer?.PriceList ?? 1,
            sale.TicketDiscountPercent,
            sale.Subtotal,
            sale.DiscountTotal,
            sale.VatTotal,
            sale.Total,
            sale.ChangeAmount,
            sale.TicketNumber,
            sale.Note,
            sale.OpenedAt,
            sale.Lines.OrderBy(l => l.Position).Select(l => new SaleLineSnapshot(
                l.Id, l.ProductId, l.Position, l.Name, l.Code, l.Quantity, l.UnitPrice, l.DiscountPercent, l.Total, l.VatRate, l.Note, l.SentToKitchen, l.Unit)).ToList(),
            openedBy);
    }

    private static PosProductRow ToPos(Product product, int priceList) => new(
        product.Id,
        product.Code,
        product.Name,
        product.Family?.Name ?? "",
        product.Family?.Color ?? "#1F6F8B",
        priceList == 2 && product.Price2 > 0 ? product.Price2 : product.Price,
        product.Stock,
        product.TrackStock,
        product.Unit,
        product.Barcode);

    private static string? TableLabel(DiningTable? table)
    {
        if (table is null)
            return null;
        var name = string.IsNullOrWhiteSpace(table.Name) ? $"Mesa {table.Number}" : table.Name.Trim();
        return table.Zone is null ? name : $"{name} ({table.Zone.Name})";
    }

    private static string Trim(string? value, int max)
    {
        var text = (value ?? "").Trim();
        return text.Length <= max ? text : text[..max];
    }
}
