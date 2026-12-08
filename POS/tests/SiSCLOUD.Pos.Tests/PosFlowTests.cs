using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SiSCLOUD.Pos.Domain;
using SiSCLOUD.Pos.Infrastructure;
using SiSCLOUD.Pos.Infrastructure.Persistence;

namespace SiSCLOUD.Pos.Tests;

public sealed class PosFlowTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppServices _app;
    private readonly FixedClock _clock = new(new DateTime(2026, 12, 3, 15, 0, 0));

    public PosFlowTests()
    {
        _connection = new SqliteConnection($"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared");
        _connection.Open();
        var options = new DbContextOptionsBuilder<PosDbContext>().UseSqlite(_connection).Options;
        var factory = new PosDbContextFactory(options);
        using (var db = factory.CreateDbContext())
        {
            db.Database.EnsureCreated();
            DbSeeder.SeedAsync(db, _clock).GetAwaiter().GetResult();
        }

        _app = new AppServices(factory, _clock);
    }

    [Fact]
    public async Task Cash_sale_reduces_stock_and_prints_a_number()
    {
        var session = await _app.Auth.LoginAsync(DbSeeder.CashierUser, DbSeeder.CashierPassword, null);
        await _app.Cash.OpenAsync(session.TerminalId, session.UserId, 10000, null);
        var cafe = await _app.Sales.FindExactAsync("1001", 1);
        Assert.NotNull(cafe);

        var sale = await _app.Sales.AddProductAsync(session.TerminalId, session.UserId, null, null, cafe.Id, 2);
        Assert.Equal(5600m, sale.Total);
        var ticket = await _app.Sales.PayAsync(sale.Id, session.UserId, [new PaymentDraft(PaymentKind.Efectivo, 6000, null)]);

        Assert.Contains("0001-00000001", ticket);
        Assert.Contains("Vuelto", ticket);
        var product = await _app.Catalog.GetProductAsync(cafe.Id);
        Assert.Equal(78m, product.Stock);
        var cash = await _app.Cash.CurrentAsync(session.TerminalId);
        Assert.Equal(15600m, cash!.Expected);
    }

    [Fact]
    public async Task Clearing_the_ticket_removes_every_line_and_one_line_can_be_removed()
    {
        var session = await _app.Auth.LoginAsync(DbSeeder.CashierUser, DbSeeder.CashierPassword, null);
        await _app.Cash.OpenAsync(session.TerminalId, session.UserId, 0, null);
        var cafe = await _app.Sales.FindExactAsync("1001", 1);
        var agua = await _app.Sales.FindExactAsync("1005", 1);
        var sale = await _app.Sales.AddProductAsync(session.TerminalId, session.UserId, null, null, cafe!.Id, 1);
        sale = await _app.Sales.AddProductAsync(session.TerminalId, session.UserId, sale.Id, null, agua!.Id, 1);
        Assert.Equal(2, sale.Lines.Count);

        var withoutAgua = await _app.Sales.RemoveLineAsync(sale.Id, sale.Lines.Single(l => l.Name == "Agua 500 ml").Id);
        Assert.Single(withoutAgua.Lines);
        Assert.Equal(2800m, withoutAgua.Total);

        var empty = await _app.Sales.ClearLinesAsync(sale.Id);
        Assert.Empty(empty.Lines);
        Assert.Equal(0m, empty.Total);
    }

    [Fact]
    public async Task Cash_statement_ends_on_the_expected_balance()
    {
        var session = await _app.Auth.LoginAsync(DbSeeder.CashierUser, DbSeeder.CashierPassword, null);
        await _app.Cash.OpenAsync(session.TerminalId, session.UserId, 10000, null);
        var cafe = await _app.Sales.FindExactAsync("1001", 1);
        var sale = await _app.Sales.AddProductAsync(session.TerminalId, session.UserId, null, null, cafe!.Id, 2);
        await _app.Sales.PayAsync(sale.Id, session.UserId, [new PaymentDraft(PaymentKind.Efectivo, 6000, null)]);
        await _app.Cash.MoveAsync(session.TerminalId, session.UserId, CashMovementKind.Ingreso, 500, "carga");
        await _app.Cash.MoveAsync(session.TerminalId, session.UserId, CashMovementKind.Egreso, 150, "pago proveedor");

        var rows = await _app.Cash.MovementsAsync(session.TerminalId);
        var summary = await _app.Cash.CurrentAsync(session.TerminalId);
        Assert.Equal("Fondo inicial", rows[0].Concept);
        Assert.Equal(10000m, rows[0].Balance);
        Assert.Contains(rows, r => r.Concept.StartsWith("Venta") && r.Income == 5600m);
        Assert.Contains(rows, r => r.Concept == "pago proveedor" && r.Expense == 150m);
        Assert.Equal(summary!.Expected, rows[^1].Balance);
        Assert.Equal(15950m, rows[^1].Balance);
    }

    [Fact]
    public async Task Product_search_matches_code_and_barcode()
    {
        var cafe = await _app.Sales.FindExactAsync("1001", 1);
        Assert.NotNull(cafe);
        var byCode = await _app.Sales.ProductsAsync(null, "1001", 1);
        Assert.Contains(byCode, p => p.Id == cafe.Id);
        var byBarcode = await _app.Sales.FindExactAllAsync(cafe.Barcode!, 1);
        Assert.Equal(cafe.Id, Assert.Single(byBarcode).Id);
        var partial = await _app.Sales.ProductsAsync(null, cafe.Barcode![..8], 1);
        Assert.Contains(partial, p => p.Id == cafe.Id);
        Assert.Empty(await _app.Sales.FindExactAllAsync("10", 1));
    }

    [Fact]
    public async Task A_family_with_products_cannot_be_deleted()
    {
        var cafeteria = (await _app.Catalog.FamiliesAsync()).Single(f => f.Name == "Cafetería");
        Assert.True(cafeteria.Products > 0);
        var error = await Assert.ThrowsAsync<DomainException>(() => _app.Catalog.DeleteFamilyAsync(cafeteria.Id));
        Assert.Contains("producto", error.Message);

        await _app.Catalog.SaveFamilyAsync(new FamilyEditor(null, "Temporal", "#1F6F8B", 99, true));
        var created = (await _app.Catalog.FamiliesAsync()).Single(f => f.Name == "Temporal");
        Assert.Equal(0, created.Products);
        await _app.Catalog.DeleteFamilyAsync(created.Id);
        Assert.DoesNotContain(await _app.Catalog.FamiliesAsync(), f => f.Id == created.Id);
    }

    [Fact]
    public async Task Selling_requires_an_open_shift()
    {
        var session = await _app.Auth.LoginAsync(DbSeeder.AdminUser, DbSeeder.AdminPassword, null);
        var cafe = await _app.Sales.FindExactAsync("1001", 1);
        var error = await Assert.ThrowsAsync<DomainException>(() =>
            _app.Sales.AddProductAsync(session.TerminalId, session.UserId, null, null, cafe!.Id, 1));
        Assert.Contains("caja", error.Message);
    }

    [Fact]
    public async Task Promo_groups_lines_and_product_cap_blocks_extra_discount()
    {
        var session = await _app.Auth.LoginAsync(DbSeeder.AdminUser, DbSeeder.AdminPassword, null);
        await _app.Cash.OpenAsync(session.TerminalId, session.UserId, 0, null);
        var medialuna = await _app.Sales.FindExactAsync("1013", 1);
        var first = await _app.Sales.AddProductAsync(session.TerminalId, session.UserId, null, null, medialuna!.Id, 1);
        var second = await _app.Sales.AddProductAsync(session.TerminalId, session.UserId, first.Id, null, medialuna.Id, 1);

        Assert.Single(second.Lines);
        Assert.Equal(2m, second.Lines[0].Quantity);
        Assert.Equal(20m, second.Lines[0].DiscountPercent);
        Assert.Equal(2400m, second.Total);

        var flan = await _app.Sales.FindExactAsync("1012", 1);
        var withFlan = await _app.Sales.AddProductAsync(session.TerminalId, session.UserId, second.Id, null, flan!.Id, 1);
        var flanLine = withFlan.Lines.Single(l => l.Name == "Flan casero");
        var error = await Assert.ThrowsAsync<DomainException>(() => _app.Sales.SetLineDiscountAsync(withFlan.Id, flanLine.Id, 10));
        Assert.Contains("tope", error.Message);
    }

    [Fact]
    public async Task Table_stays_open_until_payment_and_account_increases_balance()
    {
        var session = await _app.Auth.LoginAsync(DbSeeder.SupervisorUser, DbSeeder.SupervisorPassword, null);
        await _app.Cash.OpenAsync(session.TerminalId, session.UserId, 500, null);
        var tables = await _app.Tables.TablesAsync();
        var table = tables.Single(t => t.Number == 4);
        var customerId = await CreateAccountCustomer();
        var agua = await _app.Sales.FindExactAsync("1005", 1);

        var opened = await _app.Sales.OpenTableAsync(session.TerminalId, session.UserId, table.Id);
        var sale = await _app.Sales.AddProductAsync(session.TerminalId, session.UserId, opened.Id, table.Id, agua!.Id, 1);
        sale = await _app.Sales.SetCustomerAsync(sale.Id, customerId);
        Assert.Equal(table.Id, sale.TableId);
        Assert.Equal(1800m, sale.Total);

        var stillOpen = (await _app.Tables.TablesAsync()).Single(t => t.Id == table.Id);
        Assert.Equal(TableState.Ocupada, stillOpen.State);

        await _app.Sales.PayAsync(sale.Id, session.UserId, [new PaymentDraft(PaymentKind.CuentaCorriente, 1800, null)]);
        var freed = (await _app.Tables.TablesAsync()).Single(t => t.Id == table.Id);
        Assert.Equal(TableState.Libre, freed.State);
        var customer = (await _app.Customers.SearchAsync("Mostrador Norte")).Single();
        Assert.Equal(1800m, customer.Balance);

        await _app.Customers.CollectAsync(customer.Id, session.UserId, session.TerminalId, 1800, PaymentKind.Efectivo, null);
        var settled = (await _app.Customers.SearchAsync("Mostrador Norte")).Single();
        Assert.Equal(0m, settled.Balance);
        var cash = await _app.Cash.CurrentAsync(session.TerminalId);
        Assert.Equal(2300m, cash!.Expected);
    }

    [Fact]
    public async Task Void_restores_stock_and_refund_returns_money_from_the_drawer()
    {
        var session = await _app.Auth.LoginAsync(DbSeeder.AdminUser, DbSeeder.AdminPassword, null);
        await _app.Cash.OpenAsync(session.TerminalId, session.UserId, 1000, null);
        var gaseosa = await _app.Sales.FindExactAsync("1006", 1);
        var sale = await _app.Sales.AddProductAsync(session.TerminalId, session.UserId, null, null, gaseosa!.Id, 1);
        await _app.Sales.PayAsync(sale.Id, session.UserId, [new PaymentDraft(PaymentKind.Efectivo, sale.Total, null)]);
        await _app.Sales.VoidAsync(sale.Id, session.UserId, session.Role);

        var restored = await _app.Catalog.GetProductAsync(gaseosa.Id);
        Assert.Equal(48m, restored.Stock);
        var afterVoid = await _app.Cash.CurrentAsync(session.TerminalId);
        Assert.Equal(1000m, afterVoid!.Expected);

        var again = await _app.Sales.AddProductAsync(session.TerminalId, session.UserId, null, null, gaseosa.Id, 2);
        await _app.Sales.PayAsync(again.Id, session.UserId, [new PaymentDraft(PaymentKind.Efectivo, again.Total, null)]);
        await _app.Sales.RefundAsync(again.Id, session.UserId, session.Role);
        var afterRefund = await _app.Catalog.GetProductAsync(gaseosa.Id);
        Assert.Equal(48m, afterRefund.Stock);
        var cash = await _app.Cash.CurrentAsync(session.TerminalId);
        Assert.Equal(1000m, cash!.Expected);
    }

    [Fact]
    public async Task Card_cannot_overpay_and_close_reports_difference()
    {
        var session = await _app.Auth.LoginAsync(DbSeeder.CashierUser, DbSeeder.CashierPassword, null);
        await _app.Cash.OpenAsync(session.TerminalId, session.UserId, 0, null);
        var arroz = await _app.Sales.FindExactAsync("1020", 1);
        var sale = await _app.Sales.AddProductAsync(session.TerminalId, session.UserId, null, null, arroz!.Id, 1);
        await Assert.ThrowsAsync<DomainException>(() =>
            _app.Sales.PayAsync(sale.Id, session.UserId, [new PaymentDraft(PaymentKind.Credito, sale.Total + 1, null)]));

        await _app.Sales.PayAsync(sale.Id, session.UserId, [new PaymentDraft(PaymentKind.Credito, sale.Total, null)]);
        var report = await _app.Reports.DailyAsync(session.TerminalId, _clock.Now);
        Assert.Equal(sale.Total, report.Charged);
        Assert.Equal(0m, report.Cash);

        var closing = await _app.Cash.CloseAsync(session.TerminalId, session.UserId, 100, null);
        Assert.Contains("Sobrante", closing);
        Assert.Null(await _app.Cash.CurrentAsync(session.TerminalId));
    }

    [Fact]
    public async Task Kitchen_ticket_marks_only_new_lines()
    {
        var session = await _app.Auth.LoginAsync(DbSeeder.CashierUser, DbSeeder.CashierPassword, null);
        await _app.Cash.OpenAsync(session.TerminalId, session.UserId, 0, null);
        var empanada = await _app.Sales.FindExactAsync("1009", 1);
        var sale = await _app.Sales.AddProductAsync(session.TerminalId, session.UserId, null, null, empanada!.Id, 2);
        sale = await _app.Sales.SetLineNoteAsync(sale.Id, sale.Lines[0].Id, "sin aceitunas");
        var comanda = await _app.Sales.KitchenAsync(sale.Id, session.UserId);
        Assert.Contains("COMANDA", comanda);
        Assert.Contains("sin aceitunas", comanda);
        await Assert.ThrowsAsync<DomainException>(() => _app.Sales.KitchenAsync(sale.Id, session.UserId));
    }

    [Fact]
    public async Task Free_tables_and_zones_can_be_removed()
    {
        var session = await _app.Auth.LoginAsync(DbSeeder.CashierUser, DbSeeder.CashierPassword, null);
        await _app.Cash.OpenAsync(session.TerminalId, session.UserId, 0, null);
        var free = (await _app.Tables.TablesAsync()).First(t => t.State == TableState.Libre);
        await _app.Tables.DeleteTableAsync(free.Id);
        Assert.DoesNotContain(await _app.Tables.TablesAsync(), t => t.Id == free.Id);

        var zoneId = await _app.Tables.AddZoneAsync("Depósito");
        var added = await _app.Tables.AddTableAsync(zoneId, "Depósito 1");
        await _app.Sales.OpenTableAsync(session.TerminalId, session.UserId, added.Id);
        var blocked = await Assert.ThrowsAsync<DomainException>(() => _app.Tables.DeleteZoneAsync(zoneId));
        Assert.Contains("libres", blocked.Message);
        await Assert.ThrowsAsync<DomainException>(() => _app.Tables.DeleteTableAsync(added.Id));

        var empty = await _app.Tables.AddZoneAsync("Patio cubierto");
        await _app.Tables.DeleteZoneAsync(empty);
        var zones = await _app.Tables.ZonesAsync();
        Assert.DoesNotContain(zones, z => z.Id == empty);
        Assert.Contains(zones, z => z.Id == zoneId);

        var another = (await _app.Tables.TablesAsync()).First(t => t.State == TableState.Libre);
        await _app.Tables.DeleteTableAsync(another.Id);
        var withTables = await _app.Tables.AddZoneAsync("Salón 2");
        var created = await _app.Tables.AddTableAsync(withTables, "Salón nuevo");
        await _app.Tables.DeleteZoneAsync(withTables);
        Assert.DoesNotContain(await _app.Tables.TablesAsync(), t => t.Id == created.Id);
        Assert.DoesNotContain(await _app.Tables.ZonesAsync(), z => z.Id == withTables);
    }

    [Fact]
    public async Task A_free_table_name_cannot_be_repeated()
    {
        var tables = await _app.Tables.TablesAsync();
        var first = tables.First(t => t.State == TableState.Libre);
        var second = tables.First(t => t.Id != first.Id && t.State == TableState.Libre);
        await _app.Tables.RenameTableAsync(first.Id, "Ventana");
        var error = await Assert.ThrowsAsync<DomainException>(() => _app.Tables.RenameTableAsync(second.Id, " ventana "));
        var zoneId = first.ZoneId;
        await _app.Tables.DeleteTableAsync(second.Id);
        var duplicate = await Assert.ThrowsAsync<DomainException>(() => _app.Tables.AddTableAsync(zoneId, "Ventana"));
        Assert.Contains("existe", duplicate.Message);
        var numbered = (await _app.Tables.TablesAsync()).First(t => string.IsNullOrWhiteSpace(t.Name));
        var sameNumber = await Assert.ThrowsAsync<DomainException>(() => _app.Tables.AddTableAsync(numbered.ZoneId, $"mesa {numbered.Number}"));
        Assert.Contains("existe", sameNumber.Message);
        var noSpace = await Assert.ThrowsAsync<DomainException>(() => _app.Tables.AddTableAsync(numbered.ZoneId, $"mesa{numbered.Number}"));
        Assert.Contains("existe", noSpace.Message);
        Assert.Contains("existe", error.Message);
        Assert.Equal("Ventana", (await _app.Tables.TablesAsync()).Single(t => t.Id == first.Id).Name);
    }

    [Fact]
    public async Task Bulk_price_updates_the_filtered_products()
    {
        var families = await _app.Catalog.FamiliesAsync();
        var cafeteria = families.Single(f => f.Name == "Cafetería");
        var listed = await _app.Catalog.PriceCatalogAsync("1001", cafeteria.Id, null, ProductKind.Producto, true);
        var cafe = Assert.Single(listed);
        Assert.Equal("Café", cafe.Name);

        var updated = await _app.Catalog.UpdatePricesAsync([new PriceChange(cafe.Id, "10", "")], percent: true, whole: false);
        Assert.Equal(1, updated);
        var saved = await _app.Catalog.GetProductAsync(cafe.Id);
        Assert.Equal(3080m, saved.Price);
        Assert.Equal(2500m, saved.Price2);
        Assert.Equal(900m, saved.Cost);

        var agua = (await _app.Catalog.PriceCatalogAsync("Agua", null, null, null, null)).Single();
        await _app.Catalog.UpdatePricesAsync([new PriceChange(agua.Id, "10,5", "10,5")], percent: true, whole: true);
        var rounded = await _app.Catalog.GetProductAsync(agua.Id);
        Assert.Equal(1989m, rounded.Price);
        Assert.Equal(774m, rounded.Cost);
    }

    [Fact]
    public async Task Stock_count_sets_the_stock_to_the_scanned_quantity()
    {
        var session = await _app.Auth.LoginAsync(DbSeeder.AdminUser, DbSeeder.AdminPassword, null);
        var byCode = await _app.Catalog.FindCountExactAsync("1001");
        Assert.NotNull(byCode);
        Assert.Equal("Café", byCode.Name);
        Assert.Equal(80m, byCode.Stock);
        var byBarcode = await _app.Catalog.FindCountExactAsync(byCode.Barcode!);
        Assert.Equal(byCode.Id, byBarcode!.Id);

        var named = await _app.Catalog.SearchCountAsync("Cortado");
        Assert.Contains(named, p => p.Name == "Cortado");

        var updated = await _app.Catalog.ApplyCountAsync(session.UserId, [new StockCountLine(byCode.Id, 2)]);
        Assert.Equal(1, updated);
        var saved = await _app.Catalog.GetProductAsync(byCode.Id);
        Assert.Equal(2m, saved.Stock);

        var same = await _app.Catalog.ApplyCountAsync(session.UserId, [new StockCountLine(byCode.Id, 2)]);
        Assert.Equal(0, same);

        var jar = Assert.Single(await _app.Catalog.SearchCountAsync("jarra"));
        var error = await Assert.ThrowsAsync<DomainException>(() =>
            _app.Catalog.ApplyCountAsync(session.UserId, [new StockCountLine(jar.Id, 1)]));
        Assert.Contains("stock", error.Message);
    }

    private async Task<int> CreateAccountCustomer()
    {
        await _app.Customers.SaveAsync(new CustomerEditor(null, "Mostrador Norte", "30-11122233-5", VatCondition.Monotributo, "", "", "", 1, true, true));
        return (await _app.Customers.SearchAsync("Mostrador Norte")).Single().Id;
    }

    public void Dispose() => _connection.Dispose();
}
