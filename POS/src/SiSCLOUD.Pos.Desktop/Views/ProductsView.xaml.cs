using System.Windows;
using System.Windows.Controls;
using SiSCLOUD.Pos.Domain;
using SiSCLOUD.Pos.Infrastructure;

namespace SiSCLOUD.Pos.Desktop.Views;

public partial class ProductsView : UserControl
{
    private readonly AppServices _services;
    private readonly Session _session;

    public ProductsView(AppServices services, Session session)
    {
        InitializeComponent();
        _services = services;
        _session = session;
        Loaded += async (_, _) => await ReloadAsync();
    }

    private async void Search_Changed(object sender, TextChangedEventArgs e) => await ReloadAsync();

    private async Task ReloadAsync() => Grid.ItemsSource = await _services.Catalog.ProductsAsync(Search.Text);

    private ProductListRow? Selected => Grid.SelectedItem as ProductListRow;

    private async void New_Click(object sender, RoutedEventArgs e) => await Edit(null);
    private async void Edit_Click(object sender, RoutedEventArgs e) => await Edit(Selected?.Id);

    private async Task Edit(int? id)
    {
        try
        {
            var families = await _services.Catalog.FamiliesAsync();
            var suppliers = await _services.Catalog.SuppliersAsync();
            var current = id is int productId ? await _services.Catalog.GetProductAsync(productId) : null;
            var code = current?.Code ?? await _services.Catalog.NextCodeAsync();
            var editor = ProductDialog.Edit(current, code, families, suppliers, Window.GetWindow(this));
            if (editor is null) return;
            await _services.Catalog.SaveProductAsync(editor);
            await ReloadAsync();
        }
        catch (Exception ex) { Prompt.Error(ex); }
    }

    private async void Adjust_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is null) { Prompt.Info("Elegí un producto."); return; }
        try
        {
            var qty = Prompt.Amount("Ajuste de stock", "Cantidad. Usá negativo para restar.");
            if (qty is null || qty == 0) return;
            var reason = Prompt.Text("Ajuste", "Motivo");
            if (string.IsNullOrWhiteSpace(reason)) return;
            await _services.Catalog.AdjustStockAsync(Selected.Id, _session.UserId, qty.Value, reason);
            await ReloadAsync();
        }
        catch (Exception ex) { Prompt.Error(ex); }
    }

    private async void Receive_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var suppliers = (await _services.Catalog.SuppliersAsync()).Where(s => s.IsActive).ToList();
            var products = (await _services.Catalog.ProductsAsync(null)).Where(p => p.Active).ToList();
            var receipt = ReceiveDialog.Ask(suppliers, products, Window.GetWindow(this));
            if (receipt is null) return;
            await _services.Catalog.ReceiveAsync(receipt.Value.SupplierId, _session.UserId, receipt.Value.Lines, receipt.Value.Note);
            await ReloadAsync();
        }
        catch (Exception ex) { Prompt.Error(ex); }
    }

    private async void Family_Click(object sender, RoutedEventArgs e)
    {
        var choice = Prompt.Choice("Familia", "¿Qué querés hacer?", "Nueva familia", "Listar");
        if (choice == "Nueva familia")
            await CreateFamilyAsync();
        else if (choice == "Listar")
            new FamiliesWindow(_services) { Owner = Window.GetWindow(this) }.ShowDialog();
    }

    private async Task CreateFamilyAsync()
    {
        var name = Prompt.Text("Nueva familia", "Nombre");
        if (string.IsNullOrWhiteSpace(name))
            return;
        var color = Prompt.Color();
        if (color is null)
            return;
        try
        {
            var order = (await _services.Catalog.FamiliesAsync()).Count + 1;
            await _services.Catalog.SaveFamilyAsync(new FamilyEditor(null, name, color, order, true));
            Prompt.Info("Familia guardada.");
        }
        catch (Exception ex)
        {
            Prompt.Error(ex);
        }
    }

    private async void Supplier_Click(object sender, RoutedEventArgs e)
    {
        var name = Prompt.Text("Proveedor", "Nombre");
        if (string.IsNullOrWhiteSpace(name))
            return;
        var phone = Prompt.Text("Proveedor", "Teléfono", "") ?? "";
        try
        {
            await _services.Catalog.SaveSupplierAsync(new SupplierEditor(null, name, phone, "", "", true));
            Prompt.Info("Proveedor guardado. Ya lo podés elegir en el producto o en un ingreso.");
        }
        catch (Exception ex) { Prompt.Error(ex); }
    }

    private async void Promo_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is null) { Prompt.Info("Elegí el producto de la promoción."); return; }
        var name = Prompt.Text("Promoción", "Nombre", Selected.Name);
        if (string.IsNullOrWhiteSpace(name)) return;
        var percent = Prompt.Amount("Promoción", "Porcentaje");
        if (percent is null) return;
        try
        {
            await _services.Catalog.SavePromotionAsync(new PromotionEditor(null, name, null, Selected.Id, percent.Value, true));
            Prompt.Info("La promoción se aplica al agregar el producto.");
        }
        catch (Exception ex) { Prompt.Error(ex); }
    }
}
