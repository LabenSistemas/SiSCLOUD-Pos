using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using SiSCLOUD.Pos.Domain;

namespace SiSCLOUD.Pos.Infrastructure.Persistence;

public sealed class PosDbContext : DbContext
{
    public PosDbContext(DbContextOptions<PosDbContext> options) : base(options)
    {
    }

    public DbSet<Company> Companies => Set<Company>();
    public DbSet<PosTerminal> Terminals => Set<PosTerminal>();
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<Family> Families => Set<Family>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Promotion> Promotions => Set<Promotion>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<PaymentMethod> PaymentMethods => Set<PaymentMethod>();
    public DbSet<CashShift> CashShifts => Set<CashShift>();
    public DbSet<CashMovement> CashMovements => Set<CashMovement>();
    public DbSet<DiningZone> Zones => Set<DiningZone>();
    public DbSet<DiningTable> Tables => Set<DiningTable>();
    public DbSet<Sale> Sales => Set<Sale>();
    public DbSet<SaleLine> SaleLines => Set<SaleLine>();
    public DbSet<SalePayment> SalePayments => Set<SalePayment>();
    public DbSet<LedgerEntry> LedgerEntries => Set<LedgerEntry>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Company>(e =>
        {
            e.Property(x => x.LegalName).HasMaxLength(120);
            e.Property(x => x.TradeName).HasMaxLength(120);
            e.Property(x => x.Cuit).HasMaxLength(13);
            e.Property(x => x.Address).HasMaxLength(160);
            e.Property(x => x.City).HasMaxLength(80);
            e.Property(x => x.Phone).HasMaxLength(40);
            e.Property(x => x.GrossIncome).HasMaxLength(40);
            e.Property(x => x.Footer).HasMaxLength(240);
        });

        modelBuilder.Entity<PosTerminal>(e =>
        {
            e.Property(x => x.Description).HasMaxLength(80);
            e.Property(x => x.MaxDiscountPercent).HasPrecision(5, 2);
            e.HasOne(x => x.DefaultCustomer).WithMany().HasForeignKey(x => x.DefaultCustomerId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<AppUser>(e =>
        {
            e.Property(x => x.Username).HasMaxLength(40);
            e.Property(x => x.DisplayName).HasMaxLength(80);
            e.Property(x => x.PasswordHash).HasMaxLength(200);
            e.HasIndex(x => x.Username).IsUnique();
        });

        modelBuilder.Entity<Family>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(60);
            e.Property(x => x.Color).HasMaxLength(9);
            e.HasIndex(x => x.Name).IsUnique();
        });

        modelBuilder.Entity<Supplier>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(120);
            e.Property(x => x.Phone).HasMaxLength(40);
            e.Property(x => x.Email).HasMaxLength(120);
            e.Property(x => x.Note).HasMaxLength(240);
        });

        modelBuilder.Entity<Product>(e =>
        {
            e.Property(x => x.Code).HasMaxLength(40);
            e.Property(x => x.Name).HasMaxLength(160);
            e.Property(x => x.Barcode).HasMaxLength(40);
            e.Property(x => x.Description).HasMaxLength(400);
            e.Property(x => x.Price).HasPrecision(18, 2);
            e.Property(x => x.Price2).HasPrecision(18, 2);
            e.Property(x => x.VatRate).HasPrecision(5, 2);
            e.Property(x => x.MaxDiscountPercent).HasPrecision(5, 2);
            e.Property(x => x.Cost).HasPrecision(18, 2);
            e.Property(x => x.Stock).HasPrecision(18, 3);
            e.Property(x => x.MinStock).HasPrecision(18, 3);
            e.HasIndex(x => x.Code).IsUnique();
            e.HasOne(x => x.Family).WithMany(x => x.Products).HasForeignKey(x => x.FamilyId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Supplier).WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<Promotion>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(80);
            e.Property(x => x.Percent).HasPrecision(5, 2);
            e.HasOne(x => x.Family).WithMany().HasForeignKey(x => x.FamilyId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Customer>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(120);
            e.Property(x => x.Document).HasMaxLength(20);
            e.Property(x => x.Phone).HasMaxLength(40);
            e.Property(x => x.Email).HasMaxLength(120);
            e.Property(x => x.Address).HasMaxLength(160);
        });

        modelBuilder.Entity<PaymentMethod>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(40);
            e.HasIndex(x => x.Kind).IsUnique();
        });

        modelBuilder.Entity<CashShift>(e =>
        {
            e.Property(x => x.OpeningAmount).HasPrecision(18, 2);
            e.Property(x => x.CountedAmount).HasPrecision(18, 2);
            e.Property(x => x.ExpectedAmount).HasPrecision(18, 2);
            e.Property(x => x.Difference).HasPrecision(18, 2);
            e.Property(x => x.Note).HasMaxLength(240);
            e.HasOne(x => x.Terminal).WithMany().HasForeignKey(x => x.TerminalId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.OpenedBy).WithMany().HasForeignKey(x => x.OpenedByUserId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<CashMovement>(e =>
        {
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.Property(x => x.Reason).HasMaxLength(160);
            e.HasOne(x => x.Shift).WithMany(x => x.Movements).HasForeignKey(x => x.ShiftId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<DiningZone>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(40);
        });

        modelBuilder.Entity<DiningTable>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(40);
            e.HasIndex(x => x.Number).IsUnique();
            e.HasOne(x => x.Zone).WithMany(x => x.Tables).HasForeignKey(x => x.ZoneId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Sale>(e =>
        {
            e.Property(x => x.TicketDiscountPercent).HasPrecision(5, 2);
            e.Property(x => x.Subtotal).HasPrecision(18, 2);
            e.Property(x => x.DiscountTotal).HasPrecision(18, 2);
            e.Property(x => x.VatTotal).HasPrecision(18, 2);
            e.Property(x => x.Total).HasPrecision(18, 2);
            e.Property(x => x.ChangeAmount).HasPrecision(18, 2);
            e.Property(x => x.TicketNumber).HasMaxLength(20);
            e.Property(x => x.Note).HasMaxLength(240);
            e.HasIndex(x => x.TicketNumber);
            e.HasIndex(x => new { x.TerminalId, x.Status });
            e.HasOne(x => x.Terminal).WithMany().HasForeignKey(x => x.TerminalId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.OpenedBy).WithMany().HasForeignKey(x => x.OpenedByUserId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Table).WithMany().HasForeignKey(x => x.TableId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<SaleLine>(e =>
        {
            e.Property(x => x.Code).HasMaxLength(40);
            e.Property(x => x.Name).HasMaxLength(160);
            e.Property(x => x.Quantity).HasPrecision(18, 3);
            e.Property(x => x.UnitPrice).HasPrecision(18, 2);
            e.Property(x => x.DiscountPercent).HasPrecision(5, 2);
            e.Property(x => x.VatRate).HasPrecision(5, 2);
            e.Property(x => x.Gross).HasPrecision(18, 2);
            e.Property(x => x.DiscountAmount).HasPrecision(18, 2);
            e.Property(x => x.NetAmount).HasPrecision(18, 2);
            e.Property(x => x.VatAmount).HasPrecision(18, 2);
            e.Property(x => x.Total).HasPrecision(18, 2);
            e.Property(x => x.Payable).HasPrecision(18, 2);
            e.Property(x => x.Note).HasMaxLength(160);
            e.HasOne(x => x.Sale).WithMany(x => x.Lines).HasForeignKey(x => x.SaleId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<SalePayment>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(40);
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.Property(x => x.Reference).HasMaxLength(80);
            e.HasOne(x => x.Sale).WithMany(x => x.Payments).HasForeignKey(x => x.SaleId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<LedgerEntry>(e =>
        {
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.Property(x => x.Note).HasMaxLength(160);
            e.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<StockMovement>(e =>
        {
            e.Property(x => x.Quantity).HasPrecision(18, 3);
            e.Property(x => x.BalanceAfter).HasPrecision(18, 3);
            e.Property(x => x.Reason).HasMaxLength(160);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}

public sealed class PosDbContextFactory : IDbContextFactory<PosDbContext>
{
    private readonly DbContextOptions<PosDbContext> _options;

    public PosDbContextFactory(DbContextOptions<PosDbContext> options) => _options = options;

    public PosDbContext CreateDbContext() => new(_options);
}

public sealed class DesignTimePosDbContextFactory : IDesignTimeDbContextFactory<PosDbContext>
{
    public PosDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<PosDbContext>()
            .UseSqlServer("Server=(localdb);Database=SiSCLOUD_AllInOne;Trusted_Connection=True;TrustServerCertificate=True;Encrypt=True")
            .Options;
        return new PosDbContext(options);
    }
}
