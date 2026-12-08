using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using SiSCLOUD.Pos.Domain;
using SiSCLOUD.Pos.Infrastructure;

var settings = ReadSettings();
if (string.IsNullOrWhiteSpace(settings.ConnectionString))
{
    Console.WriteLine("No encuentro la base de la caja. Abrí SiSCLOUD, configurá SQL y volvé a iniciar esta página.");
    return;
}

var contentRoot = AppContext.BaseDirectory;
if (!File.Exists(Path.Combine(contentRoot, "wwwroot", "index.html")))
    contentRoot = Directory.GetCurrentDirectory();
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = contentRoot
});
builder.Logging.SetMinimumLevel(LogLevel.Warning);
builder.WebHost.UseUrls($"http://0.0.0.0:{ComandaHost.Port}");
builder.Services.AddSingleton(AppServices.Create(settings.ConnectionString));
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
});

var app = builder.Build();
var waiters = new ConcurrentDictionary<string, Waiter>(StringComparer.Ordinal);

app.Use(async (context, next) =>
{
    try
    {
        await next();
    }
    catch (DomainException ex)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        await context.Response.WriteAsJsonAsync(new { error = ex.Message });
    }
    catch (Exception ex)
    {
        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        await context.Response.WriteAsJsonAsync(new { error = ex.GetBaseException().Message });
    }
});

app.UseDefaultFiles();
app.UseStaticFiles();

app.Use(async (context, next) =>
{
    if (!context.Request.Path.StartsWithSegments("/api") || context.Request.Path == "/api/login")
    {
        await next();
        return;
    }

    var header = context.Request.Headers.Authorization.ToString();
    const string prefix = "Bearer ";
    if (!header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
        !waiters.TryGetValue(header[prefix.Length..].Trim(), out var waiter))
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        await context.Response.WriteAsJsonAsync(new { error = "Volvé a entrar." });
        return;
    }

    context.Items["waiter"] = waiter;
    await next();
});

app.MapPost("/api/login", async (LoginBody body, AppServices services, CancellationToken ct) =>
{
    var terminal = settings.TerminalId > 0 ? settings.TerminalId : (int?)null;
    var session = await services.Auth.LoginAsync(body.Username ?? "", body.Password ?? "", terminal, ct);
    var company = await services.Company.GetCompanyAsync(ct);
    var token = Guid.NewGuid().ToString("N");
    waiters[token] = new Waiter(session.UserId, session.TerminalId, session.DisplayName);
    return Results.Ok(new
    {
        token,
        name = session.DisplayName,
        terminal = session.TerminalName,
        company = company.TradeName,
        tables = company.UseTables
    });
});

app.MapPost("/api/logout", (HttpContext context) =>
{
    var header = context.Request.Headers.Authorization.ToString();
    const string prefix = "Bearer ";
    if (header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        waiters.TryRemove(header[prefix.Length..].Trim(), out _);
    return Results.Ok();
});

app.MapGet("/api/tables", async (HttpContext context, AppServices services, CancellationToken ct) =>
{
    var company = await services.Company.GetCompanyAsync(ct);
    if (!company.UseTables)
        throw new DomainException("Las mesas están desactivadas en la configuración.");

    var zones = await services.Tables.ZonesAsync(ct);
    var tables = await services.Tables.TablesAsync(ct);
    var result = zones
        .Select(zone => new
        {
            name = zone.Name,
            tables = tables.Where(table => table.ZoneId == zone.Id).OrderBy(table => table.Number).Select(MapTable).ToList()
        })
        .Where(zone => zone.tables.Count > 0)
        .ToList();
    return Results.Ok(result);
});

app.MapGet("/api/families", async (AppServices services, CancellationToken ct) =>
{
    var families = await services.Catalog.ActiveFamiliesAsync(ct);
    return Results.Ok(families.Where(family => family.Products > 0).Select(family => new { family.Id, family.Name }));
});

app.MapGet("/api/products", async (int? familyId, string? q, int? priceList, AppServices services, CancellationToken ct) =>
{
    var rows = await services.Sales.ProductsAsync(familyId, q, priceList is > 0 ? priceList.Value : 1, ct);
    return Results.Ok(rows.Select(row => new
    {
        row.Id,
        row.Name,
        row.Code,
        row.Family,
        row.Color,
        priceText = Money.Format(row.Price)
    }));
});

app.MapPost("/api/tables/{id:int}/open", async (int id, HttpContext context, AppServices services, CancellationToken ct) =>
{
    var waiter = WaiterOf(context);
    var sale = await services.Sales.OpenTableAsync(waiter.TerminalId, waiter.UserId, id, ct);
    return Results.Ok(MapSale(sale));
});

app.MapPost("/api/sales/{id:int}/lines", async (int id, LineBody body, HttpContext context, AppServices services, CancellationToken ct) =>
{
    var waiter = WaiterOf(context);
    var sale = await services.Sales.GetAsync(id, ct);
    var updated = await services.Sales.AddProductAsync(waiter.TerminalId, waiter.UserId, id, sale.TableId, body.ProductId, body.Quantity <= 0 ? 1 : body.Quantity, ct);
    return Results.Ok(MapSale(updated));
});

app.MapPost("/api/sales/{id:int}/lines/{lineId:int}/quantity", async (int id, int lineId, QuantityBody body, AppServices services, CancellationToken ct) =>
{
    var sale = await services.Sales.GetAsync(id, ct);
    var line = sale.Lines.FirstOrDefault(item => item.Id == lineId)
        ?? throw new DomainException("No encuentro ese producto en la mesa.");
    if (line.SentToKitchen)
        throw new DomainException("Ese producto ya salió a cocina.");
    var updated = await services.Sales.SetQuantityAsync(id, lineId, body.Quantity, ct);
    return Results.Ok(MapSale(updated));
});

app.MapPost("/api/sales/{id:int}/comanda", async (int id, HttpContext context, AppServices services, CancellationToken ct) =>
{
    var waiter = WaiterOf(context);
    var text = await services.Sales.KitchenAsync(id, waiter.UserId, ct);
    var sale = await services.Sales.GetAsync(id, ct);
    return Results.Ok(new { text, sale = MapSale(sale) });
});

Console.WriteLine();
Console.WriteLine("SiSCLOUD Comanda");
Console.WriteLine("En el celular, conectado al Wi-Fi del local, abrí:");
foreach (var url in LanUrls(ComandaHost.Port))
    Console.WriteLine("  " + url);
Console.WriteLine();
app.Run();

static Waiter WaiterOf(HttpContext context) =>
    context.Items["waiter"] as Waiter ?? throw new DomainException("Volvé a entrar.");

static object MapTable(SiSCLOUD.Pos.Infrastructure.TableRow table)
{
    var (label, tone) = table.State switch
    {
        TableState.Ocupada => ("Ocupada", "busy"),
        TableState.PidioCuenta => ("Pidió cuenta", "bill"),
        _ => ("Libre", "free")
    };
    var name = string.IsNullOrWhiteSpace(table.Name) ? $"Mesa {table.Number}" : table.Name.Trim();
    return new
    {
        table.Id,
        name,
        state = label,
        tone,
        totalText = table.OpenTotal > 0 ? Money.Format(table.OpenTotal) : "",
        openedBy = table.State == TableState.Libre ? "" : table.OpenedBy
    };
}

static object MapSale(SiSCLOUD.Pos.Infrastructure.SaleSnapshot sale) => new
{
    sale.Id,
    table = sale.TableLabel ?? "Mesa",
    openedBy = sale.TableId is null ? "" : sale.OpenedBy,
    totalText = Money.Format(sale.Total),
    sale.PriceList,
    pending = sale.Lines.Count(line => !line.SentToKitchen),
    lines = sale.Lines.OrderBy(line => line.Position).Select(line => new
    {
        line.Id,
        line.Name,
        qty = Money.Qty(line.Quantity),
        quantity = line.Quantity,
        totalText = Money.Format(line.Total),
        note = line.Note,
        sent = line.SentToKitchen
    })
};

static IEnumerable<string> LanUrls(int port)
{
    yield return $"http://localhost:{port}";
    IEnumerable<IPAddress> addresses;
    try
    {
        addresses = Dns.GetHostAddresses(Dns.GetHostName());
    }
    catch (SocketException)
    {
        yield break;
    }

    foreach (var address in addresses.Where(address => address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(address)))
        yield return $"http://{address}:{port}";
}

static WorkstationFile ReadSettings()
{
    var fromEnv = Environment.GetEnvironmentVariable("SISCLOUD_CONNECTION");
    if (!string.IsNullOrWhiteSpace(fromEnv))
        return new WorkstationFile { ConnectionString = fromEnv };

    var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    foreach (var folder in new[] { "SiSCLOUD Point Of Sale", "SiSCLOUD All in ONE" })
    {
        var path = Path.Combine(root, folder, "settings.json");
        if (!File.Exists(path))
            continue;
        try
        {
            var file = JsonSerializer.Deserialize<WorkstationFile>(File.ReadAllText(path));
            if (!string.IsNullOrWhiteSpace(file?.ConnectionString))
                return file;
        }
        catch (JsonException)
        {
        }
    }

    return new WorkstationFile();
}

sealed class WorkstationFile
{
    public string ConnectionString { get; set; } = "";
    public int TerminalId { get; set; }
}

sealed record Waiter(int UserId, int TerminalId, string Name);
sealed record LoginBody(string? Username, string? Password);
sealed record LineBody(int ProductId, decimal Quantity);
sealed record QuantityBody(decimal Quantity);
