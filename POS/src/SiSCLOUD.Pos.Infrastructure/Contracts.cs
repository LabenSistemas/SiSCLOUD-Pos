using SiSCLOUD.Pos.Domain;

namespace SiSCLOUD.Pos.Infrastructure;

public sealed record SaleLineSnapshot(
    int Id,
    int ProductId,
    int Position,
    string Name,
    string Code,
    decimal Quantity,
    decimal UnitPrice,
    decimal DiscountPercent,
    decimal Total,
    decimal VatRate,
    string Note,
    bool SentToKitchen,
    SaleUnit Unit);

public sealed record SaleSnapshot(
    int Id,
    SaleStatus Status,
    int? TableId,
    string? TableLabel,
    int? CustomerId,
    string CustomerName,
    bool AllowCurrentAccount,
    int PriceList,
    decimal TicketDiscountPercent,
    decimal Subtotal,
    decimal DiscountTotal,
    decimal VatTotal,
    decimal Total,
    decimal ChangeAmount,
    string? TicketNumber,
    string Note,
    DateTime OpenedAt,
    IReadOnlyList<SaleLineSnapshot> Lines,
    string OpenedBy = "");

public sealed record ParkedSaleRow(int Id, DateTime OpenedAt, string CustomerName, decimal Total, int Items);

public sealed record PosProductRow(
    int Id,
    string Code,
    string Name,
    string Family,
    string Color,
    decimal Price,
    decimal Stock,
    bool TrackStock,
    SaleUnit Unit,
    string? Barcode);

public sealed record ProductEditor(
    int? Id,
    string Code,
    string Name,
    int FamilyId,
    int? SupplierId,
    ProductKind Kind,
    bool IsActive,
    string? Barcode,
    string Description,
    decimal Price,
    decimal Price2,
    decimal VatRate,
    decimal MaxDiscountPercent,
    decimal Cost,
    decimal Stock,
    decimal MinStock,
    bool TrackStock,
    SaleUnit Unit);

public sealed record PriceCatalogRow(
    int Id,
    string Code,
    string Name,
    string Family,
    string Supplier,
    string Kind,
    decimal Price,
    decimal Cost,
    bool Active);

public sealed record PriceChange(int ProductId, string? Price, string? Cost);

public sealed record CountProduct(int Id, string Code, string Name, string? Barcode, decimal Stock, bool TrackStock);

public sealed record StockCountLine(int ProductId, decimal Quantity);

public sealed record ProductListRow(
    int Id,
    string Code,
    string Name,
    string Family,
    string Kind,
    decimal Price,
    decimal Price2,
    decimal VatRate,
    decimal Stock,
    decimal MinStock,
    bool Active,
    string? Barcode);

public sealed record FamilyEditor(int? Id, string Name, string Color, int SortOrder, bool IsActive);

public sealed record FamilyRow(int Id, string Name, string Color, int SortOrder, bool IsActive, int Products);

public sealed record SupplierEditor(int? Id, string Name, string Phone, string Email, string Note, bool IsActive);

public sealed record SupplierRow(int Id, string Name, string Phone, string Email, bool IsActive);

public sealed record PromotionEditor(int? Id, string Name, int? FamilyId, int? ProductId, decimal Percent, bool IsActive);

public sealed record PromotionRow(int Id, string Name, string Target, decimal Percent, bool IsActive);

public sealed record CustomerEditor(
    int? Id,
    string Name,
    string? Document,
    VatCondition VatCondition,
    string Phone,
    string Email,
    string Address,
    int PriceList,
    bool AllowCurrentAccount,
    bool IsActive);

public sealed record CustomerRow(
    int Id,
    string Name,
    string? Document,
    string ConditionName,
    int PriceList,
    bool AllowCurrentAccount,
    bool IsDefault,
    bool IsActive,
    decimal Balance,
    VatCondition TaxCondition);

public sealed record LedgerRow(DateTime When, string Kind, decimal Amount, decimal BalanceAfter, string Note);

public sealed record CashSummary(
    int ShiftId,
    DateTime OpenedAt,
    string OpenedBy,
    decimal Opening,
    decimal CashSales,
    decimal Income,
    decimal Expense,
    decimal Expected,
    int TicketCount);

public sealed record CashMovementRow(DateTime When, string Concept, decimal? Income, decimal? Expense, decimal Balance, string User)
{
    public string WhenText => When.ToString("HH:mm", Money.Culture);
    public string IncomeText => Income is null ? "" : Money.Format(Income.Value);
    public string ExpenseText => Expense is null ? "" : Money.Format(Expense.Value);
    public string BalanceText => Money.Format(Balance);
}

public sealed record TableRow(
    int Id,
    int ZoneId,
    string Zone,
    int Number,
    string Name,
    double X,
    double Y,
    bool IsRound,
    bool IsLarge,
    TableState State,
    decimal OpenTotal,
    string OpenedBy);

public sealed record ZoneRow(int Id, string Name, int SortOrder);

public sealed record ReceiptLine(int ProductId, decimal Quantity, decimal UnitCost);

public sealed record SaleHistoryRow(
    int Id,
    string? Number,
    DateTime When,
    string Customer,
    string? Table,
    string Cashier,
    decimal Total,
    string Status,
    SaleStatus StatusValue);

public sealed record ReportBundle(
    DateTime Day,
    int Tickets,
    decimal Charged,
    decimal Average,
    decimal Cash,
    IReadOnlyList<PaymentTotal> Payments,
    IReadOnlyList<TopProduct> Top,
    IReadOnlyList<SaleHistoryRow> Sales);

public sealed record PaymentTotal(string Name, decimal Amount, int Count);

public sealed record TopProduct(string Name, decimal Quantity, decimal Total);

public sealed record UserRow(int Id, string Username, string DisplayName, UserRole Role, bool IsActive);

public sealed record CompanyProfile(
    string LegalName,
    string TradeName,
    string Cuit,
    string Address,
    string City,
    string Phone,
    string GrossIncome,
    string Footer,
    int TableCount,
    bool UseTables);

public sealed record TerminalProfile(
    int Id,
    string Description,
    int PointOfSale,
    bool IsActive,
    decimal MaxDiscountPercent,
    bool AllowPriceEdit,
    bool AllowQtyEdit,
    bool AllowNegativeQty,
    bool GroupIdenticalLines,
    int? DefaultCustomerId);
