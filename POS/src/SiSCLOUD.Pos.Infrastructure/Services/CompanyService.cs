using Microsoft.EntityFrameworkCore;
using SiSCLOUD.Pos.Domain;
using SiSCLOUD.Pos.Infrastructure.Persistence;

namespace SiSCLOUD.Pos.Infrastructure.Services;

public sealed class CompanyService
{
    private readonly IDbContextFactory<PosDbContext> _factory;

    public CompanyService(IDbContextFactory<PosDbContext> factory) => _factory = factory;

    public async Task<CompanyProfile> GetCompanyAsync(CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var company = await db.Companies.AsNoTracking().FirstAsync(ct);
        return new CompanyProfile(company.LegalName, company.TradeName, company.Cuit, company.Address, company.City, company.Phone, company.GrossIncome, company.Footer, company.TableCount, company.UseTables);
    }

    public async Task SaveCompanyAsync(CompanyProfile profile, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(profile.TradeName))
            throw new DomainException("El nombre de fantasía es obligatorio.");
        if (profile.TableCount < 0 || profile.TableCount > 200)
            throw new DomainException("La cantidad de mesas tiene que estar entre 0 y 200.");

        var cuit = string.IsNullOrWhiteSpace(profile.Cuit) ? "" : Documents.NormalizeCuit(profile.Cuit)!;
        await using var db = await _factory.CreateDbContextAsync(ct);
        var tables = await db.Tables.CountAsync(ct);
        if (profile.UseTables && profile.TableCount < tables)
            throw new DomainException($"Ya hay {tables} mesas cargadas. La cantidad no puede ser menor.");

        var company = await db.Companies.FirstAsync(ct);
        company.LegalName = profile.LegalName.Trim();
        company.TradeName = profile.TradeName.Trim();
        company.Cuit = cuit;
        company.Address = profile.Address.Trim();
        company.City = profile.City.Trim();
        company.Phone = profile.Phone.Trim();
        company.GrossIncome = profile.GrossIncome.Trim();
        company.Footer = string.IsNullOrWhiteSpace(profile.Footer) ? "Gracias por su compra" : profile.Footer.Trim();
        company.TableCount = profile.TableCount;
        company.UseTables = profile.UseTables;
        await db.SaveChangesAsync(ct);
    }

    public async Task<TerminalProfile> GetTerminalAsync(int terminalId, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var terminal = await db.Terminals.AsNoTracking().FirstAsync(t => t.Id == terminalId, ct);
        return Map(terminal);
    }

    public async Task SaveTerminalAsync(TerminalProfile profile, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(profile.Description))
            throw new DomainException("La caja necesita un nombre.");
        if (profile.MaxDiscountPercent < 0 || profile.MaxDiscountPercent > 100)
            throw new DomainException("El tope de descuento tiene que estar entre 0 y 100.");

        await using var db = await _factory.CreateDbContextAsync(ct);
        var terminal = await db.Terminals.FirstAsync(t => t.Id == profile.Id, ct);
        if (profile.DefaultCustomerId is int customerId && !await db.Customers.AnyAsync(c => c.Id == customerId, ct))
            throw new DomainException("No encuentro el cliente predeterminado.");

        terminal.Description = profile.Description.Trim();
        terminal.IsActive = profile.IsActive;
        terminal.MaxDiscountPercent = profile.MaxDiscountPercent;
        terminal.AllowPriceEdit = profile.AllowPriceEdit;
        terminal.AllowQtyEdit = profile.AllowQtyEdit;
        terminal.AllowNegativeQty = profile.AllowNegativeQty;
        terminal.GroupIdenticalLines = profile.GroupIdenticalLines;
        terminal.DefaultCustomerId = profile.DefaultCustomerId;
        await db.SaveChangesAsync(ct);
    }

    public async Task SetPaymentActiveAsync(PaymentKind kind, bool active, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var method = await db.PaymentMethods.FirstAsync(p => p.Kind == kind, ct);
        if (kind == PaymentKind.Efectivo && !active)
            throw new DomainException("El efectivo no se puede desactivar.");
        method.IsActive = active;
        await db.SaveChangesAsync(ct);
    }

    private static TerminalProfile Map(PosTerminal terminal) => new(
        terminal.Id,
        terminal.Description,
        terminal.PointOfSale,
        terminal.IsActive,
        terminal.MaxDiscountPercent,
        terminal.AllowPriceEdit,
        terminal.AllowQtyEdit,
        terminal.AllowNegativeQty,
        terminal.GroupIdenticalLines,
        terminal.DefaultCustomerId);
}
