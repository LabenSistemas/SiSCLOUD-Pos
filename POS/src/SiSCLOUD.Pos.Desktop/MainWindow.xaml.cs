using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using SiSCLOUD.Pos.Desktop.ViewModels;
using SiSCLOUD.Pos.Desktop.Views;
using SiSCLOUD.Pos.Domain;
using SiSCLOUD.Pos.Infrastructure;

namespace SiSCLOUD.Pos.Desktop;

public partial class MainWindow : Window
{
    private readonly AppServices _services;
    private readonly Session _session;
    private readonly SaleViewModel _sale;
    private readonly SaleView _saleView;
    private readonly DispatcherTimer _clock;
    private CustomerDisplayWindow? _display;
    private bool _allowClose;
    private bool _unlocking;
    private DispatcherTimer? _hold;

    public bool ExitApplication { get; private set; }

    private bool CanCloseProgram => _session.Username.Equals("admin", StringComparison.OrdinalIgnoreCase);

    public MainWindow(AppServices services, Session session, WorkstationSettings settings)
    {
        InitializeComponent();
        Kiosk.Apply(this);
        _services = services;
        _session = session;
        _ = settings;
        Kiosk.AllowSystemClose = CanCloseProgram;
        ExitButton.Visibility = CanCloseProgram ? Visibility.Visible : Visibility.Collapsed;
        Closed += (_, _) => Kiosk.AllowSystemClose = false;
        UserText.Text = $"{session.DisplayName} · {session.TerminalName}";
        ProductsButton.Visibility = Access.CanManageCatalog(session.Role) ? Visibility.Visible : Visibility.Collapsed;
        PricesButton.Visibility = Access.CanManageCatalog(session.Role) ? Visibility.Visible : Visibility.Collapsed;
        CountButton.Visibility = Access.CanManageCatalog(session.Role) ? Visibility.Visible : Visibility.Collapsed;
        ReportsButton.Visibility = Access.CanSeeReports(session.Role) ? Visibility.Visible : Visibility.Collapsed;
        SettingsButton.Visibility = Access.CanManageSettings(session.Role) ? Visibility.Visible : Visibility.Collapsed;
        _sale = new SaleViewModel(services, session, this);
        _saleView = new SaleView { DataContext = _sale };
        _clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _clock.Tick += async (_, _) => await RefreshStatusAsync();
        Loaded += async (_, _) =>
        {
            await _sale.InitializeAsync();
            ShowSale();
            _clock.Start();
            await RefreshStatusAsync();
            await OfferOpenCashAsync();
        };
    }

    public async Task OpenTableAsync(int tableId)
    {
        await _sale.OpenTableAsync(tableId);
        ShowSale();
    }

    public async Task ShowCounterAsync()
    {
        await _sale.OpenCounterAsync();
        ShowSale();
    }

    public void ShowSale()
    {
        Drawer.Visibility = Visibility.Collapsed;
        Pages.Content = _saleView;
        ContextText.Text = _sale.Header;
        _saleView.FocusSearch();
    }

    private void Menu_Click(object sender, RoutedEventArgs e) =>
        Drawer.Visibility = Drawer.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;

    private void GoSale_Click(object sender, RoutedEventArgs e) => ShowSale();

    private void GoTables_Click(object sender, RoutedEventArgs e) => Show(new TablesView(this, _services));

    private void ComandaQr_Click(object sender, RoutedEventArgs e)
    {
        Drawer.Visibility = Visibility.Collapsed;
        ComandaQr.Show(this);
    }

    private void GoCash_Click(object sender, RoutedEventArgs e) => Show(new CashView(_services, _session));

    private void GoReports_Click(object sender, RoutedEventArgs e) => Show(new ReportsView(_services, _session));

    private void GoProducts_Click(object sender, RoutedEventArgs e) => Show(new ProductsView(_services, _session));

    private void GoPrices_Click(object sender, RoutedEventArgs e) => Show(new PricesView(_services));

    private void GoCount_Click(object sender, RoutedEventArgs e) => Show(new StockCountView(_services, _session));

    private void GoCustomers_Click(object sender, RoutedEventArgs e) => Show(new CustomersView(_services, _session));

    private void GoSettings_Click(object sender, RoutedEventArgs e) => Show(new SettingsView(_services, _session));

    private void Show(FrameworkElement view)
    {
        Drawer.Visibility = Visibility.Collapsed;
        Pages.Content = view;
        ContextText.Text = view switch
        {
            TablesView => "Mesas",
            CashView => "Caja",
            ReportsView => "Ventas y reportes",
            ProductsView => "Productos",
            PricesView => "Precios",
            StockCountView => "Conteo",
            CustomersView => "Clientes",
            SettingsView => "Configuración",
            _ => "SiSCLOUD"
        };
    }

    private void Display_Click(object sender, RoutedEventArgs e)
    {
        Drawer.Visibility = Visibility.Collapsed;
        if (_display is null || !_display.IsLoaded)
        {
            _display = new CustomerDisplayWindow { DataContext = _sale, Owner = this };
            _display.Closed += (_, _) => _display = null;
            PlaceOnSecondScreen(_display);
            _display.Show();
        }
        else
        {
            _display.Activate();
        }
    }

    private static void PlaceOnSecondScreen(Window window)
    {
        var area = SecondScreen.Find();
        if (area is null)
            return;
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = area.Value.Left;
        window.Top = area.Value.Top;
        window.Width = area.Value.Width;
        window.Height = area.Value.Height;
        window.WindowState = WindowState.Maximized;
    }

    private void Keyboard_Click(object sender, RoutedEventArgs e)
    {
        Drawer.Visibility = Visibility.Collapsed;
        try
        {
            Kiosk.ShowKeyboard(this, windows: true);
        }
        catch (Exception ex)
        {
            Prompt.Error(ex);
        }
    }

    private void Logout_Click(object sender, RoutedEventArgs e)
    {
        if (!LeaveOpenTicket())
            return;
        _allowClose = true;
        Close();
    }

    private void Exit_Click(object sender, RoutedEventArgs e)
    {
        if (!CanCloseProgram || !Prompt.Confirm("¿Cerrar el programa y volver a Windows?"))
            return;
        if (!LeaveOpenTicket())
            return;
        ExitApplication = true;
        _allowClose = true;
        Close();
    }

    private void Brand_Pressed(object sender, RoutedEventArgs e)
    {
        if (CanCloseProgram || _hold is not null)
            return;
        _hold = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _hold.Tick += async (_, _) =>
        {
            StopHold();
            await UnlockExitAsync();
        };
        _hold.Start();
    }

    private void Brand_Released(object sender, RoutedEventArgs e) => StopHold();

    private void StopHold()
    {
        _hold?.Stop();
        _hold = null;
    }

    private async void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F12 && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            e.Handled = true;
            if (!CanCloseProgram)
                await UnlockExitAsync();
            return;
        }

        if (Pages.Content is not SaleView || e.Key is not (Key.F2 or Key.F4 or Key.F8 or Key.F9 or Key.F12 or Key.O))
            return;
        if (e.Key == Key.O && Keyboard.Modifiers != ModifierKeys.Control)
            return;
        e.Handled = true;
        try
        {
            switch (e.Key)
            {
                case Key.F2: _saleView.FocusSearch(); break;
                case Key.F4: await _sale.PickCustomerAsync(); break;
                case Key.F8: await _sale.DiscountAsync(); break;
                case Key.F9: await ToggleFloorAsync(); break;
                case Key.F12: await _sale.PayAsync(); break;
                case Key.O: Menu_Click(this, new RoutedEventArgs()); break;
            }
        }
        catch (Exception ex)
        {
            Prompt.Error(ex);
        }
    }

    private async Task ToggleFloorAsync()
    {
        if (Pages.Content is TablesView)
        {
            await _sale.OpenCounterAsync();
            ShowSale();
            return;
        }

        var company = await _services.Company.GetCompanyAsync();
        if (!company.UseTables)
        {
            Prompt.Info("Las mesas están desactivadas en Configuración.");
            return;
        }

        Show(new TablesView(this, _services));
    }

    private async Task OfferOpenCashAsync()
    {
        if (await _services.Cash.CurrentAsync(_session.TerminalId) != null)
            return;
        if (!Prompt.Confirm("La caja está cerrada. ¿La abrís ahora?"))
            return;
        try
        {
            var amount = Prompt.Amount("Abrir caja", "Fondo inicial", 0);
            if (amount is null)
                return;
            await _services.Cash.OpenAsync(_session.TerminalId, _session.UserId, amount.Value, null);
            await _sale.RefreshShiftAsync();
            await RefreshStatusAsync();
        }
        catch (Exception ex)
        {
            Prompt.Error(ex);
        }
    }

    private async Task RefreshStatusAsync()
    {
        ClockText.Text = _services.Clock.Now.ToString("dd/MM/yyyy  HH:mm", Money.Culture);
        var cash = await _services.Cash.CurrentAsync(_session.TerminalId);
        StatusText.Text = cash is null
            ? "Caja cerrada   ·   F2 buscar   ·   F7 teclado   ·   F9 mesas   ·   F12 cobrar"
            : $"Caja abierta {cash.OpenedAt:HH:mm}   ·   Esperado {Money.Format(cash.Expected)}   ·   {cash.TicketCount} tickets   ·   F2 buscar   ·   F4 cliente   ·   F7 teclado   ·   F8 dto   ·   F9 mesas   ·   F12 cobrar";
        ContextText.Text = Pages.Content is SaleView ? _sale.Header : ContextText.Text;
        TablesButton.Visibility = _sale.UseTables ? Visibility.Visible : Visibility.Collapsed;
    }

    private async Task UnlockExitAsync()
    {
        if (_unlocking)
            return;
        _unlocking = true;
        try
        {
            var password = Prompt.Password("Salir del sistema", "Clave de admin");
            if (string.IsNullOrEmpty(password))
                return;

            var session = await _services.Auth.LoginAsync("admin", password, _session.TerminalId);
            if (!session.Username.Equals("admin", StringComparison.OrdinalIgnoreCase))
                return;
            if (!LeaveOpenTicket())
                return;

            ExitApplication = true;
            _allowClose = true;
            Kiosk.RestartExplorer();
            Close();
        }
        catch (Exception ex)
        {
            Prompt.Error(ex);
        }
        finally
        {
            _unlocking = false;
        }
    }

    private bool LeaveOpenTicket() =>
        !_sale.HasItems || Prompt.Confirm("Hay un ticket sin cobrar. ¿Salir igual?");

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (_allowClose)
            return;

        if (Kiosk.IsDebugging)
        {
            if (!LeaveOpenTicket())
            {
                e.Cancel = true;
                return;
            }

            ExitApplication = true;
            return;
        }

        if (!CanCloseProgram || !Prompt.Confirm("¿Cerrar el programa y volver a Windows?") || !LeaveOpenTicket())
        {
            e.Cancel = true;
            return;
        }

        ExitApplication = true;
    }
}

internal static class SecondScreen
{
    public static (double Left, double Top, double Width, double Height)? Find()
    {
        (double Left, double Top, double Width, double Height)? found = null;
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr monitor, IntPtr _, ref RectNative rect, IntPtr _) =>
        {
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (GetMonitorInfo(monitor, ref info) && (info.Flags & 1) == 0)
            {
                var bounds = info.Work;
                found = (bounds.Left, bounds.Top, bounds.Right - bounds.Left, bounds.Bottom - bounds.Top);
            }

            return true;
        }, IntPtr.Zero);
        return found;
    }

    private delegate bool MonitorProc(IntPtr monitor, IntPtr hdc, ref RectNative rect, IntPtr data);

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorProc proc, IntPtr data);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [StructLayout(LayoutKind.Sequential)]
    private struct RectNative
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MonitorInfo
    {
        public int Size;
        public RectNative Monitor;
        public RectNative Work;
        public uint Flags;
    }
}
