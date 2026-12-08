using Microsoft.EntityFrameworkCore;
using SiSCLOUD.Pos.Domain;
using SiSCLOUD.Pos.Infrastructure.Persistence;
using SiSCLOUD.Pos.Infrastructure.Services;

namespace SiSCLOUD.Pos.Infrastructure;

public sealed class AppServices
{
    public AppServices(IDbContextFactory<PosDbContext> factory, IClock clock)
    {
        Factory = factory;
        Clock = clock;
        Auth = new AuthService(factory);
        Sales = new SaleService(factory, clock);
        Cash = new CashService(factory, clock);
        Catalog = new CatalogService(factory, clock);
        Customers = new CustomerService(factory, clock);
        Tables = new TableService(factory);
        Reports = new ReportService(factory);
        Company = new CompanyService(factory);
    }

    public IDbContextFactory<PosDbContext> Factory { get; }
    public IClock Clock { get; }
    public AuthService Auth { get; }
    public SaleService Sales { get; }
    public CashService Cash { get; }
    public CatalogService Catalog { get; }
    public CustomerService Customers { get; }
    public TableService Tables { get; }
    public ReportService Reports { get; }
    public CompanyService Company { get; }

    public static AppServices Create(string connectionString, IClock? clock = null)
    {
        var options = new DbContextOptionsBuilder<PosDbContext>()
            .UseSqlServer(connectionString)
            .Options;
        return new AppServices(new PosDbContextFactory(options), clock ?? new ArgentinaClock());
    }

    public async Task InitializeAsync(CancellationToken ct = default)
    {
        await using var db = await Factory.CreateDbContextAsync(ct);
        await db.Database.MigrateAsync(ct);
        await DbSeeder.SeedAsync(db, Clock, ct);
    }
}
