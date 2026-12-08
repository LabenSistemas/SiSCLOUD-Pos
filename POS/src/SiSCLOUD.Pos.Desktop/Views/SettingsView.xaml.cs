using System.Windows;
using System.Windows.Controls;
using SiSCLOUD.Pos.Domain;
using SiSCLOUD.Pos.Infrastructure;

namespace SiSCLOUD.Pos.Desktop.Views;

public partial class SettingsView : UserControl
{
    private readonly AppServices _services;
    private readonly Session _session;
    private TerminalProfile? _terminal;

    public SettingsView(AppServices services, Session session)
    {
        InitializeComponent();
        _services = services;
        _session = session;
        Loaded += async (_, _) => await LoadAsync();
    }

    private async Task LoadAsync()
    {
        var company = await _services.Company.GetCompanyAsync();
        Trade.Text = company.TradeName;
        Legal.Text = company.LegalName;
        Cuit.Text = company.Cuit;
        Address.Text = company.Address;
        City.Text = company.City;
        Phone.Text = company.Phone;
        Footer.Text = company.Footer;
        UseTables.IsChecked = company.UseTables;
        TableCount.Text = company.TableCount.ToString();
        _terminal = await _services.Company.GetTerminalAsync(_session.TerminalId);
        Terminal.Text = _terminal.Description;
        Cap.Text = _terminal.MaxDiscountPercent.ToString("0.##", Money.Culture);
        PriceEdit.IsChecked = _terminal.AllowPriceEdit;
        QtyEdit.IsChecked = _terminal.AllowQtyEdit;
        GroupLines.IsChecked = _terminal.GroupIdenticalLines;
        Users.ItemsSource = await _services.Auth.UsersAsync();
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!int.TryParse(TableCount.Text, out var tables) || !Money.TryParse(Cap.Text, out var cap) || _terminal is null)
                throw new DomainException("Revisá la cantidad de mesas y el tope de descuento.");
            var current = await _services.Company.GetCompanyAsync();
            await _services.Company.SaveCompanyAsync(new CompanyProfile(Legal.Text, Trade.Text, Cuit.Text, Address.Text, City.Text, Phone.Text, current.GrossIncome, Footer.Text, tables, UseTables.IsChecked == true));
            await _services.Company.SaveTerminalAsync(_terminal with
            {
                Description = Terminal.Text,
                MaxDiscountPercent = cap,
                AllowPriceEdit = PriceEdit.IsChecked == true,
                AllowQtyEdit = QtyEdit.IsChecked == true,
                GroupIdenticalLines = GroupLines.IsChecked == true
            });
            Prompt.Info("Configuración guardada.");
        }
        catch (Exception ex) { Prompt.Error(ex); }
    }

    private async void User_Click(object sender, RoutedEventArgs e)
    {
        var username = Prompt.Text("Usuario", "Usuario, sin espacios");
        if (string.IsNullOrWhiteSpace(username)) return;
        var name = Prompt.Text("Usuario", "Nombre para mostrar");
        if (string.IsNullOrWhiteSpace(name)) return;
        var password = Prompt.Text("Usuario", "Clave inicial");
        if (string.IsNullOrWhiteSpace(password)) return;
        var admin = Prompt.Confirm("¿Es administrador? Si no, queda como cajero.");
        try
        {
            await _services.Auth.SaveUserAsync(_session.Role, null, username, name, admin ? UserRole.Administrador : UserRole.Cajero, password, true);
            Users.ItemsSource = await _services.Auth.UsersAsync();
        }
        catch (Exception ex) { Prompt.Error(ex); }
    }

    private async void Password_Click(object sender, RoutedEventArgs e)
    {
        var current = Prompt.Text("Mi clave", "Clave actual");
        if (current is null) return;
        var next = Prompt.Text("Mi clave", "Clave nueva");
        if (next is null) return;
        try
        {
            await _services.Auth.ChangePasswordAsync(_session.UserId, current, next);
            Prompt.Info("Clave actualizada.");
        }
        catch (Exception ex) { Prompt.Error(ex); }
    }
}
