using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Input;
using SiSCLOUD.Pos.Domain;
using SiSCLOUD.Pos.Infrastructure;

namespace SiSCLOUD.Pos.Desktop;

public partial class LoginWindow : Window
{
    private WorkstationSettings _settings;
    private bool _signedIn;
    private bool _exitApp;
    public Session? Session { get; private set; }
    public AppServices? Services { get; private set; }

    public LoginWindow(WorkstationSettings settings)
    {
        InitializeComponent();
        Kiosk.Apply(this);
        _settings = settings;
        UpdateAdminButtons();
        PasswordBox.Focus();
    }

    private bool IsAdminName => UserBox.Text.Trim().Equals("admin", StringComparison.OrdinalIgnoreCase);

    private void User_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => UpdateAdminButtons();

    private void UpdateAdminButtons()
    {
        var visibility = IsAdminName ? Visibility.Visible : Visibility.Collapsed;
        if (ExitButton is not null)
            ExitButton.Visibility = visibility;
        if (SqlButton is not null)
            SqlButton.Visibility = visibility;
        if (FirewallButton is not null)
            FirewallButton.Visibility = visibility;
    }

    private void Password_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
            Enter_Click(sender, e);
    }

    private async void Enter_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            IsEnabled = false;
            Services = AppServices.Create(_settings.ConnectionString);
            await Services.InitializeAsync();
            Session = await Services.Auth.LoginAsync(UserBox.Text, PasswordBox.Password, _settings.TerminalId == 0 ? null : _settings.TerminalId);
            _settings.TerminalId = Session.TerminalId;
            SettingsStore.Save(_settings);
            _signedIn = true;
            DialogResult = true;
        }
        catch (Exception ex)
        {
            Prompt.Error(ex);
        }
        finally
        {
            IsEnabled = true;
        }
    }

    private async void Sql_Click(object sender, RoutedEventArgs e)
    {
        if (!await ConfirmAdminAsync())
            return;
        var dialog = new ConnectionWindow(_settings) { Owner = this };
        if (dialog.ShowDialog() == true)
            _settings = dialog.SavedSettings;
    }

    private async void Firewall_Click(object sender, RoutedEventArgs e)
    {
        if (!await ConfirmAdminAsync())
            return;

        var script = "netsh advfirewall firewall delete rule name='SiSCLOUD Comanda'; " +
                     $"netsh advfirewall firewall add rule name='SiSCLOUD Comanda' dir=in action=allow protocol=TCP localport={ComandaHost.Port}; " +
                     "exit $LASTEXITCODE";
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        try
        {
            var process = Process.Start(new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = "-NoProfile -ExecutionPolicy Bypass -EncodedCommand " + encoded,
                Verb = "runas",
                UseShellExecute = true
            });
            if (process is null)
                throw new DomainException("No se pudo abrir PowerShell como administrador.");
            await process.WaitForExitAsync();
            if (process.ExitCode != 0)
                throw new DomainException("Windows no aplicó la regla del puerto.");
            Prompt.Info("El puerto de la comanda quedó abierto en esta PC.");
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            Prompt.Info("Se canceló el permiso de Windows.");
        }
        catch (Exception ex)
        {
            Prompt.Error(ex);
        }
    }

    private void Keyboard_Click(object sender, RoutedEventArgs e) => Kiosk.ShowKeyboard(this);

    private async void Exit_Click(object sender, RoutedEventArgs e)
    {
        if (!await ConfirmAdminAsync())
            return;
        if (!Prompt.Confirm("¿Cerrar el programa y volver a Windows?"))
            return;

        _exitApp = true;
        Kiosk.RestartExplorer();
        DialogResult = false;
    }

    private async Task<bool> ConfirmAdminAsync()
    {
        if (!IsAdminName)
            return false;

        try
        {
            IsEnabled = false;
            var services = AppServices.Create(_settings.ConnectionString);
            await services.InitializeAsync();
            var session = await services.Auth.LoginAsync(UserBox.Text, PasswordBox.Password, _settings.TerminalId == 0 ? null : _settings.TerminalId);
            return session.Username.Equals("admin", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex)
        {
            Prompt.Error(ex);
            return false;
        }
        finally
        {
            IsEnabled = true;
        }
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (Kiosk.IsDebugging || _signedIn || _exitApp)
            return;
        e.Cancel = true;
    }
}
