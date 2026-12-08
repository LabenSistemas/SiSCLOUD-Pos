using System.Windows;
using System.Windows.Controls;
using SiSCLOUD.Pos.Domain;
using SiSCLOUD.Pos.Infrastructure;

namespace SiSCLOUD.Pos.Desktop.Views;

public static class ProductDialog
{
    public static ProductEditor? Edit(ProductEditor? current, string code, IReadOnlyList<FamilyRow> families, IReadOnlyList<SupplierRow> suppliers, Window? owner)
    {
        var window = new Window
        {
            Title = current is null ? "Nuevo producto" : "Editar producto",
            Width = 560,
            Height = 720,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = owner,
            Background = Prompt.Brush("CreamBrush")
        };
        var codeBox = Field(code);
        var nameBox = Field(current?.Name ?? "");
        var family = new ComboBox { Height = 42, DisplayMemberPath = "Name", SelectedValuePath = "Id", ItemsSource = families, SelectedValue = current?.FamilyId ?? families.FirstOrDefault()?.Id };
        var supplier = new ComboBox { Height = 42, DisplayMemberPath = "Name", SelectedValuePath = "Id", ItemsSource = suppliers };
        if (current?.SupplierId is int supplierId) supplier.SelectedValue = supplierId;
        var kind = EnumBox<ProductKind>(current?.Kind ?? ProductKind.Producto);
        var unit = EnumBox<SaleUnit>(current?.Unit ?? SaleUnit.Unidad);
        var vat = new ComboBox { Height = 42, ItemsSource = new decimal[] { 0, 10.5m, 21, 27 }, SelectedItem = current?.VatRate ?? 21m };
        var price = Field(MoneyText(current?.Price));
        var price2 = Field(MoneyText(current?.Price2));
        var max = Field(current?.MaxDiscountPercent.ToString("0.##", Money.Culture) ?? "100");
        var cost = Field(MoneyText(current?.Cost));
        var stock = Field(current is null ? "0" : current.Stock.ToString("0.###", Money.Culture));
        stock.IsReadOnly = current != null;
        var min = Field(current?.MinStock.ToString("0.###", Money.Culture) ?? "0");
        var barcode = Field(current?.Barcode ?? "");
        var active = new CheckBox { Content = "Activo", IsChecked = current?.IsActive ?? true, Margin = new Thickness(0, 8, 0, 0) };
        var track = new CheckBox { Content = "Controla stock", IsChecked = current?.TrackStock ?? true, Margin = new Thickness(0, 8, 0, 0) };
        var root = new ScrollViewer
        {
            Content = Stack(
                Label("Código"), codeBox, Label("Nombre"), nameBox, Label("Familia"), family, Label("Proveedor"), supplier,
                Label("Tipo"), kind, Label("Unidad"), unit, Label("IVA"), vat,
                Label("Precio"), price, Label("Precio 2 / mayorista"), price2, Label("Tope de descuento %"), max, Label("Costo"), cost,
                Label("Stock"), stock, Label("Stock mínimo"), min, Label("Código de barras"), barcode, active, track)
        };
        var cancel = Prompt.Ghost("Cancelar");
        cancel.Click += (_, _) => window.DialogResult = false;
        var save = Prompt.Primary("Guardar");
        save.Click += (_, _) => window.DialogResult = true;
        var dock = new DockPanel { Margin = new Thickness(18) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(cancel);
        buttons.Children.Add(save);
        DockPanel.SetDock(buttons, Dock.Bottom);
        dock.Children.Add(buttons);
        dock.Children.Add(root);
        window.Content = dock;
        if (window.ShowDialog() != true)
            return null;
        if (!Money.TryParse(price.Text, out var priceValue) || !Money.TryParse(Zero(price2.Text), out var price2Value) || !Money.TryParse(Zero(cost.Text), out var costValue) || !Money.TryParse(Zero(max.Text), out var maxValue) || !Money.TryParse(Zero(stock.Text), out var stockValue) || !Money.TryParse(Zero(min.Text), out var minValue))
            throw new DomainException("Revisá los importes del producto.");
        return new ProductEditor(
            current?.Id,
            codeBox.Text,
            nameBox.Text,
            family.SelectedValue is int familyId ? familyId : 0,
            supplier.SelectedValue as int?,
            (ProductKind)kind.SelectedItem!,
            active.IsChecked == true,
            barcode.Text,
            current?.Description ?? "",
            priceValue,
            price2Value,
            (decimal)vat.SelectedItem!,
            maxValue,
            costValue,
            stockValue,
            minValue,
            track.IsChecked == true,
            (SaleUnit)unit.SelectedItem!);
    }

    private static string MoneyText(decimal? value) => value is null or 0 ? "" : value.Value.ToString("0.##", Money.Culture);
    private static string Zero(string text) => string.IsNullOrWhiteSpace(text) ? "0" : text;
    private static TextBox Field(string text) => new() { Text = text, Style = Prompt.StyleOf("FieldBox"), Margin = new Thickness(0, 0, 0, 8) };
    private static TextBlock Label(string text) => new() { Text = text, Style = Prompt.StyleOf("FieldLabel") };

    private static ComboBox EnumBox<T>(T selected) where T : struct, Enum => new()
    {
        Height = 42,
        Margin = new Thickness(0, 0, 0, 8),
        ItemsSource = Enum.GetValues<T>(),
        SelectedItem = selected
    };

    private static StackPanel Stack(params UIElement[] children)
    {
        var panel = new StackPanel();
        foreach (var child in children)
            panel.Children.Add(child);
        return panel;
    }
}

public static class ReceiveDialog
{
    public static (int SupplierId, IReadOnlyList<ReceiptLine> Lines, string? Note)? Ask(IReadOnlyList<SupplierRow> suppliers, IReadOnlyList<ProductListRow> products, Window? owner)
    {
        if (suppliers.Count == 0)
            throw new DomainException("Cargá un proveedor antes de ingresar mercadería.");
        var window = new Window
        {
            Title = "Ingreso de mercadería",
            Width = 560,
            Height = 460,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = owner,
            Background = Prompt.Brush("CreamBrush")
        };
        var supplier = new ComboBox { Height = 42, DisplayMemberPath = "Name", SelectedValuePath = "Id", ItemsSource = suppliers, SelectedIndex = 0 };
        var product = new ComboBox { Height = 42, DisplayMemberPath = "Name", SelectedValuePath = "Id", ItemsSource = products, SelectedIndex = 0, Margin = new Thickness(0, 8, 0, 0) };
        var qty = new TextBox { Style = Prompt.StyleOf("FieldBox"), Margin = new Thickness(0, 8, 0, 0) };
        var cost = new TextBox { Style = Prompt.StyleOf("FieldBox"), Margin = new Thickness(0, 8, 0, 0) };
        var note = new TextBox { Style = Prompt.StyleOf("FieldBox"), Margin = new Thickness(0, 8, 0, 0) };
        var list = new ListBox { Margin = new Thickness(0, 8, 0, 0), Height = 120 };
        var lines = new List<ReceiptLine>();
        var add = Prompt.Ghost("Sumar línea");
        add.Margin = new Thickness(0, 8, 0, 0);
        add.HorizontalAlignment = HorizontalAlignment.Left;
        add.Click += (_, _) =>
        {
            if (product.SelectedValue is not int productId || !Money.TryParse(qty.Text, out var quantity) || !Money.TryParse(cost.Text, out var unitCost))
            {
                Prompt.Info("Elegí producto, cantidad y costo.");
                return;
            }
            lines.Add(new ReceiptLine(productId, quantity, unitCost));
            list.Items.Add($"{product.Text}  × {Money.Qty(quantity)}  a {Money.Format(unitCost)}");
        };
        var save = Prompt.Primary("Guardar ingreso");
        save.Click += (_, _) => window.DialogResult = true;
        var cancel = Prompt.Ghost("Cancelar");
        cancel.Click += (_, _) => window.DialogResult = false;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(cancel);
        buttons.Children.Add(save);
        var root = new StackPanel { Margin = new Thickness(18) };
        root.Children.Add(new TextBlock { Text = "Proveedor", Style = Prompt.StyleOf("FieldLabel") });
        root.Children.Add(supplier);
        root.Children.Add(new TextBlock { Text = "Producto", Style = Prompt.StyleOf("FieldLabel"), Margin = new Thickness(0, 8, 0, 0) });
        root.Children.Add(product);
        root.Children.Add(qty);
        root.Children.Add(cost);
        root.Children.Add(add);
        root.Children.Add(list);
        root.Children.Add(note);
        root.Children.Add(buttons);
        window.Content = root;
        return window.ShowDialog() == true && supplier.SelectedValue is int supplierId
            ? (supplierId, lines, note.Text)
            : null;
    }
}
