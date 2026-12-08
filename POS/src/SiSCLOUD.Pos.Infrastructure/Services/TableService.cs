using Microsoft.EntityFrameworkCore;
using SiSCLOUD.Pos.Domain;
using SiSCLOUD.Pos.Infrastructure.Persistence;

namespace SiSCLOUD.Pos.Infrastructure.Services;

public sealed class TableService
{
    private readonly IDbContextFactory<PosDbContext> _factory;

    public TableService(IDbContextFactory<PosDbContext> factory) => _factory = factory;

    public async Task<IReadOnlyList<ZoneRow>> ZonesAsync(CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await db.Zones.AsNoTracking().OrderBy(z => z.SortOrder).ThenBy(z => z.Name)
            .Select(z => new ZoneRow(z.Id, z.Name, z.SortOrder))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<TableRow>> TablesAsync(CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var tables = await db.Tables.AsNoTracking().Include(t => t.Zone).OrderBy(t => t.Number).ToListAsync(ct);
        var opens = await db.Sales.AsNoTracking()
            .Where(s => s.TableId != null && (s.Status == SaleStatus.Abierta || s.Status == SaleStatus.EnEspera))
            .Select(s => new
            {
                s.TableId,
                s.Total,
                s.OpenedAt,
                User = s.OpenedBy == null ? "" : (s.OpenedBy.DisplayName != "" ? s.OpenedBy.DisplayName : s.OpenedBy.Username)
            })
            .ToListAsync(ct);
        var byTable = opens.GroupBy(s => s.TableId!.Value).ToDictionary(g => g.Key, g => (
            Total: g.Sum(x => x.Total),
            User: g.OrderByDescending(x => x.OpenedAt).Select(x => x.User).FirstOrDefault(u => u.Length > 0) ?? ""));
        return tables.Select(t =>
        {
            var open = byTable.GetValueOrDefault(t.Id);
            return new TableRow(
                t.Id,
                t.ZoneId,
                t.Zone?.Name ?? "",
                t.Number,
                t.Name,
                t.PosX,
                t.PosY,
                t.IsRound,
                t.IsLarge,
                t.State,
                open.Total,
                open.User ?? "");
        }).ToList();
    }

    public async Task<int> AddZoneAsync(string name, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("La zona necesita un nombre.");

        await using var db = await _factory.CreateDbContextAsync(ct);
        var trimmed = name.Trim();
        if (await db.Zones.AnyAsync(z => z.Name == trimmed, ct))
            throw new DomainException("Ya existe esa zona.");
        var order = await db.Zones.Select(z => (int?)z.SortOrder).MaxAsync(ct) ?? 0;
        var zone = new DiningZone { Name = trimmed, SortOrder = order + 1 };
        db.Zones.Add(zone);
        await db.SaveChangesAsync(ct);
        return zone.Id;
    }

    public async Task RenameZoneAsync(int zoneId, string name, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("La zona necesita un nombre.");
        await using var db = await _factory.CreateDbContextAsync(ct);
        var zone = await db.Zones.FirstAsync(z => z.Id == zoneId, ct);
        zone.Name = name.Trim();
        await db.SaveChangesAsync(ct);
    }

    public async Task<TableRow> AddTableAsync(int zoneId, string name, CancellationToken ct = default)
    {
        var trimmed = RequireName(name);
        await using var db = await _factory.CreateDbContextAsync(ct);
        await EnsureNameAvailableAsync(db, null, trimmed, ct);
        var company = await db.Companies.FirstAsync(ct);
        if (!company.UseTables)
            throw new DomainException("Las mesas están desactivadas en la configuración.");
        var count = await db.Tables.CountAsync(ct);
        if (count >= company.TableCount)
            throw new DomainException($"La empresa tiene {company.TableCount} mesas. Subí la cantidad en Configuración.");
        if (!await db.Zones.AnyAsync(z => z.Id == zoneId, ct))
            throw new DomainException("No encuentro la zona.");

        var number = (await db.Tables.MaxAsync(t => (int?)t.Number, ct) ?? 0) + 1;
        var table = new DiningTable
        {
            ZoneId = zoneId,
            Number = number,
            Name = trimmed,
            PosX = 28,
            PosY = 28,
            State = TableState.Libre
        };
        db.Tables.Add(table);
        await db.SaveChangesAsync(ct);
        var zone = await db.Zones.Where(z => z.Id == zoneId).Select(z => z.Name).FirstAsync(ct);
        return new TableRow(table.Id, zoneId, zone, table.Number, trimmed, table.PosX, table.PosY, false, false, TableState.Libre, 0, "");
    }

    public async Task SaveLayoutAsync(IReadOnlyList<TableRow> tables, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var ids = tables.Select(t => t.Id).ToHashSet();
        var current = await db.Tables.Where(t => ids.Contains(t.Id)).ToListAsync(ct);
        foreach (var row in tables)
        {
            var table = current.FirstOrDefault(t => t.Id == row.Id);
            if (table is null)
                continue;
            table.PosX = row.X;
            table.PosY = row.Y;
            table.IsRound = row.IsRound;
            table.IsLarge = row.IsLarge;
            table.Name = row.Name.Trim();
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task RenameTableAsync(int tableId, string name, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var table = await db.Tables.FirstOrDefaultAsync(t => t.Id == tableId, ct)
            ?? throw new DomainException("No encuentro la mesa.");
        if (table.State != TableState.Libre)
            throw new DomainException("Solo se puede cambiar el nombre de una mesa libre.");

        var trimmed = Collapse(name);
        if (trimmed.Length > 0)
            await EnsureNameAvailableAsync(db, tableId, trimmed, ct);

        table.Name = trimmed;
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteTableAsync(int tableId, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var table = await db.Tables.FirstAsync(t => t.Id == tableId, ct);
        if (table.State != TableState.Libre)
            throw new DomainException("Liberá la mesa antes de quitarla del mapa.");
        if (await db.Sales.AnyAsync(s => s.TableId == tableId && (s.Status == SaleStatus.Abierta || s.Status == SaleStatus.EnEspera), ct))
            throw new DomainException("La mesa tiene un pedido abierto.");
        db.Tables.Remove(table);
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteZoneAsync(int zoneId, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var zone = await db.Zones.Include(z => z.Tables).FirstOrDefaultAsync(z => z.Id == zoneId, ct)
            ?? throw new DomainException("No encuentro la zona.");
        if (zone.Tables.Any(t => t.State != TableState.Libre))
            throw new DomainException("Para borrar la zona, todas las mesas tienen que estar libres.");

        var ids = zone.Tables.Select(t => t.Id).ToList();
        if (ids.Count > 0 && await db.Sales.AnyAsync(s => s.TableId != null && ids.Contains(s.TableId.Value) && (s.Status == SaleStatus.Abierta || s.Status == SaleStatus.EnEspera), ct))
            throw new DomainException("Hay un pedido abierto en alguna mesa de la zona.");

        db.Tables.RemoveRange(zone.Tables);
        db.Zones.Remove(zone);
        await db.SaveChangesAsync(ct);
    }

    private static string RequireName(string name)
    {
        var trimmed = Collapse(name);
        if (trimmed.Length == 0)
            throw new DomainException("Escribí el nombre de la mesa.");
        if (trimmed.Length > 40)
            throw new DomainException("El nombre puede tener hasta 40 caracteres.");
        return trimmed;
    }

    private static string Collapse(string name) =>
        string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string NameKey(string value) =>
        string.Concat(value.Where(c => !char.IsWhiteSpace(c))).ToLowerInvariant();

    private static async Task EnsureNameAvailableAsync(PosDbContext db, int? exceptId, string name, CancellationToken ct)
    {
        if (name.Length > 40)
            throw new DomainException("El nombre puede tener hasta 40 caracteres.");
        var key = NameKey(name);
        var tables = await db.Tables.Where(t => exceptId == null || t.Id != exceptId)
            .Select(t => new { t.Name, t.Number })
            .ToListAsync(ct);
        var taken = tables.Any(t =>
        {
            var label = string.IsNullOrWhiteSpace(t.Name) ? $"Mesa {t.Number}" : t.Name;
            return NameKey(label) == key;
        });
        if (taken)
            throw new DomainException("Ese nombre ya existe.");
    }
}
