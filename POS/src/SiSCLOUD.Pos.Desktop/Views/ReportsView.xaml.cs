using System.Windows;
using System.Windows.Controls;
using SiSCLOUD.Pos.Domain;
using SiSCLOUD.Pos.Infrastructure;

namespace SiSCLOUD.Pos.Desktop.Views;

public partial class ReportsView : UserControl
{
    private readonly AppServices _services;
    private readonly Session _session;

    public ReportsView(AppServices services, Session session)
    {
        InitializeComponent();
        _services = services;
        _session = session;
        Day.SelectedDate = services.Clock.Now.Date;
    }

    private SaleHistoryRow? Selected => Sales.SelectedItem as SaleHistoryRow;

    private async void Day_Changed(object? sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded && Day.SelectedDate is null)
            return;
        await ReloadAsync();
    }

    private async Task ReloadAsync()
    {
        if (Day.SelectedDate is not DateTime day)
            return;
        var report = await _services.Reports.DailyAsync(_session.TerminalId, day);
        Cards.Text = $"{report.Tickets} comprobantes   ·   cobrado {Money.Format(report.Charged)}   ·   efectivo {Money.Format(report.Cash)}   ·   promedio {Money.Format(report.Average)}";
        Sales.ItemsSource = report.Sales;
        Side.Items.Clear();
        foreach (var payment in report.Payments)
            Side.Items.Add($"{payment.Name}   {Money.Format(payment.Amount)}   ({payment.Count})");
        Side.Items.Add("—");
        foreach (var product in report.Top)
            Side.Items.Add($"{product.Name}   {Money.Qty(product.Quantity)}   {Money.Format(product.Total)}");
    }

    private async void Print_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is null) return;
        try
        {
            var text = await _services.Sales.TicketTextAsync(Selected.Id);
            new TicketWindow(text) { Owner = Window.GetWindow(this) }.ShowDialog();
        }
        catch (Exception ex) { Prompt.Error(ex); }
    }

    private async void Void_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is null || !Prompt.Confirm($"¿Anular {Selected.Number}?")) return;
        try
        {
            await _services.Sales.VoidAsync(Selected.Id, _session.UserId, _session.Role);
            await ReloadAsync();
        }
        catch (Exception ex) { Prompt.Error(ex); }
    }

    private async void Refund_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is null || !Prompt.Confirm($"¿Devolver {Selected.Number}? El dinero sale de la caja abierta.")) return;
        try
        {
            var text = await _services.Sales.RefundAsync(Selected.Id, _session.UserId, _session.Role);
            new TicketWindow(text) { Owner = Window.GetWindow(this), Title = "Devolución" }.ShowDialog();
            await ReloadAsync();
        }
        catch (Exception ex) { Prompt.Error(ex); }
    }
}
