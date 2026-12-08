using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QRCoder;
using SiSCLOUD.Pos.Domain;

namespace SiSCLOUD.Pos.Desktop;

public static class ComandaQr
{
    public static void Show(Window owner)
    {
        var url = Url();
        if (url is null)
        {
            Prompt.Info("No encuentro una red local. Conectá la caja al Wi-Fi del local.");
            return;
        }

        var window = new Window
        {
            Title = "Comanda",
            Width = 420,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = owner,
            Topmost = true,
            Background = Prompt.Brush("CreamBrush"),
            Content = Form(url)
        };
        window.ShowDialog();
    }

    private static UIElement Form(string url)
    {
        var root = new StackPanel { Margin = new Thickness(22) };
        root.Children.Add(new TextBlock
        {
            Text = "Escaneá el código con el celular, en el mismo Wi-Fi.",
            TextWrapping = TextWrapping.Wrap,
            FontSize = 16
        });
        root.Children.Add(new Image
        {
            Source = Code(url),
            Width = 260,
            Height = 260,
            Margin = new Thickness(0, 16, 0, 8),
            HorizontalAlignment = HorizontalAlignment.Center
        });
        root.Children.Add(new TextBlock
        {
            Text = url,
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 8)
        });
        root.Children.Add(new TextBlock
        {
            Text = "La página de comandas tiene que estar iniciada en esta PC.",
            TextWrapping = TextWrapping.Wrap,
            Foreground = Prompt.Brush("MutedBrush"),
            FontSize = 13,
            Margin = new Thickness(0, 0, 0, 16)
        });
        var close = Prompt.Primary("Cerrar");
        close.HorizontalAlignment = HorizontalAlignment.Right;
        close.Click += (sender, _) => Window.GetWindow((DependencyObject)sender).Close();
        root.Children.Add(close);
        return root;
    }

    public static string? Url()
    {
        var address = LanAddress();
        return address is null ? null : $"http://{address}:{ComandaHost.Port}";
    }

    private static ImageSource Code(string url)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(url, QRCodeGenerator.ECCLevel.Q);
        var png = new PngByteQRCode(data).GetGraphic(10);
        using var stream = new MemoryStream(png);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }

    private static IPAddress? LanAddress()
    {
        var found = new List<(IPAddress Address, bool Gateway, int Rank)>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                continue;
            if (IsVirtual(nic))
                continue;

            var gateway = nic.GetIPProperties().GatewayAddresses.Any(item =>
                item.Address.AddressFamily == AddressFamily.InterNetwork && !item.Address.Equals(IPAddress.Any));
            foreach (var unicast in nic.GetIPProperties().UnicastAddresses)
            {
                var address = unicast.Address;
                if (address.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(address))
                    continue;
                var bytes = address.GetAddressBytes();
                if (bytes[0] == 169 && bytes[1] == 254)
                    continue;
                found.Add((address, gateway, Rank(bytes)));
            }
        }

        return found
            .OrderByDescending(item => item.Gateway)
            .ThenBy(item => item.Rank)
            .Select(item => item.Address)
            .FirstOrDefault();
    }

    private static bool IsVirtual(NetworkInterface nic)
    {
        var text = nic.Name + " " + nic.Description;
        return text.Contains("vEthernet", StringComparison.OrdinalIgnoreCase)
            || text.Contains("Hyper-V", StringComparison.OrdinalIgnoreCase)
            || text.Contains("WSL", StringComparison.OrdinalIgnoreCase)
            || text.Contains("Virtual", StringComparison.OrdinalIgnoreCase)
            || text.Contains("VMware", StringComparison.OrdinalIgnoreCase)
            || text.Contains("Loopback", StringComparison.OrdinalIgnoreCase);
    }

    private static int Rank(byte[] bytes)
    {
        if (bytes[0] == 192 && bytes[1] == 168)
            return 0;
        if (bytes[0] == 10)
            return 1;
        if (bytes[0] == 172 && bytes[1] is >= 16 and <= 31)
            return 2;
        return 3;
    }
}
