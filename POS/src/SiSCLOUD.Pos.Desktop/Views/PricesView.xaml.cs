using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SiSCLOUD.Pos.Domain;
using SiSCLOUD.Pos.Infrastructure;

namespace SiSCLOUD.Pos.Desktop.Views;

public partial class PricesView : UserControl
{
    private readonly AppServices _services;
    private List<PriceRow> _rows = [];
    private bool _ready;

    public PricesView(AppServices services)
    {
        InitializeComponent();
        _services = services;
        Loaded += async (_, _) => await LoadFiltersAsync();
    }

    private async Task LoadFiltersAsync()
    {
        var families = await _services.Catalog.FamiliesAsync();
        var suppliers = await _services.Catalog.SuppliersAsync();
        FamilyFilter.ItemsSource = new[] { new Choice<int?>("Todas las familias", null) }
            .Concat(families.Select(f => new Choice<int?>(f.Name, f.Id)))
            .ToList();
        SupplierFilter.ItemsSource = new[] { new Choice<int?>("Todos los proveedores", null) }
            .Concat(suppliers.Select(s => new Choice<int?>(s.Name, s.Id)))
            .ToList();
        KindFilter.ItemsSource = new[]
        {
            new Choice<ProductKind?>("Todos los tipos", null),
            new Choice<ProductKind?>("Producto", ProductKind.Producto),
            new Choice<ProductKind?>("Servicio", ProductKind.Servicio),
            new Choice<ProductKind?>("Insumo", ProductKind.Insumo),
            new Choice<ProductKind?>("Receta", ProductKind.Receta)
        };
        ActiveFilter.ItemsSource = new[]
        {
            new Choice<bool?>("Todos", null),
            new Choice<bool?>("Activos", true),
            new Choice<bool?>("Inactivos", false)
        };
        FamilyFilter.SelectedIndex = 0;
        SupplierFilter.SelectedIndex = 0;
        KindFilter.SelectedIndex = 0;
        ActiveFilter.SelectedIndex = 0;
        _ready = true;
        await ReloadAsync();
    }

    private async void List_Click(object sender, RoutedEventArgs e)
    {
        if (!ConfirmDiscard())
            return;
        await ReloadAsync();
    }

    private async void Search_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
            return;
        e.Handled = true;
        if (!ConfirmDiscard())
            return;
        await ReloadAsync();
    }

    private async Task ReloadAsync()
    {
        try
        {
            var family = (FamilyFilter.SelectedItem as Choice<int?>)?.Value;
            var supplier = (SupplierFilter.SelectedItem as Choice<int?>)?.Value;
            var kind = (KindFilter.SelectedItem as Choice<ProductKind?>)?.Value;
            var active = (ActiveFilter.SelectedItem as Choice<bool?>)?.Value;
            var listed = await _services.Catalog.PriceCatalogAsync(Search.Text, family, supplier, kind, active);
            _rows = listed.Select(p => new PriceRow(p)).ToList();
            ApplyMode();
            Grid.ItemsSource = _rows;
            CountText.Text = _rows.Count == 1 ? "1 producto" : $"{_rows.Count} productos";
        }
        catch (Exception ex)
        {
            Prompt.Error(ex);
        }
    }

    private void Mode_Changed(object sender, RoutedEventArgs e)
    {
        if (!_ready)
            return;
        ApplyMode();
    }

    private void ApplyMode()
    {
        var percent = PercentMode.IsChecked == true;
        var whole = WholeMode.IsChecked == true;
        foreach (var row in _rows)
            row.Refresh(percent, whole);
    }

    private void Fill_Click(object sender, RoutedEventArgs e)
    {
        if (_rows.Count == 0)
        {
            Prompt.Info("Primero listá los productos.");
            return;
        }

        var price = FillPrice.Text;
        var cost = FillCost.Text;
        if (string.IsNullOrWhiteSpace(price) && string.IsNullOrWhiteSpace(cost))
        {
            Prompt.Info("Escribí el precio, el costo, o los dos.");
            return;
        }

        foreach (var row in _rows)
        {
            if (!string.IsNullOrWhiteSpace(price))
                row.PriceInput = price;
            if (!string.IsNullOrWhiteSpace(cost))
                row.CostInput = cost;
        }
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var changes = _rows
                .Where(r => r.Touched)
                .Select(r => new PriceChange(r.Id, r.PriceInput, r.CostInput))
                .ToList();
            if (changes.Count == 0)
            {
                Prompt.Info("No hay cambios para guardar.");
                return;
            }

            if (_rows.Any(r => r.HasError))
            {
                Prompt.Info("Revisá los importes del listado antes de guardar.");
                return;
            }

            var owner = Window.GetWindow(this);
            var answer = MessageBox.Show(owner, $"Se actualizan {changes.Count} productos.", "Precios", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer != MessageBoxResult.Yes)
                return;

            var updated = await _services.Catalog.UpdatePricesAsync(changes, PercentMode.IsChecked == true, WholeMode.IsChecked == true);
            Prompt.Info(updated == 1 ? "Quedó actualizado 1 producto." : $"Quedaron actualizados {updated} productos.");
            FillPrice.Clear();
            FillCost.Clear();
            await ReloadAsync();
        }
        catch (Exception ex)
        {
            Prompt.Error(ex);
        }
    }

    private bool ConfirmDiscard()
    {
        if (!_rows.Any(r => r.Touched))
            return true;
        var owner = Window.GetWindow(this);
        return MessageBox.Show(owner, "Hay cambios sin guardar. Si listás de nuevo se descartan.", "Precios", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
    }

    private sealed record Choice<T>(string Label, T Value);

    private sealed class PriceRow : Observable
    {
        private string _priceInput = "";
        private string _costInput = "";
        private bool _percent = true;
        private bool _whole;

        public PriceRow(PriceCatalogRow row)
        {
            Id = row.Id;
            Code = row.Code;
            Name = row.Name;
            Family = row.Family;
            Supplier = row.Supplier;
            CurrentPrice = row.Price;
            CurrentCost = row.Cost;
        }

        public int Id { get; }
        public string Code { get; }
        public string Name { get; }
        public string Family { get; }
        public string Supplier { get; }
        public decimal CurrentPrice { get; }
        public decimal CurrentCost { get; }
        public string CurrentPriceText => Money.Format(CurrentPrice);
        public string CurrentCostText => Money.Format(CurrentCost);

        public string PriceInput
        {
            get => _priceInput;
            set
            {
                if (!Set(ref _priceInput, value))
                    return;
                OnPropertyChanged(nameof(NextPriceText));
            }
        }

        public string CostInput
        {
            get => _costInput;
            set
            {
                if (!Set(ref _costInput, value))
                    return;
                OnPropertyChanged(nameof(NextCostText));
            }
        }

        public bool Touched => !string.IsNullOrWhiteSpace(_priceInput) || !string.IsNullOrWhiteSpace(_costInput);

        public string NextPriceText => Preview(CurrentPrice, _priceInput);

        public string NextCostText => Preview(CurrentCost, _costInput);

        public bool HasError => Error(CurrentPrice, _priceInput) || Error(CurrentCost, _costInput);

        public void Refresh(bool percent, bool whole)
        {
            _percent = percent;
            _whole = whole;
            OnPropertyChanged(nameof(NextPriceText));
            OnPropertyChanged(nameof(NextCostText));
        }

        private string Preview(decimal current, string input)
        {
            try
            {
                var next = PriceAdjust.Apply(current, input, _percent, _whole);
                return next is null ? "" : Money.Format(next.Value);
            }
            catch (DomainException ex)
            {
                return ex.Message;
            }
        }

        private bool Error(decimal current, string input)
        {
            try
            {
                PriceAdjust.Apply(current, input, _percent, _whole);
                return false;
            }
            catch (DomainException)
            {
                return true;
            }
        }
    }
}
