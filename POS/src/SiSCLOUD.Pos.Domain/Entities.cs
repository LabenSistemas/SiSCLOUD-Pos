namespace SiSCLOUD.Pos.Domain;

public sealed class Company
{
    public int Id { get; set; }
    public string LegalName { get; set; } = "";
    public string TradeName { get; set; } = "";
    public string Cuit { get; set; } = "";
    public string Address { get; set; } = "";
    public string City { get; set; } = "";
    public string Phone { get; set; } = "";
    public string GrossIncome { get; set; } = "";
    public string Footer { get; set; } = "Gracias por su compra";
    public int TableCount { get; set; } = 12;
    public bool UseTables { get; set; } = true;
}

public sealed class PosTerminal
{
    public int Id { get; set; }
    public string Description { get; set; } = "Caja 1";
    public int PointOfSale { get; set; } = 1;
    public bool IsActive { get; set; } = true;
    public decimal MaxDiscountPercent { get; set; } = 15;
    public bool AllowPriceEdit { get; set; }
    public bool AllowQtyEdit { get; set; } = true;
    public bool AllowNegativeQty { get; set; }
    public bool GroupIdenticalLines { get; set; } = true;
    public int? DefaultCustomerId { get; set; }
    public Customer? DefaultCustomer { get; set; }
    public int NextNumber { get; set; } = 1;
}

public sealed class AppUser
{
    public int Id { get; set; }
    public string Username { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public UserRole Role { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class Family
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Color { get; set; } = "#1F6F8B";
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public List<Product> Products { get; set; } = [];
}

public sealed class Supplier
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Email { get; set; } = "";
    public string Note { get; set; } = "";
    public bool IsActive { get; set; } = true;
}

public sealed class Product
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public int FamilyId { get; set; }
    public Family? Family { get; set; }
    public int? SupplierId { get; set; }
    public Supplier? Supplier { get; set; }
    public ProductKind Kind { get; set; }
    public bool IsActive { get; set; } = true;
    public string? Barcode { get; set; }
    public string Description { get; set; } = "";
    public decimal Price { get; set; }
    public decimal Price2 { get; set; }
    public decimal VatRate { get; set; } = 21;
    public decimal MaxDiscountPercent { get; set; } = 100;
    public decimal Cost { get; set; }
    public decimal Stock { get; set; }
    public decimal MinStock { get; set; }
    public bool TrackStock { get; set; } = true;
    public SaleUnit Unit { get; set; }

    public bool IsSellable => IsActive && Kind != ProductKind.Insumo && Price > 0;
}

public sealed class Promotion
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int? FamilyId { get; set; }
    public Family? Family { get; set; }
    public int? ProductId { get; set; }
    public Product? Product { get; set; }
    public decimal Percent { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime? StartsOn { get; set; }
    public DateTime? EndsOn { get; set; }
}

public sealed class Customer
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string? Document { get; set; }
    public VatCondition VatCondition { get; set; }
    public string Phone { get; set; } = "";
    public string Email { get; set; } = "";
    public string Address { get; set; } = "";
    public int PriceList { get; set; } = 1;
    public bool AllowCurrentAccount { get; set; }
    public bool IsActive { get; set; } = true;
    public bool IsDefault { get; set; }
}

public sealed class PaymentMethod
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public PaymentKind Kind { get; set; }
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }
}

public sealed class CashShift
{
    public int Id { get; set; }
    public int TerminalId { get; set; }
    public PosTerminal? Terminal { get; set; }
    public int OpenedByUserId { get; set; }
    public AppUser? OpenedBy { get; set; }
    public int? ClosedByUserId { get; set; }
    public decimal OpeningAmount { get; set; }
    public decimal? CountedAmount { get; set; }
    public decimal? ExpectedAmount { get; set; }
    public decimal? Difference { get; set; }
    public DateTime OpenedAt { get; set; }
    public DateTime? ClosedAt { get; set; }
    public string Note { get; set; } = "";
    public List<CashMovement> Movements { get; set; } = [];
}

public sealed class CashMovement
{
    public int Id { get; set; }
    public int ShiftId { get; set; }
    public CashShift? Shift { get; set; }
    public int UserId { get; set; }
    public AppUser? User { get; set; }
    public CashMovementKind Kind { get; set; }
    public decimal Amount { get; set; }
    public string Reason { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}

public sealed class DiningZone
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int SortOrder { get; set; }
    public List<DiningTable> Tables { get; set; } = [];
}

public sealed class DiningTable
{
    public int Id { get; set; }
    public int ZoneId { get; set; }
    public DiningZone? Zone { get; set; }
    public int Number { get; set; }
    public string Name { get; set; } = "";
    public double PosX { get; set; }
    public double PosY { get; set; }
    public bool IsRound { get; set; }
    public bool IsLarge { get; set; }
    public TableState State { get; set; }
}

public sealed class Sale
{
    public int Id { get; set; }
    public int TerminalId { get; set; }
    public PosTerminal? Terminal { get; set; }
    public int OpenedByUserId { get; set; }
    public AppUser? OpenedBy { get; set; }
    public int? ClosedByUserId { get; set; }
    public int? CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public int? TableId { get; set; }
    public DiningTable? Table { get; set; }
    public int? CashShiftId { get; set; }
    public SaleStatus Status { get; set; }
    public decimal TicketDiscountPercent { get; set; }
    public decimal Subtotal { get; set; }
    public decimal DiscountTotal { get; set; }
    public decimal VatTotal { get; set; }
    public decimal Total { get; set; }
    public decimal ChangeAmount { get; set; }
    public string? TicketNumber { get; set; }
    public DateTime OpenedAt { get; set; }
    public DateTime? ClosedAt { get; set; }
    public string Note { get; set; } = "";
    public int? OriginalSaleId { get; set; }
    public List<SaleLine> Lines { get; set; } = [];
    public List<SalePayment> Payments { get; set; } = [];
}

public sealed class SaleLine
{
    public int Id { get; set; }
    public int SaleId { get; set; }
    public Sale? Sale { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public int Position { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public SaleUnit Unit { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal VatRate { get; set; }
    public decimal Gross { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal NetAmount { get; set; }
    public decimal VatAmount { get; set; }
    public decimal Total { get; set; }
    public decimal Payable { get; set; }
    public string Note { get; set; } = "";
    public bool SentToKitchen { get; set; }
}

public sealed class SalePayment
{
    public int Id { get; set; }
    public int SaleId { get; set; }
    public Sale? Sale { get; set; }
    public PaymentKind Kind { get; set; }
    public string Name { get; set; } = "";
    public decimal Amount { get; set; }
    public string Reference { get; set; } = "";
}

public sealed class LedgerEntry
{
    public int Id { get; set; }
    public int CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public int? SaleId { get; set; }
    public int UserId { get; set; }
    public LedgerKind Kind { get; set; }
    public decimal Amount { get; set; }
    public string Note { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}

public sealed class StockMovement
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public int UserId { get; set; }
    public StockMovementKind Kind { get; set; }
    public decimal Quantity { get; set; }
    public decimal BalanceAfter { get; set; }
    public string Reason { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public int? SaleId { get; set; }
}

public sealed record Session(
    int UserId,
    string Username,
    string DisplayName,
    UserRole Role,
    int TerminalId,
    string TerminalName,
    int PointOfSale);
