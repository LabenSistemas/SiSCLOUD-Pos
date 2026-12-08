using System.Windows;
using System.Windows.Controls;
using Microsoft.Data.SqlClient;
using SiSCLOUD.Pos.Infrastructure;

namespace SiSCLOUD.Pos.Desktop;

public partial class ConnectionWindow : Window
{
    public AppServices? Connected { get; private set; }
    public WorkstationSettings SavedSettings { get; private set; }

    public ConnectionWindow(WorkstationSettings settings)
    {
        InitializeComponent();
        Kiosk.Apply(this);
        SavedSettings = settings;
        if (!string.IsNullOrWhiteSpace(settings.ConnectionString))
            Read(settings.ConnectionString);
        AuthChanged(this, new RoutedEventArgs());
    }

    private void Read(string connectionString)
    {
        var builder = new SqlConnectionStringBuilder(connectionString);
        ServerBox.Text = builder.DataSource;
        DatabaseBox.Text = builder.InitialCatalog;
        WindowsAuthBox.IsChecked = builder.IntegratedSecurity;
        UserBox.Text = builder.UserID;
        TrustBox.IsChecked = builder.TrustServerCertificate;
    }

    private void AuthChanged(object sender, RoutedEventArgs e)
    {
        if (UserBox is null || PasswordBox is null)
            return;

        var sql = WindowsAuthBox.IsChecked != true;
        UserBox.IsEnabled = sql;
        PasswordBox.IsEnabled = sql;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            IsEnabled = false;
            StatusText.Text = "Creando la base y cargando los datos de muestra…";
            var builder = new SqlConnectionStringBuilder
            {
                DataSource = ServerBox.Text.Trim(),
                InitialCatalog = string.IsNullOrWhiteSpace(DatabaseBox.Text) ? "SiSCLOUD_AllInOne" : DatabaseBox.Text.Trim(),
                IntegratedSecurity = WindowsAuthBox.IsChecked == true,
                TrustServerCertificate = TrustBox.IsChecked == true,
                Encrypt = true,
                ConnectTimeout = 8,
                MultipleActiveResultSets = true
            };
            if (builder.IntegratedSecurity == false)
            {
                builder.UserID = UserBox.Text.Trim();
                builder.Password = PasswordBox.Password;
            }

            if (string.IsNullOrWhiteSpace(builder.DataSource))
                throw new InvalidOperationException("Escribí el nombre del servidor.");

            var settings = new WorkstationSettings { ConnectionString = builder.ConnectionString, TerminalId = SavedSettings.TerminalId };
            var services = AppServices.Create(settings.ConnectionString);
            await services.InitializeAsync();
            SettingsStore.Save(settings);
            SavedSettings = settings;
            Connected = services;
            DialogResult = true;
        }
        catch (Exception ex)
        {
            StatusText.Text = "";
            Prompt.Error(ex);
        }
        finally
        {
            IsEnabled = true;
        }
    }
}
