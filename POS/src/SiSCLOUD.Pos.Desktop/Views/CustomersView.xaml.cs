using System.Windows;
using System.Windows.Controls;
using SiSCLOUD.Pos.Domain;
using SiSCLOUD.Pos.Infrastructure;

namespace SiSCLOUD.Pos.Desktop.Views;

public partial class CustomersView : UserControl
{
    private readonly AppServices _services;
    private readonly Session _session;

    public CustomersView(AppServices services, Session session)
    {
        InitializeComponent();
        _services = services;
        _session = session;
        Loaded += async (_, _) => await ReloadAsync();
    }

    private CustomerRow? Selected => Grid.SelectedItem as CustomerRow;

    private async void Search_Changed(object sender, TextChangedEventArgs e) => await ReloadAsync();

    private async Task ReloadAsync() => Grid.ItemsSource = await _services.Customers.SearchAsync(Search.Text);

    private async void Grid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        Ledger.Items.Clear();
        if (Selected is null) return;
        foreach (var row in await _services.Customers.LedgerAsync(Selected.Id))
            Ledger.Items.Add($"{row.When:dd/MM HH:mm}  {row.Kind}  {Money.Format(row.Amount)}  saldo {Money.Format(row.BalanceAfter)}");
    }

    private async void New_Click(object sender, RoutedEventArgs e) => await Save(null);
    private async void Edit_Click(object sender, RoutedEventArgs e) => await Save(Selected);

    private async Task Save(CustomerRow? current)
    {
        var name = Prompt.Text("Cliente", "Nombre", current?.Name ?? "");
        if (string.IsNullOrWhiteSpace(name)) return;
        var document = Prompt.Text("Cliente", "DNI o CUIT", current?.Document ?? "") ?? "";
        var account = current?.AllowCurrentAccount == true || Prompt.Confirm("¿Habilitar cuenta corriente?");
        var list = current?.PriceList ?? (Prompt.Confirm("¿Usar la lista 2, de precio mayorista?") ? 2 : 1);
        try
        {
            await _services.Customers.SaveAsync(new CustomerEditor(current?.Id, name, document, current?.TaxCondition ?? VatCondition.ConsumidorFinal, "", "", "", list, account, true));
            await ReloadAsync();
        }
        catch (Exception ex) { Prompt.Error(ex); }
    }

    private async void Collect_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is null) { Prompt.Info("Elegí un cliente."); return; }
        try
        {
            var amount = Prompt.Amount("Cobro de cuenta", $"Saldo {Money.Format(Selected.Balance)}");
            if (amount is null) return;
            await _services.Customers.CollectAsync(Selected.Id, _session.UserId, _session.TerminalId, amount.Value, PaymentKind.Efectivo, null);
            await ReloadAsync();
        }
        catch (Exception ex) { Prompt.Error(ex); }
    }
}
