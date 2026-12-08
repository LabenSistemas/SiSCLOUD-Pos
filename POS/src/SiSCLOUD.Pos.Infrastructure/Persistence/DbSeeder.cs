using Microsoft.EntityFrameworkCore;
using SiSCLOUD.Pos.Domain;

namespace SiSCLOUD.Pos.Infrastructure.Persistence;

public static class DbSeeder
{
    public const string AdminUser = "admin";
    public const string AdminPassword = "Admin123!";
    public const string SupervisorUser = "encargado";
    public const string SupervisorPassword = "Encargado123!";
    public const string CashierUser = "caja";
    public const string CashierPassword = "Caja123!";

    public static async Task SeedAsync(PosDbContext db, IClock clock, CancellationToken ct = default)
    {
        if (await db.Users.AnyAsync(ct))
            return;

        var company = new Company
        {
            LegalName = "La Ben",
            TradeName = "La Ben",
            Cuit = "30-71234567-1",
            Address = "Av. San Martín 1200",
            City = "Buenos Aires",
            Phone = "011 5555-1200",
            GrossIncome = "Exento",
            Footer = "Gracias por tu compra. Volvé cuando quieras.",
            TableCount = 12,
            UseTables = true
        };
        db.Companies.Add(company);

        var customer = new Customer
        {
            Name = "Consumidor Final",
            VatCondition = VatCondition.ConsumidorFinal,
            PriceList = 1,
            AllowCurrentAccount = false,
            IsActive = true,
            IsDefault = true
        };
        db.Customers.Add(customer);

        db.PaymentMethods.AddRange(
            new PaymentMethod { Name = "Efectivo", Kind = PaymentKind.Efectivo, SortOrder = 1 },
            new PaymentMethod { Name = "Débito", Kind = PaymentKind.Debito, SortOrder = 2 },
            new PaymentMethod { Name = "Crédito", Kind = PaymentKind.Credito, SortOrder = 3 },
            new PaymentMethod { Name = "Transferencia", Kind = PaymentKind.Transferencia, SortOrder = 4 },
            new PaymentMethod { Name = "QR", Kind = PaymentKind.Qr, SortOrder = 5 },
            new PaymentMethod { Name = "Cuenta corriente", Kind = PaymentKind.CuentaCorriente, SortOrder = 6 });

        db.Users.AddRange(
            User(AdminUser, "Administrador", AdminPassword, UserRole.Administrador),
            User(SupervisorUser, "Encargado", SupervisorPassword, UserRole.Encargado),
            User(CashierUser, "Caja", CashierPassword, UserRole.Cajero));

        var cafeteria = Family("Cafetería", "#8B5E3C", 1);
        var bebidas = Family("Bebidas", "#1F6F8B", 2);
        var cocina = Family("Cocina", "#B45309", 3);
        var panaderia = Family("Panadería", "#9A3412", 4);
        var almacen = Family("Almacén", "#2F6F5E", 5);
        var kiosco = Family("Kiosco", "#3F3F78", 6);
        db.Families.AddRange(cafeteria, bebidas, cocina, panaderia, almacen, kiosco);

        var distribuidora = new Supplier { Name = "Distribuidora del Centro", Phone = "011 4444-2000", Email = "pedidos@centro.example" };
        var panadero = new Supplier { Name = "Panadería Norte", Phone = "011 4444-3344" };
        db.Suppliers.AddRange(distribuidora, panadero);

        var products = new (Family Family, Supplier? Supplier, string Name, decimal Price, decimal Price2, decimal Vat, decimal Cost, decimal Stock, decimal MaxDiscount, ProductKind Kind, bool Track, SaleUnit Unit)[]
        {
            (cafeteria, null, "Café", 2800, 2500, 21, 900, 80, 50, ProductKind.Producto, true, SaleUnit.Unidad),
            (cafeteria, null, "Cortado", 3000, 2700, 21, 950, 80, 50, ProductKind.Producto, true, SaleUnit.Unidad),
            (cafeteria, null, "Cappuccino", 4200, 3800, 21, 1400, 40, 50, ProductKind.Producto, true, SaleUnit.Unidad),
            (cafeteria, null, "Tostado de jamón y queso", 6500, 6000, 21, 2800, 30, 20, ProductKind.Producto, true, SaleUnit.Unidad),
            (bebidas, distribuidora, "Agua 500 ml", 1800, 1600, 21, 700, 48, 10, ProductKind.Producto, true, SaleUnit.Unidad),
            (bebidas, distribuidora, "Gaseosa 500 ml", 2500, 2200, 21, 1100, 48, 10, ProductKind.Producto, true, SaleUnit.Unidad),
            (bebidas, distribuidora, "Cerveza lata", 4500, 4000, 21, 2100, 36, 10, ProductKind.Producto, true, SaleUnit.Unidad),
            (bebidas, null, "Jugo de naranja", 3200, 2900, 21, 1200, 24, 20, ProductKind.Producto, true, SaleUnit.Unidad),
            (cocina, null, "Empanada de carne", 1800, 1600, 21, 700, 60, 15, ProductKind.Producto, true, SaleUnit.Unidad),
            (cocina, null, "Milanesa con fritas", 9800, 9000, 21, 4200, 20, 10, ProductKind.Producto, true, SaleUnit.Unidad),
            (cocina, null, "Ensalada completa", 7200, 6800, 21, 2500, 15, 10, ProductKind.Producto, true, SaleUnit.Unidad),
            (cocina, null, "Flan casero", 3500, 3200, 21, 1100, 16, 5, ProductKind.Producto, true, SaleUnit.Unidad),
            (panaderia, panadero, "Medialuna", 1500, 1300, 21, 500, 40, 50, ProductKind.Producto, true, SaleUnit.Unidad),
            (panaderia, panadero, "Pan flauta", 2200, 2000, 21, 900, 25, 10, ProductKind.Producto, true, SaleUnit.Unidad),
            (panaderia, panadero, "Docena de facturas", 8000, 7400, 21, 3600, 12, 10, ProductKind.Producto, true, SaleUnit.Unidad),
            (almacen, distribuidora, "Yerba 1 kg", 4500, 4100, 21, 2800, 30, 10, ProductKind.Producto, true, SaleUnit.Unidad),
            (almacen, distribuidora, "Azúcar 1 kg", 1800, 1600, 10.5m, 1100, 30, 5, ProductKind.Producto, true, SaleUnit.Unidad),
            (almacen, distribuidora, "Fideos 500 g", 1400, 1250, 21, 800, 40, 5, ProductKind.Producto, true, SaleUnit.Unidad),
            (almacen, distribuidora, "Aceite 900 ml", 5200, 4800, 21, 3400, 20, 5, ProductKind.Producto, true, SaleUnit.Unidad),
            (almacen, distribuidora, "Arroz 1 kg", 2100, 1900, 10.5m, 1300, 25, 5, ProductKind.Producto, true, SaleUnit.Unidad),
            (kiosco, distribuidora, "Alfajor", 1200, 1000, 21, 600, 40, 10, ProductKind.Producto, true, SaleUnit.Unidad),
            (kiosco, distribuidora, "Chocolate", 2000, 1800, 21, 1100, 30, 10, ProductKind.Producto, true, SaleUnit.Unidad),
            (kiosco, distribuidora, "Chicles", 500, 450, 21, 200, 50, 0, ProductKind.Producto, true, SaleUnit.Unidad),
            (cafeteria, null, "Café en jarra (servicio)", 6000, 0, 21, 0, 0, 20, ProductKind.Servicio, false, SaleUnit.Unidad)
        };

        var code = 1001;
        var serial = 1;
        Product? medialuna = null;
        foreach (var item in products)
        {
            var product = new Product
            {
                Code = code.ToString(),
                Name = item.Name,
                Family = item.Family,
                Supplier = item.Supplier,
                Kind = item.Kind,
                IsActive = true,
                Barcode = Ean("2000000" + serial.ToString("00000")),
                Price = item.Price,
                Price2 = item.Price2,
                VatRate = item.Vat,
                Cost = item.Cost,
                Stock = item.Stock,
                MinStock = item.Kind == ProductKind.Servicio ? 0 : 5,
                MaxDiscountPercent = item.MaxDiscount,
                TrackStock = item.Track,
                Unit = item.Unit
            };
            if (item.Name == "Medialuna")
                medialuna = product;
            db.Products.Add(product);
            code++;
            serial++;
        }

        db.Promotions.Add(new Promotion
        {
            Name = "Medialuna de la casa",
            Product = medialuna,
            Percent = 20,
            IsActive = true
        });
        db.Promotions.Add(new Promotion
        {
            Name = "Kiosco 10",
            Family = kiosco,
            Percent = 10,
            IsActive = true
        });

        var salon = new DiningZone { Name = "Salón", SortOrder = 1 };
        var terraza = new DiningZone { Name = "Terraza", SortOrder = 2 };
        var patio = new DiningZone { Name = "Patio", SortOrder = 3 };
        db.Zones.AddRange(salon, terraza, patio);

        var number = 1;
        AddTables(db, salon, 6, 3, ref number);
        AddTables(db, terraza, 4, 2, ref number);
        AddTables(db, patio, 2, 2, ref number);

        db.Terminals.Add(new PosTerminal
        {
            Description = "Caja 1",
            PointOfSale = 1,
            IsActive = true,
            MaxDiscountPercent = 30,
            AllowPriceEdit = false,
            AllowQtyEdit = true,
            AllowNegativeQty = false,
            GroupIdenticalLines = true,
            DefaultCustomer = customer,
            NextNumber = 1
        });

        await db.SaveChangesAsync(ct);
        _ = clock;
    }

    private static AppUser User(string username, string name, string password, UserRole role) => new()
    {
        Username = username,
        DisplayName = name,
        PasswordHash = PasswordHasher.Hash(password),
        Role = role,
        IsActive = true
    };

    private static Family Family(string name, string color, int order) => new()
    {
        Name = name,
        Color = color,
        SortOrder = order,
        IsActive = true
    };

    private static void AddTables(PosDbContext db, DiningZone zone, int count, int columns, ref int number)
    {
        for (var i = 0; i < count; i++)
        {
            db.Tables.Add(new DiningTable
            {
                Zone = zone,
                Number = number,
                Name = "",
                PosX = 28 + (i % columns) * 150,
                PosY = 28 + (i / columns) * 130,
                IsRound = zone.Name == "Terraza",
                IsLarge = i == 0 && zone.Name == "Salón",
                State = TableState.Libre
            });
            number++;
        }
    }

    public static string Ean(string twelve)
    {
        if (twelve.Length != 12 || twelve.Any(c => !char.IsDigit(c)))
            throw new ArgumentException("Se esperaban 12 dígitos.", nameof(twelve));

        var sum = 0;
        for (var i = 0; i < 12; i++)
            sum += (twelve[i] - '0') * (i % 2 == 0 ? 1 : 3);
        var check = (10 - (sum % 10)) % 10;
        return twelve + check.ToString();
    }
}
