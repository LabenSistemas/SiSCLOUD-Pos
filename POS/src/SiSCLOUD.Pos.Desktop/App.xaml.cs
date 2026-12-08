using System.Globalization;
using System.Windows;
using System.Windows.Markup;

namespace SiSCLOUD.Pos.Desktop;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var culture = CultureInfo.GetCultureInfo("es-AR");
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        FrameworkElement.LanguageProperty.OverrideMetadata(
            typeof(FrameworkElement),
            new FrameworkPropertyMetadata(XmlLanguage.GetLanguage("es-AR")));

        DispatcherUnhandledException += (_, args) =>
        {
            Prompt.Error(args.Exception);
            args.Handled = true;
        };

        Kiosk.WatchTextFields();
        Kiosk.Enter();
        Exit += (_, _) => Kiosk.Leave();

        var settings = SettingsStore.Load();
        if (string.IsNullOrWhiteSpace(settings.ConnectionString))
        {
            var connect = new ConnectionWindow(settings);
            if (connect.ShowDialog() != true || connect.Connected is null)
            {
                Shutdown();
                return;
            }
        }

        ComandaProcess.EnsureStarted();

        while (true)
        {
            settings = SettingsStore.Load();
            var login = new LoginWindow(settings);
            MainWindow = login;
            if (login.ShowDialog() != true || login.Session is null || login.Services is null)
            {
                Shutdown();
                return;
            }

            var main = new MainWindow(login.Services, login.Session, settings);
            MainWindow = main;
            main.ShowDialog();
            if (main.ExitApplication)
            {
                Shutdown();
                return;
            }
        }
    }
}
