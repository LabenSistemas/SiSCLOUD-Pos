using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SiSCLOUD.Pos.Domain;
using SiSCLOUD.Pos.Infrastructure;

namespace SiSCLOUD.Pos.Desktop.Views;

public partial class StockCountView : UserControl
{
    private readonly AppServices _services;
    private readonly Session _session;
    private readonly ObservableCollection<CountLine> _lines = [];

    public StockCountView(AppServices services, Session session)
    {
        InitializeComponent();
        _services = services;
        _session = session;
        Grid.ItemsSource = _lines;
        Loaded += (_, _) => Search.Focus();
        RefreshCount();
    }

    private async void Search_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
            return;
        e.Handled = true;
        await AcceptAsync();
    }

    private async void Add_Click(object sender, RoutedEventArgs e) => await AcceptAsync();

    private async Task AcceptAsync()
    {
        var term = Search.Text.Trim();
        if (term.Length == 0)
            return;

        try
        {
            var exact = await _services.Catalog.FindCountExactAsync(term);
            if (exact != null)
            {
                Add(exact);
                return;
            }

            var found = await _services.Catalog.SearchCountAsync(term);
            if (found.Count == 1)
            {
                Add(found[0]);
                return;
            }

            if (found.Count == 0)
            {
                Prompt.Info("No hay un producto con ese dato.");
                return;
            }

            Matches.ItemsSource = found.Select(p => new Match(p)).ToList();
            MatchesScroll.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            Prompt.Error(ex);
        }
    }

    private void Match_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: Match match })
            return;
        Add(match.Product);
    }

    private void Add(CountProduct product)
    {
        if (!product.TrackStock)
        {
            Prompt.Info($"{product.Name} no controla stock.");
            Search.Clear();
            Search.Focus();
            return;
        }

        var line = _lines.FirstOrDefault(l => l.Id == product.Id);
        if (line is null)
        {
            line = new CountLine(product);
            _lines.Insert(0, line);
        }
        else
        {
            line.Add(1);
        }

        Matches.ItemsSource = null;
        MatchesScroll.Visibility = Visibility.Collapsed;
        Search.Clear();
        Grid.SelectedItem = line;
        Grid.ScrollIntoView(line);
        RefreshCount();
        Search.Focus();
    }

    private void Count_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not TextBox box || box.IsKeyboardFocusWithin)
            return;
        e.Handled = true;
        box.Focus();
        box.SelectionStart = box.Text.Length;
    }

    private void Count_TextChanged(object sender, TextChangedEventArgs e) => RefreshCount();

    private void Plus_Click(object sender, RoutedEventArgs e)
    {
        if (LineFrom(sender) is not CountLine line)
            return;
        line.Add(1);
        RefreshCount();
    }

    private void Minus_Click(object sender, RoutedEventArgs e)
    {
        if (LineFrom(sender) is not CountLine line || line.Counted == 0)
            return;
        line.Add(-1);
        RefreshCount();
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (LineFrom(sender) is not CountLine line)
            return;
        _lines.Remove(line);
        RefreshCount();
        Search.Focus();
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        if (_lines.Count == 0)
            return;
        var owner = Window.GetWindow(this);
        if (MessageBox.Show(owner, "Se vacía el conteo sin tocar el stock.", "Conteo", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        _lines.Clear();
        RefreshCount();
        Search.Focus();
    }

    private async void Process_Click(object sender, RoutedEventArgs e)
    {
        if (_lines.Count == 0)
        {
            Prompt.Info("El conteo está vacío.");
            return;
        }

        var owner = Window.GetWindow(this);
        var answer = MessageBox.Show(
            owner,
            $"El stock de {_lines.Count} productos va a quedar igual a lo contado.",
            "Conteo",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes)
            return;

        try
        {
            var lines = _lines.Select(l => new StockCountLine(l.Id, l.Counted)).ToList();
            await _services.Catalog.ApplyCountAsync(_session.UserId, lines);
            Prompt.Info("Listo. El stock quedó igual a lo contado.");
            _lines.Clear();
            RefreshCount();
            Search.Focus();
        }
        catch (Exception ex)
        {
            Prompt.Error(ex);
        }
    }

    private void RefreshCount()
    {
        var units = _lines.Sum(l => l.Counted);
        CountText.Text = _lines.Count == 0
            ? "Todavía no hay productos."
            : $"{_lines.Count} productos · {Money.Qty(units)} contados";
    }

    private static CountLine? LineFrom(object sender) =>
        sender is Button { DataContext: CountLine line } ? line : null;

    private sealed record Match(CountProduct Product)
    {
        public string Label => $"{Product.Code}    {Product.Name}";
    }

    private sealed class CountLine : Observable
    {
        private decimal _counted = 1;
        private string _text = "1";

        public CountLine(CountProduct product)
        {
            Id = product.Id;
            Code = product.Code;
            Name = product.Name;
            Stock = product.Stock;
        }

        public int Id { get; }
        public string Code { get; }
        public string Name { get; }
        public decimal Stock { get; }
        public string StockText => Money.Qty(Stock);
        public decimal Counted => _counted;
        public string DifferenceText => Money.Qty(_counted - Stock);

        public string CountInput
        {
            get => _text;
            set
            {
                var digits = new string((value ?? "").Where(char.IsDigit).ToArray());
                if (digits.Length > 9)
                    digits = digits[..9];
                if (_text == digits)
                    return;
                _text = digits;
                _counted = digits.Length == 0 ? 0 : decimal.Parse(digits, CultureInfo.InvariantCulture);
                OnPropertyChanged(nameof(CountInput));
                OnPropertyChanged(nameof(DifferenceText));
            }
        }

        public void Add(decimal amount)
        {
            var next = Math.Max(0, _counted + amount);
            if (next > 999_999_999)
                next = 999_999_999;
            _counted = decimal.Truncate(next);
            _text = _counted.ToString("0", CultureInfo.InvariantCulture);
            OnPropertyChanged(nameof(CountInput));
            OnPropertyChanged(nameof(DifferenceText));
        }
    }
}
