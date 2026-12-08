using System.Windows;
using System.Windows.Controls;
using SiSCLOUD.Pos.Domain;
using SiSCLOUD.Pos.Infrastructure;

namespace SiSCLOUD.Pos.Desktop.Views;

public partial class CashView : UserControl
{
    private readonly AppServices _services;
    private readonly Session _session;

    public CashView(AppServices services, Session session)
    {
        InitializeComponent();
        _services = services;
        _session = session;
        Loaded += async (_, _) => await ReloadAsync();
    }

    private async Task ReloadAsync()
    {
        var cash = await _services.Cash.CurrentAsync(_session.TerminalId);
        Summary.ItemsSource = new[]
        {
            cash is null
                ? new CashHeader("Cerrada", "—", "—", "—", "—", "—", "0")
                : new CashHeader(
                    $"Abierta {cash.OpenedAt:HH:mm} · {cash.OpenedBy}",
                    Money.Format(cash.Opening),
                    Money.Format(cash.CashSales),
                    Money.Format(cash.Income),
                    Money.Format(cash.Expense),
                    Money.Format(cash.Expected),
                    cash.TicketCount.ToString(Money.Culture))
        };
        Moves.ItemsSource = await _services.Cash.MovementsAsync(_session.TerminalId);
    }

    private async void Open_Click(object sender, RoutedEventArgs e) => await Run(async () =>
    {
        var amount = Prompt.Amount("Abrir caja", "Fondo inicial", 0);
        if (amount is null) return;
        await _services.Cash.OpenAsync(_session.TerminalId, _session.UserId, amount.Value, null);
        await ReloadAsync();
    });

    private async void In_Click(object sender, RoutedEventArgs e) => await Move(CashMovementKind.Ingreso);
    private async void Out_Click(object sender, RoutedEventArgs e) => await Move(CashMovementKind.Egreso);

    private async Task Move(CashMovementKind kind) => await Run(async () =>
    {
        var amount = Prompt.Amount(kind == CashMovementKind.Ingreso ? "Ingreso" : "Egreso", "Importe");
        if (amount is null) return;
        var reason = Prompt.Text("Motivo", "¿Por qué entra o sale este dinero?");
        if (string.IsNullOrWhiteSpace(reason)) return;
        await _services.Cash.MoveAsync(_session.TerminalId, _session.UserId, kind, amount.Value, reason);
        await ReloadAsync();
    });

    private async void Close_Click(object sender, RoutedEventArgs e) => await Run(async () =>
    {
        var counted = Prompt.Amount("Arqueo", "Efectivo contado en el cajón");
        if (counted is null) return;
        var text = await _services.Cash.CloseAsync(_session.TerminalId, _session.UserId, counted.Value, null);
        new TicketWindow(text) { Owner = Window.GetWindow(this), Title = "Cierre de caja" }.ShowDialog();
        await ReloadAsync();
    });

    private async Task Run(Func<Task> action)
    {
        try { await action(); }
        catch (Exception ex) { Prompt.Error(ex); }
    }

    private sealed record CashHeader(string State, string Opening, string Sales, string Income, string Expense, string Expected, string Tickets);
}
