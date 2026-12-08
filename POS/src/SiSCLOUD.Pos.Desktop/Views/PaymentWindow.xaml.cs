using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SiSCLOUD.Pos.Domain;

namespace SiSCLOUD.Pos.Desktop.Views;

public partial class PaymentWindow : Window
{
    private readonly decimal _total;
    private readonly bool _allowAccount;
    private readonly List<PaymentMethod> _methods;
    private readonly List<PaymentDraft> _payments = [];
    private PaymentKind _kind = PaymentKind.Efectivo;

    public IReadOnlyList<PaymentDraft> Payments => _payments;

    public PaymentWindow(decimal total, bool allowAccount, IReadOnlyList<PaymentMethod> methods)
    {
        InitializeComponent();
        _total = total;
        _allowAccount = allowAccount;
        _methods = methods.OrderBy(m => m.SortOrder).ToList();
        TotalText.Text = Money.Format(total);
        foreach (var method in _methods)
        {
            var button = new Button
            {
                Content = method.Name,
                Tag = method.Kind,
                Margin = new Thickness(0, 0, 8, 8),
                Style = method.Kind == PaymentKind.Efectivo ? Prompt.StyleOf("DarkButton") : Prompt.StyleOf("GhostButton")
            };
            button.Click += (_, _) => _kind = method.Kind;
            Methods.Children.Add(button);
        }

        AmountBox.Text = total.ToString("0.##", Money.Culture);
        AmountBox.Focus();
        AmountBox.SelectAll();
        Refresh();
    }

    private void Exact_Click(object sender, RoutedEventArgs e)
    {
        var pending = Math.Max(0, _total - _payments.Sum(p => p.Amount));
        AmountBox.Text = pending.ToString("0.##", Money.Culture);
    }

    private void Quick_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && decimal.TryParse(tag, out var amount))
            AmountBox.Text = amount.ToString("0.##", Money.Culture);
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!Money.TryParse(AmountBox.Text, out var amount) || amount <= 0)
                throw new DomainException("Escribí un importe mayor a cero.");
            if (_kind == PaymentKind.CuentaCorriente && !_allowAccount)
                throw new DomainException("Elegí un cliente con cuenta corriente habilitada.");
            var name = _methods.First(m => m.Kind == _kind).Name;
            _payments.Add(new PaymentDraft(_kind, Money.Round(amount), null));
            PaymentList.Items.Add($"{name}   {Money.Format(amount)}");
            Refresh();
        }
        catch (Exception ex)
        {
            Prompt.Error(ex);
        }
    }

    private void Confirm_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            SaleMath.ChangeDue(_total, _payments, _allowAccount);
            DialogResult = true;
        }
        catch (Exception ex)
        {
            Prompt.Error(ex);
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            Confirm_Click(this, new RoutedEventArgs());
            return;
        }

        if (e.Key == Key.F12)
        {
            e.Handled = true;
            Add_Click(this, new RoutedEventArgs());
        }
    }

    private void Refresh()
    {
        var paid = _payments.Sum(p => p.Amount);
        var pending = _total - paid;
        PendingText.Text = pending > 0 ? $"Falta {Money.Format(pending)}" : "Pago completo";
        var cash = _payments.Where(p => p.Kind == PaymentKind.Efectivo).Sum(p => p.Amount);
        var other = paid - cash;
        ChangeText.Text = other <= _total && paid >= _total ? Money.Format(paid - _total) : Money.Format(0);
    }
}
