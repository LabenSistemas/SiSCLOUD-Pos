using Microsoft.EntityFrameworkCore;
using SiSCLOUD.Pos.Domain;
using SiSCLOUD.Pos.Infrastructure.Persistence;

namespace SiSCLOUD.Pos.Infrastructure.Services;

public sealed class CatalogService
{
    private static readonly decimal[] VatRates = [0, 10.5m, 21, 27];
    private readonly IDbContextFactory<PosDbContext> _factory;
    private readonly IClock _clock;

    public CatalogService(IDbContextFactory<PosDbContext> factory, IClock clock)
    {
        _factory = factory;
        _clock = clock;
    }

    public async Task<IReadOnlyList<FamilyRow>> FamiliesAsync(CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await db.Families.AsNoTracking().OrderBy(f => f.SortOrder).ThenBy(f => f.Name)
            .Select(f => new FamilyRow(f.Id, f.Name, f.Color, f.SortOrder, f.IsActive, f.Products.Count))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<FamilyRow>> ActiveFamiliesAsync(CancellationToken ct = default)
    {
        var all = await FamiliesAsync(ct);
        return all.Where(f => f.IsActive).ToList();
    }

    public async Task SaveFamilyAsync(FamilyEditor editor, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(editor.Name))
            throw new DomainException("La familia necesita un nombre.");
        var color = string.IsNullOrWhiteSpace(editor.Color) ? "#1F6F8B" : editor.Color.Trim();
        if (!color.StartsWith('#') || (color.Length != 7 && color.Length != 4))
            throw new DomainException("El color tiene que ser un hexadecimal, por ejemplo #1F6F8B.");

        await using var db = await _factory.CreateDbContextAsync(ct);
        var name = editor.Name.Trim();
        if (await db.Families.AnyAsync(f => f.Name == name && f.Id != (editor.Id ?? 0), ct))
            throw new DomainException("Ya existe una familia con ese nombre.");

        var family = editor.Id is int id
            ? await db.Families.FirstAsync(f => f.Id == id, ct)
            : new Family();
        family.Name = name;
        family.Color = color;
        family.SortOrder = editor.SortOrder;
        family.IsActive = editor.IsActive;
        if (editor.Id is null)
            db.Families.Add(family);
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteFamilyAsync(int id, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var family = await db.Families.FirstOrDefaultAsync(f => f.Id == id, ct)
            ?? throw new DomainException("No se encontró la familia.");
        var products = await db.Products.CountAsync(p => p.FamilyId == id, ct);
        if (products > 0)
            throw new DomainException(products == 1
                ? "No se puede borrar. Tiene 1 producto."
                : $"No se puede borrar. Tiene {products} productos.");
        db.Families.Remove(family);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<SupplierRow>> SuppliersAsync(CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await db.Suppliers.AsNoTracking().OrderBy(s => s.Name)
            .Select(s => new SupplierRow(s.Id, s.Name, s.Phone, s.Email, s.IsActive))
            .ToListAsync(ct);
    }

    public async Task SaveSupplierAsync(SupplierEditor editor, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(editor.Name))
            throw new DomainException("El proveedor necesita un nombre.");

        await using var db = await _factory.CreateDbContextAsync(ct);
        var supplier = editor.Id is int id
            ? await db.Suppliers.FirstAsync(s => s.Id == id, ct)
            : new Supplier();
        supplier.Name = editor.Name.Trim();
        supplier.Phone = editor.Phone.Trim();
        supplier.Email = editor.Email.Trim();
        supplier.Note = editor.Note.Trim();
        supplier.IsActive = editor.IsActive;
        if (editor.Id is null)
            db.Suppliers.Add(supplier);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<ProductListRow>> ProductsAsync(string? term, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var query = db.Products.AsNoTracking().Include(p => p.Family).AsQueryable();
        if (!string.IsNullOrWhiteSpace(term))
        {
            var text = term.Trim();
            query = query.Where(p => p.Name.Contains(text) || p.Code.Contains(text) || p.Barcode == text);
        }

        var rows = await query.OrderBy(p => p.Name).Take(500).ToListAsync(ct);
        return rows.Select(p => new ProductListRow(
            p.Id, p.Code, p.Name, p.Family?.Name ?? "", p.Kind.ToString(), p.Price, p.Price2, p.VatRate, p.Stock, p.MinStock, p.IsActive, p.Barcode)).ToList();
    }

    public async Task<IReadOnlyList<PriceCatalogRow>> PriceCatalogAsync(
        string? term, int? familyId, int? supplierId, ProductKind? kind, bool? active, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var query = db.Products.AsNoTracking().Include(p => p.Family).Include(p => p.Supplier).AsQueryable();
        if (!string.IsNullOrWhiteSpace(term))
        {
            var text = term.Trim();
            query = query.Where(p => p.Name.Contains(text) || p.Code.Contains(text) || p.Barcode == text);
        }

        if (familyId is int family)
            query = query.Where(p => p.FamilyId == family);
        if (supplierId is int supplier)
            query = query.Where(p => p.SupplierId == supplier);
        if (kind is ProductKind productKind)
            query = query.Where(p => p.Kind == productKind);
        if (active is bool isActive)
            query = query.Where(p => p.IsActive == isActive);

        var rows = await query.OrderBy(p => p.Name).ToListAsync(ct);
        return rows.Select(p => new PriceCatalogRow(
            p.Id, p.Code, p.Name, p.Family?.Name ?? "", p.Supplier?.Name ?? "", p.Kind.ToString(), p.Price, p.Cost, p.IsActive)).ToList();
    }

    public async Task<int> UpdatePricesAsync(IReadOnlyList<PriceChange> changes, bool percent, bool whole, CancellationToken ct = default)
    {
        if (changes.Count == 0)
            throw new DomainException("No hay cambios para guardar.");

        await using var db = await _factory.CreateDbContextAsync(ct);
        var ids = changes.Select(c => c.ProductId).Distinct().ToList();
        var products = await db.Products.Where(p => ids.Contains(p.Id)).ToListAsync(ct);
        var planned = new List<(Product Product, decimal? Price, decimal? Cost)>();
        foreach (var change in changes)
        {
            var product = products.FirstOrDefault(p => p.Id == change.ProductId)
                ?? throw new DomainException("No se encontró un producto del listado.");
            var price = PriceAdjust.Apply(product.Price, change.Price, percent, whole);
            var cost = PriceAdjust.Apply(product.Cost, change.Cost, percent, whole);
            if (price is null && cost is null)
                continue;
            planned.Add((product, price, cost));
        }

        if (planned.Count == 0)
            throw new DomainException("No hay cambios para guardar.");

        foreach (var item in planned)
        {
            if (item.Price is decimal price)
                item.Product.Price = price;
            if (item.Cost is decimal cost)
                item.Product.Cost = cost;
        }

        await db.SaveChangesAsync(ct);
        return planned.Count;
    }

    public async Task<ProductEditor> GetProductAsync(int id, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var p = await db.Products.AsNoTracking().FirstAsync(x => x.Id == id, ct);
        return new ProductEditor(p.Id, p.Code, p.Name, p.FamilyId, p.SupplierId, p.Kind, p.IsActive, p.Barcode, p.Description, p.Price, p.Price2, p.VatRate, p.MaxDiscountPercent, p.Cost, p.Stock, p.MinStock, p.TrackStock, p.Unit);
    }

    public async Task<string> NextCodeAsync(CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var codes = await db.Products.Select(p => p.Code).ToListAsync(ct);
        var max = 1000;
        foreach (var code in codes)
        {
            if (int.TryParse(code, out var number) && number > max)
                max = number;
        }

        return (max + 1).ToString();
    }

    public async Task<int> SaveProductAsync(ProductEditor editor, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(editor.Code) || string.IsNullOrWhiteSpace(editor.Name))
            throw new DomainException("El código y el nombre son obligatorios.");
        if (editor.Price < 0 || editor.Price2 < 0 || editor.Cost < 0)
            throw new DomainException("Los precios y el costo no pueden ser negativos.");
        if (!VatRates.Contains(editor.VatRate))
            throw new DomainException("El IVA tiene que ser 0, 10,5, 21 o 27.");
        if (editor.MaxDiscountPercent < 0 || editor.MaxDiscountPercent > 100)
            throw new DomainException("El tope de descuento tiene que estar entre 0 y 100.");

        await using var db = await _factory.CreateDbContextAsync(ct);
        if (!await db.Families.AnyAsync(f => f.Id == editor.FamilyId, ct))
            throw new DomainException("Elegí una familia.");

        var code = editor.Code.Trim();
        if (await db.Products.AnyAsync(p => p.Code == code && p.Id != (editor.Id ?? 0), ct))
            throw new DomainException("Ya existe un producto con ese código.");

        var barcode = string.IsNullOrWhiteSpace(editor.Barcode) ? null : editor.Barcode.Trim();
        if (barcode != null && await db.Products.AnyAsync(p => p.Barcode == barcode && p.Id != (editor.Id ?? 0), ct))
            throw new DomainException("Ya existe un producto con ese código de barras.");

        var product = editor.Id is int id
            ? await db.Products.FirstAsync(p => p.Id == id, ct)
            : new Product();
        var previousStock = product.Stock;
        product.Code = code;
        product.Name = editor.Name.Trim();
        product.FamilyId = editor.FamilyId;
        product.SupplierId = editor.SupplierId;
        product.Kind = editor.Kind;
        product.IsActive = editor.IsActive;
        product.Barcode = barcode;
        product.Description = editor.Description.Trim();
        product.Price = Money.Round(editor.Price);
        product.Price2 = Money.Round(editor.Price2);
        product.VatRate = editor.VatRate;
        product.MaxDiscountPercent = editor.MaxDiscountPercent;
        product.Cost = Money.Round(editor.Cost);
        product.MinStock = editor.MinStock;
        product.TrackStock = editor.Kind != ProductKind.Servicio && editor.TrackStock;
        product.Unit = editor.Unit;
        if (editor.Id is null)
        {
            product.Stock = editor.Stock;
            db.Products.Add(product);
        }

        await db.SaveChangesAsync(ct);
        if (editor.Id is null && product.TrackStock && product.Stock != 0)
        {
            db.StockMovements.Add(new StockMovement
            {
                ProductId = product.Id,
                Kind = StockMovementKind.Ajuste,
                Quantity = product.Stock,
                BalanceAfter = product.Stock,
                Reason = "Stock inicial",
                CreatedAt = _clock.Now
            });
            await db.SaveChangesAsync(ct);
        }

        _ = previousStock;
        return product.Id;
    }

    public async Task AdjustStockAsync(int productId, int userId, decimal quantity, string reason, CancellationToken ct = default)
    {
        if (quantity == 0)
            throw new DomainException("La cantidad del ajuste no puede ser cero.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainException("Escribí el motivo del ajuste.");

        await using var db = await _factory.CreateDbContextAsync(ct);
        var product = await db.Products.FirstAsync(p => p.Id == productId, ct);
        if (!product.TrackStock)
            throw new DomainException("Ese producto no controla stock.");
        var next = product.Stock + quantity;
        if (next < 0)
            throw new DomainException("El stock no puede quedar negativo.");

        product.Stock = next;
        db.StockMovements.Add(new StockMovement
        {
            ProductId = product.Id,
            UserId = userId,
            Kind = StockMovementKind.Ajuste,
            Quantity = quantity,
            BalanceAfter = next,
            Reason = reason.Trim(),
            CreatedAt = _clock.Now
        });
        await db.SaveChangesAsync(ct);
    }

    public async Task<CountProduct?> FindCountExactAsync(string term, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(term))
            return null;

        var text = term.Trim();
        await using var db = await _factory.CreateDbContextAsync(ct);
        var product = await db.Products.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Barcode == text || p.Code == text, ct);
        return product is null ? null : ToCount(product);
    }

    public async Task<IReadOnlyList<CountProduct>> SearchCountAsync(string? term, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var query = db.Products.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(term))
        {
            var text = term.Trim();
            query = query.Where(p => p.Name.Contains(text) || p.Code.Contains(text) || p.Barcode == text);
        }

        var rows = await query.OrderBy(p => p.Name).Take(40).ToListAsync(ct);
        return rows.Select(ToCount).ToList();
    }

    public async Task<int> ApplyCountAsync(int userId, IReadOnlyList<StockCountLine> lines, CancellationToken ct = default)
    {
        if (lines.Count == 0)
            throw new DomainException("El conteo está vacío.");
        if (lines.Any(l => l.Quantity < 0))
            throw new DomainException("La cantidad contada no puede ser negativa.");
        if (lines.GroupBy(l => l.ProductId).Any(g => g.Count() > 1))
            throw new DomainException("Hay un producto repetido en el conteo.");

        await using var db = await _factory.CreateDbContextAsync(ct);
        var ids = lines.Select(l => l.ProductId).ToList();
        var products = await db.Products.Where(p => ids.Contains(p.Id)).ToListAsync(ct);
        var planned = new List<(Product Product, decimal Quantity, decimal Delta)>();
        foreach (var line in lines)
        {
            var product = products.FirstOrDefault(p => p.Id == line.ProductId)
                ?? throw new DomainException("No se encontró un producto del conteo.");
            if (!product.TrackStock)
                throw new DomainException($"{product.Name} no controla stock.");
            planned.Add((product, line.Quantity, line.Quantity - product.Stock));
        }

        var changed = 0;
        foreach (var item in planned)
        {
            if (item.Delta == 0)
                continue;
            item.Product.Stock = item.Quantity;
            db.StockMovements.Add(new StockMovement
            {
                ProductId = item.Product.Id,
                UserId = userId,
                Kind = StockMovementKind.Ajuste,
                Quantity = item.Delta,
                BalanceAfter = item.Quantity,
                Reason = "Conteo de stock",
                CreatedAt = _clock.Now
            });
            changed++;
        }

        await db.SaveChangesAsync(ct);
        return changed;
    }

    private static CountProduct ToCount(Product product) =>
        new(product.Id, product.Code, product.Name, product.Barcode, product.Stock, product.TrackStock);

    public async Task ReceiveAsync(int supplierId, int userId, IReadOnlyList<ReceiptLine> lines, string? note, CancellationToken ct = default)
    {
        if (lines.Count == 0)
            throw new DomainException("Agregá al menos un producto al ingreso.");
        if (lines.Any(l => l.Quantity <= 0 || l.UnitCost < 0))
            throw new DomainException("La cantidad tiene que ser mayor a cero y el costo no puede ser negativo.");

        await using var db = await _factory.CreateDbContextAsync(ct);
        if (!await db.Suppliers.AnyAsync(s => s.Id == supplierId && s.IsActive, ct))
            throw new DomainException("Elegí un proveedor activo.");

        foreach (var line in lines)
        {
            var product = await db.Products.FirstAsync(p => p.Id == line.ProductId, ct);
            if (!product.TrackStock)
                throw new DomainException($"{product.Name} no controla stock.");
            product.Stock += line.Quantity;
            product.Cost = Money.Round(line.UnitCost);
            product.SupplierId = supplierId;
            db.StockMovements.Add(new StockMovement
            {
                ProductId = product.Id,
                UserId = userId,
                Kind = StockMovementKind.Ingreso,
                Quantity = line.Quantity,
                BalanceAfter = product.Stock,
                Reason = string.IsNullOrWhiteSpace(note) ? "Ingreso de mercadería" : note.Trim(),
                CreatedAt = _clock.Now
            });
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<PromotionRow>> PromotionsAsync(CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var rows = await db.Promotions.AsNoTracking().Include(p => p.Family).Include(p => p.Product).OrderBy(p => p.Name).ToListAsync(ct);
        return rows.Select(p => new PromotionRow(
            p.Id,
            p.Name,
            p.Product?.Name ?? p.Family?.Name ?? "Sin destino",
            p.Percent,
            p.IsActive)).ToList();
    }

    public async Task SavePromotionAsync(PromotionEditor editor, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(editor.Name))
            throw new DomainException("La promoción necesita un nombre.");
        if (editor.Percent <= 0 || editor.Percent > 100)
            throw new DomainException("El porcentaje tiene que ser mayor a 0 y hasta 100.");
        if (editor.ProductId is null && editor.FamilyId is null)
            throw new DomainException("Elegí un producto o una familia.");

        await using var db = await _factory.CreateDbContextAsync(ct);
        var promo = editor.Id is int id ? await db.Promotions.FirstAsync(p => p.Id == id, ct) : new Promotion();
        promo.Name = editor.Name.Trim();
        promo.ProductId = editor.ProductId;
        promo.FamilyId = editor.ProductId is null ? editor.FamilyId : null;
        promo.Percent = editor.Percent;
        promo.IsActive = editor.IsActive;
        if (editor.Id is null)
            db.Promotions.Add(promo);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<PaymentMethod>> PaymentMethodsAsync(CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await db.PaymentMethods.AsNoTracking().OrderBy(p => p.SortOrder).ToListAsync(ct);
    }
}
