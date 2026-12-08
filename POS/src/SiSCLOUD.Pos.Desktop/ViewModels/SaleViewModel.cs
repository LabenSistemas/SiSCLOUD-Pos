using System.Collections.ObjectModel;
using System.Windows;
using SiSCLOUD.Pos.Desktop.Views;
using SiSCLOUD.Pos.Domain;
using SiSCLOUD.Pos.Infrastructure;

namespace SiSCLOUD.Pos.Desktop.ViewModels;

public sealed class FamilyChip : Observable
{
    public int? Id { get; init; }
    public string Name { get; init; } = "";
    private bool _selected;
    public bool IsSelected { get => _selected; set => Set(ref _selected, value); }
}

public sealed class ProductTile
{
    public int Id { get; init; }
    public string Code { get; init; } = "";
    public string Name { get; init; } = "";
    public string PriceText { get; init; } = "";
    public string Color { get; init; } = "#1F6F8B";
    public string StockText { get; init; } = "";
}

public sealed class LineRow
{
    public int Id { get; init; }
    public string Title { get; init; } = "";
    public string Detail { get; init; } = "";
    public string TotalText { get; init; } = "";
    public decimal Quantity { get; init; }
}

public sealed class ParkedRow
{
    public int Id { get; init; }
    public string Label { get; init; } = "";
}

public sealed class SaleViewModel : Observable
{
    private readonly AppServices _services;
    private readonly Session _session;
    private readonly MainWindow _shell;
    private SaleSnapshot? _sale;
    private int? _familyId;
    private string _search = "";
    private string _header = "Mostrador";
    private string _customer = "Consumidor Final";
    private string _shift = "Caja cerrada";
    private string _subtotal = "";
    private string _vat = "";
    private string _total = Money.Format(0);
    private bool _useTables = true;
    private bool _hasItems;
    private bool _cashClosed = true;
    private LineRow? _selected;

    public SaleViewModel(AppServices services, Session session, MainWindow shell)
    {
        _services = services;
        _session = session;
        _shell = shell;
        AddProductCommand = new AsyncCommand(AddProductAsync);
        SelectFamilyCommand = new AsyncCommand(SelectFamilyAsync);
        PayCommand = new AsyncCommand(PayAsync);
        CustomerCommand = new AsyncCommand(PickCustomerAsync);
        DiscountCommand = new AsyncCommand(DiscountAsync);
        ParkCommand = new AsyncCommand(ParkAsync);
        RemoveCommand = new AsyncCommand(RemoveAsync);
        NoteCommand = new AsyncCommand(NoteAsync);
        KitchenCommand = new AsyncCommand(KitchenAsync);
        PlusCommand = new AsyncCommand(() => ChangeQtyAsync(1));
        MinusCommand = new AsyncCommand(() => ChangeQtyAsync(-1));
        RecallCommand = new AsyncCommand(RecallAsync);
        CancelCommand = new AsyncCommand(CancelAsync);
        OpenCashCommand = new AsyncCommand(OpenCashAsync);
    }

    public ObservableCollection<FamilyChip> Families { get; } = [];
    public ObservableCollection<ProductTile> Products { get; } = [];
    public ObservableCollection<LineRow> Lines { get; } = [];
    public ObservableCollection<ParkedRow> Parked { get; } = [];

    public AsyncCommand AddProductCommand { get; }
    public AsyncCommand SelectFamilyCommand { get; }
    public AsyncCommand PayCommand { get; }
    public AsyncCommand CustomerCommand { get; }
    public AsyncCommand DiscountCommand { get; }
    public AsyncCommand ParkCommand { get; }
    public AsyncCommand RemoveCommand { get; }
    public AsyncCommand NoteCommand { get; }
    public AsyncCommand KitchenCommand { get; }
    public AsyncCommand PlusCommand { get; }
    public AsyncCommand MinusCommand { get; }
    public AsyncCommand RecallCommand { get; }
    public AsyncCommand CancelCommand { get; }
    public AsyncCommand OpenCashCommand { get; }

    public string Header { get => _header; private set => Set(ref _header, value); }
    public string CustomerName { get => _customer; private set => Set(ref _customer, value); }
    public string ShiftBanner { get => _shift; private set => Set(ref _shift, value); }
    public string SubtotalText { get => _subtotal; private set => Set(ref _subtotal, value); }
    public string VatText { get => _vat; private set => Set(ref _vat, value); }
    public string TotalText { get => _total; private set => Set(ref _total, value); }
    public bool UseTables { get => _useTables; private set => Set(ref _useTables, value); }
    public bool HasItems { get => _hasItems; private set => Set(ref _hasItems, value); }
    public bool CashClosed { get => _cashClosed; private set => Set(ref _cashClosed, value); }
    public LineRow? SelectedLine { get => _selected; set => Set(ref _selected, value); }
    public string SearchText
    {
        get => _search;
        set
        {
            if (!Set(ref _search, value))
                return;
            _ = FilterTypedAsync();
        }
    }

    public async Task InitializeAsync()
    {
        var company = await _services.Company.GetCompanyAsync();
        UseTables = company.UseTables;
        var families = await _services.Catalog.ActiveFamiliesAsync();
        Families.Clear();
        Families.Add(new FamilyChip { Name = "Todas", IsSelected = true });
        foreach (var family in families.Where(f => f.Products > 0))
            Families.Add(new FamilyChip { Id = family.Id, Name = family.Name });
        await RefreshShiftAsync();
        await OpenCounterAsync();
    }

    public async Task RefreshShiftAsync()
    {
        var cash = await _services.Cash.CurrentAsync(_session.TerminalId);
        CashClosed = cash is null;
        ShiftBanner = cash is null ? "Caja cerrada. Abrila para vender." : $"Caja abierta · esperado {Money.Format(cash.Expected)}";
    }

    public async Task OpenCounterAsync()
    {
        Apply(await _services.Sales.CurrentCounterAsync(_session.TerminalId));
        await LoadProductsAsync();
        await LoadParkedAsync();
    }

    public async Task OpenTableAsync(int tableId)
    {
        Apply(await _services.Sales.OpenTableAsync(_session.TerminalId, _session.UserId, tableId));
        await LoadProductsAsync();
    }

    public async Task SearchEnterAsync()
    {
        _searchGeneration++;
        var (qty, term) = Parse(SearchText);
        if (string.IsNullOrWhiteSpace(term))
            return;
        var exact = await _services.Sales.FindExactAllAsync(term, PriceList);
        if (exact.Count == 1)
        {
            SearchText = "";
            await AddAsync(exact[0].Id, qty);
            return;
        }

        if (exact.Count > 1)
        {
            ShowProducts(exact);
            return;
        }

        await LoadProductsAsync(term);
        if (Products.Count == 1)
        {
            var productId = Products[0].Id;
            SearchText = "";
            await AddAsync(productId, qty);
        }
    }

    public async Task PayAsync()
    {
        if (_sale is null || _sale.Lines.Count == 0)
            throw new DomainException("El ticket está vacío.");
        var methods = (await _services.Catalog.PaymentMethodsAsync()).Where(m => m.IsActive).ToList();
        var dialog = new PaymentWindow(_sale.Total, _sale.AllowCurrentAccount, methods) { Owner = _shell };
        if (dialog.ShowDialog() != true)
            return;
        var text = await _services.Sales.PayAsync(_sale.Id, _session.UserId, dialog.Payments);
        new TicketWindow(text) { Owner = _shell }.ShowDialog();
        await RefreshShiftAsync();
        await OpenCounterAsync();
    }

    public async Task PickCustomerAsync()
    {
        EnsureSale();
        var id = CustomerPick.Choose(_services, _sale!.CustomerId, _shell);
        if (id is null)
            return;
        Apply(await _services.Sales.SetCustomerAsync(_sale.Id, id.Value));
        await LoadProductsAsync();
    }

    public async Task DiscountAsync()
    {
        EnsureSale();
        var cap = (await _services.Company.GetTerminalAsync(_session.TerminalId)).MaxDiscountPercent;
        var percent = Prompt.Amount("Descuento", $"Porcentaje. Tope de esta caja: {cap:0.##}%", _sale!.TicketDiscountPercent);
        if (percent is null)
            return;
        var onTicket = SelectedLine is null || Prompt.Confirm("¿Aplicar el descuento a todo el ticket?\nElegí No para aplicarlo solo a la línea seleccionada.");
        if (onTicket)
            Apply(await _services.Sales.SetTicketDiscountAsync(_sale.Id, percent.Value));
        else
            Apply(await _services.Sales.SetLineDiscountAsync(_sale.Id, SelectedLine!.Id, percent.Value));
    }

    private async Task AddProductAsync(object? parameter)
    {
        if (parameter is not ProductTile tile)
            return;
        var (qty, _) = Parse(SearchText);
        await AddAsync(tile.Id, qty <= 0 ? 1 : qty);
        if (SearchText.Contains('*'))
            SearchText = "";
    }

    private async Task AddAsync(int productId, decimal quantity)
    {
        var snapshot = await _services.Sales.AddProductAsync(
            _session.TerminalId,
            _session.UserId,
            _sale?.Status == SaleStatus.Abierta ? _sale.Id : null,
            _sale?.TableId,
            productId,
            quantity);
        Apply(snapshot);
    }

    private async Task SelectFamilyAsync(object? parameter)
    {
        if (parameter is not FamilyChip chip)
            return;
        foreach (var family in Families)
            family.IsSelected = family == chip;
        _familyId = chip.Id;
        await LoadProductsAsync();
    }

    private async Task ParkAsync()
    {
        EnsureSale();
        await _services.Sales.ParkAsync(_sale!.Id);
        await OpenCounterAsync();
    }

    private async Task RecallAsync(object? parameter)
    {
        var id = parameter is ParkedRow row ? row.Id : Parked.FirstOrDefault()?.Id;
        if (id is null)
            return;
        Apply(await _services.Sales.RecallAsync(_session.TerminalId, id.Value));
        await LoadParkedAsync();
    }

    private async Task RemoveAsync()
    {
        if (_sale is null || SelectedLine is null)
            throw new DomainException("Elegí una línea del ticket.");
        Apply(await _services.Sales.RemoveLineAsync(_sale.Id, SelectedLine.Id));
    }

    private async Task ChangeQtyAsync(decimal delta)
    {
        if (_sale is null || SelectedLine is null)
            throw new DomainException("Elegí una línea del ticket.");
        Apply(await _services.Sales.SetQuantityAsync(_sale.Id, SelectedLine.Id, SelectedLine.Quantity + delta));
    }

    private async Task NoteAsync()
    {
        EnsureSale();
        if (SelectedLine != null && Prompt.Confirm("¿Querés anotar esta línea? Si no, la nota queda en el ticket."))
        {
            var lineNote = Prompt.Text("Nota de línea", "Se imprime en el ticket y en la comanda", "") ?? "";
            Apply(await _services.Sales.SetLineNoteAsync(_sale!.Id, SelectedLine.Id, lineNote));
            return;
        }

        var note = Prompt.Text("Nota del ticket", "Sale al pie del comprobante", _sale!.Note) ?? "";
        Apply(await _services.Sales.SetNoteAsync(_sale.Id, note));
    }

    private async Task KitchenAsync()
    {
        EnsureSale();
        var text = await _services.Sales.KitchenAsync(_sale!.Id, _session.UserId);
        Apply(await _services.Sales.GetAsync(_sale.Id));
        new TicketWindow(text) { Owner = _shell, Title = "Comanda" }.ShowDialog();
    }

    private async Task CancelAsync()
    {
        if (_sale is null)
            return;
        if (_sale.Lines.Count == 0)
            return;
        if (!Prompt.Confirm("¿Vaciar el ticket?"))
            return;
        Apply(await _services.Sales.ClearLinesAsync(_sale.Id));
    }

    private async Task OpenCashAsync()
    {
        var amount = Prompt.Amount("Abrir caja", "Fondo inicial", 0);
        if (amount is null)
            return;
        await _services.Cash.OpenAsync(_session.TerminalId, _session.UserId, amount.Value, null);
        await RefreshShiftAsync();
    }

    private int _searchGeneration;

    private async Task FilterTypedAsync()
    {
        var generation = ++_searchGeneration;
        var text = SearchText;
        try
        {
            await Task.Delay(160);
            if (generation != _searchGeneration || text.Contains('*'))
                return;
            await LoadProductsAsync(text);
        }
        catch (Exception ex)
        {
            if (generation == _searchGeneration)
                Prompt.Error(ex);
        }
    }

    private async Task LoadProductsAsync(string? term = null)
    {
        var text = term ?? (SearchText.Contains('*') ? "" : SearchText);
        var rows = await _services.Sales.ProductsAsync(_familyId, string.IsNullOrWhiteSpace(text) ? null : text, PriceList);
        ShowProducts(rows);
    }

    private void ShowProducts(IEnumerable<PosProductRow> rows)
    {
        Products.Clear();
        foreach (var row in rows)
        {
            Products.Add(new ProductTile
            {
                Id = row.Id,
                Code = row.Code,
                Name = row.Name,
                PriceText = Money.Format(row.Price),
                Color = row.Color,
                StockText = row.TrackStock ? Money.Qty(row.Stock) : ""
            });
        }
    }

    private async Task LoadParkedAsync()
    {
        var rows = await _services.Sales.ParkedAsync(_session.TerminalId);
        Parked.Clear();
        foreach (var row in rows)
            Parked.Add(new ParkedRow { Id = row.Id, Label = $"{row.OpenedAt:HH:mm}  {row.CustomerName}  {Money.Format(row.Total)}" });
    }

    private void Apply(SaleSnapshot? sale)
    {
        _sale = sale is { Status: SaleStatus.Abierta } ? sale : null;
        Header = _sale?.TableId is null || string.IsNullOrWhiteSpace(_sale.OpenedBy)
            ? _sale?.TableLabel ?? "Mostrador"
            : $"{_sale.TableLabel} · {_sale.OpenedBy}";
        CustomerName = _sale?.CustomerName ?? "Consumidor Final";
        SubtotalText = _sale is null ? "" : $"Subtotal {Money.Format(_sale.Subtotal)}";
        VatText = _sale is null ? "" : $"IVA contenido {Money.Format(_sale.VatTotal)}";
        TotalText = Money.Format(_sale?.Total ?? 0);
        HasItems = _sale?.Lines.Count > 0;
        var selected = SelectedLine?.Id;
        Lines.Clear();
        if (_sale != null)
        {
            foreach (var line in _sale.Lines)
            {
                var detail = $"{Money.Qty(line.Quantity)} × {Money.Format(line.UnitPrice)}";
                if (line.DiscountPercent > 0)
                    detail += $"  −{line.DiscountPercent:0.##}%";
                if (!string.IsNullOrWhiteSpace(line.Note))
                    detail += $"  · {line.Note}";
                if (line.SentToKitchen)
                    detail += "  · comanda";
                Lines.Add(new LineRow { Id = line.Id, Title = line.Name, Detail = detail, TotalText = Money.Format(line.Total), Quantity = line.Quantity });
            }
        }

        SelectedLine = Lines.FirstOrDefault(l => l.Id == selected) ?? Lines.LastOrDefault();
        _shell.ContextText.Text = Header;
    }

    private int PriceList => _sale?.PriceList ?? 1;

    private void EnsureSale()
    {
        if (_sale is null)
            throw new DomainException("Todavía no hay un ticket abierto.");
    }

    private static (decimal Quantity, string Term) Parse(string text)
    {
        var star = text.IndexOf('*');
        if (star > 0 && Money.TryParse(text[..star], out var qty) && qty > 0)
            return (qty, text[(star + 1)..].Trim());
        return (1, text.Trim());
    }
}

public static class CustomerPick
{
    public static int? Choose(AppServices services, int? currentId, Window owner)
    {
        var window = new CustomerPickWindow(services, currentId) { Owner = owner };
        return window.ShowDialog() == true ? window.CustomerId : null;
    }
}
