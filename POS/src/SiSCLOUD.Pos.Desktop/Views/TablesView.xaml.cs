using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SiSCLOUD.Pos.Domain;
using SiSCLOUD.Pos.Infrastructure;

namespace SiSCLOUD.Pos.Desktop.Views;

public partial class TablesView : UserControl
{
    private readonly MainWindow _shell;
    private readonly AppServices _services;
    private List<TableRow> _tables = [];
    private List<ZoneRow> _zones = [];
    private int _zoneId;
    private bool _editing;
    private Button? _drag;
    private Point _start;
    private bool _moved;

    public TablesView(MainWindow shell, AppServices services)
    {
        InitializeComponent();
        _shell = shell;
        _services = services;
        Loaded += async (_, _) => await ReloadAsync();
    }

    private async Task ReloadAsync()
    {
        _zones = (await _services.Tables.ZonesAsync()).ToList();
        _tables = (await _services.Tables.TablesAsync()).ToList();
        if (_zoneId == 0)
            _zoneId = _zones.FirstOrDefault()?.Id ?? 0;
        ZoneButtons.Children.Clear();
        foreach (var zone in _zones)
        {
            var button = new Button
            {
                Content = zone.Name,
                Margin = new Thickness(0, 0, 0, 8),
                Style = zone.Id == _zoneId ? Prompt.StyleOf("DarkButton") : Prompt.StyleOf("GhostButton"),
                Tag = zone.Id
            };
            button.Click += (_, _) =>
            {
                _zoneId = zone.Id;
                _ = ReloadAsync();
            };
            ZoneButtons.Children.Add(button);
        }

        Draw();
    }

    private void Draw()
    {
        Floor.Children.Clear();
        foreach (var table in _tables.Where(t => t.ZoneId == _zoneId))
        {
            var button = new Button
            {
                Width = table.IsLarge ? 130 : 104,
                Height = table.IsLarge ? 110 : string.IsNullOrWhiteSpace(table.OpenedBy) ? 78 : 96,
                Content = TableContent(table),
                Background = Brush(table.State),
                Foreground = Brushes.White,
                FontWeight = FontWeights.SemiBold,
                Tag = table,
                Style = Prompt.StyleOf("TileButton")
            };
            Canvas.SetLeft(button, table.X);
            Canvas.SetTop(button, table.Y);
            button.PreviewMouseLeftButtonDown += Down;
            button.PreviewMouseMove += Move;
            button.PreviewMouseLeftButtonUp += Up;
            Floor.Children.Add(button);
        }
    }

    private static SolidColorBrush Brush(TableState state) => state switch
    {
        TableState.Ocupada => new SolidColorBrush((Color)ColorConverter.ConvertFromString("#E07A3D")),
        TableState.PidioCuenta => new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1F6F8B")),
        _ => new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2F6F5E"))
    };

    private void Down(object sender, MouseButtonEventArgs e)
    {
        _drag = (Button)sender;
        _start = e.GetPosition(Floor);
        _moved = false;
        _drag.CaptureMouse();
    }

    private void Move(object sender, MouseEventArgs e)
    {
        if (_drag is null || e.LeftButton != MouseButtonState.Pressed || !_editing)
            return;
        var point = e.GetPosition(Floor);
        if (Math.Abs(point.X - _start.X) + Math.Abs(point.Y - _start.Y) > 4)
            _moved = true;
        Canvas.SetLeft(_drag, Math.Max(0, point.X - _drag.ActualWidth / 2));
        Canvas.SetTop(_drag, Math.Max(0, point.Y - _drag.ActualHeight / 2));
    }

    private async void Up(object sender, MouseButtonEventArgs e)
    {
        if (_drag is null)
            return;
        _drag.ReleaseMouseCapture();
        var table = (TableRow)_drag.Tag;
        if (_editing && _moved)
        {
            var updated = _tables.Select(t => t.Id == table.Id
                ? t with { X = Canvas.GetLeft(_drag), Y = Canvas.GetTop(_drag) }
                : t).ToList();
            _tables = updated;
            await _services.Tables.SaveLayoutAsync(updated);
        }
        else if (_editing)
        {
            await EditFreeTableAsync(table);
        }
        else
        {
            try
            {
                await _shell.OpenTableAsync(table.Id);
            }
            catch (Exception ex)
            {
                Prompt.Error(ex);
            }
        }

        _drag = null;
    }

    private async void Counter_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await _shell.ShowCounterAsync();
        }
        catch (Exception ex)
        {
            Prompt.Error(ex);
        }
    }

    private void Edit_Click(object sender, RoutedEventArgs e)
    {
        _editing = !_editing;
        EditButton.Content = _editing ? "Terminar edición" : "Editar mapa";
        AddButton.Visibility = _editing ? Visibility.Visible : Visibility.Collapsed;
        ZoneButton.Visibility = _editing ? Visibility.Visible : Visibility.Collapsed;
        RemoveZoneButton.Visibility = _editing ? Visibility.Visible : Visibility.Collapsed;
        HelpText.Text = _editing
            ? "Tocá una mesa libre para cambiarle el nombre o quitarla. Quitar zona borra todas sus mesas, solo si todas están libres."
            : "Libre en verde, ocupada en cobre, pidió la cuenta en azul. Tocá una mesa para cargarle el pedido.";
    }

    private async void Add_Click(object sender, RoutedEventArgs e)
    {
        while (true)
        {
            var name = Prompt.Text("Nueva mesa", "Nombre");
            if (string.IsNullOrWhiteSpace(name))
                return;
            try
            {
                await _services.Tables.AddTableAsync(_zoneId, name);
                await ReloadAsync();
                return;
            }
            catch (Exception ex)
            {
                Prompt.Error(ex);
            }
        }
    }

    private async void Zone_Click(object sender, RoutedEventArgs e)
    {
        var name = Prompt.Text("Nueva zona", "Nombre", "Barra");
        if (string.IsNullOrWhiteSpace(name))
            return;
        try
        {
            _zoneId = await _services.Tables.AddZoneAsync(name);
            await ReloadAsync();
        }
        catch (Exception ex)
        {
            Prompt.Error(ex);
        }
    }

    private async Task EditFreeTableAsync(TableRow table)
    {
        if (table.State != TableState.Libre)
        {
            Prompt.Info("Solo se puede cambiar o quitar una mesa libre.");
            return;
        }

        var label = TableLabel(table);
        var choice = Prompt.Choice(label, "Elegí qué hacer con esta mesa.", "Cambiar nombre", "Eliminar");
        if (choice == "Cambiar nombre")
            await RenameTableAsync(table);
        else if (choice == "Eliminar")
            await RemoveTableAsync(table);
    }

    private async Task RenameTableAsync(TableRow table)
    {
        var name = Prompt.Text("Cambiar nombre", "Nombre", table.Name);
        if (name is null)
            return;

        try
        {
            await _services.Tables.RenameTableAsync(table.Id, name);
            await ReloadAsync();
        }
        catch (Exception ex)
        {
            Prompt.Error(ex);
        }
    }

    private async Task RemoveTableAsync(TableRow table)
    {
        var label = TableLabel(table);
        if (!Prompt.Confirm($"¿Quitar {label}?"))
            return;

        try
        {
            await _services.Tables.DeleteTableAsync(table.Id);
            await ReloadAsync();
        }
        catch (Exception ex)
        {
            Prompt.Error(ex);
        }
    }

    private static string TableLabel(TableRow table) =>
        string.IsNullOrWhiteSpace(table.Name) ? $"Mesa {table.Number}" : table.Name.Trim();

    private static object TableContent(TableRow table)
    {
        var name = new TextBlock
        {
            Text = TableLabel(table),
            FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap
        };
        if (table.State == TableState.Libre || string.IsNullOrWhiteSpace(table.OpenedBy))
            return name;

        var panel = new StackPanel();
        panel.Children.Add(name);
        panel.Children.Add(new TextBlock
        {
            Text = table.OpenedBy,
            FontSize = 12,
            Margin = new Thickness(0, 2, 0, 0),
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        return panel;
    }

    private async void RemoveZone_Click(object sender, RoutedEventArgs e)
    {
        var zone = _zones.FirstOrDefault(z => z.Id == _zoneId);
        if (zone is null)
            return;

        var tables = _tables.Where(t => t.ZoneId == zone.Id).ToList();
        if (tables.Any(t => t.State != TableState.Libre))
        {
            Prompt.Info("Para borrar la zona, todas las mesas tienen que estar libres.");
            return;
        }

        var detail = tables.Count == 0 ? "" : $" Se borran también las {tables.Count} mesas.";
        if (!Prompt.Confirm($"¿Quitar la zona {zone.Name}?{detail}"))
            return;

        try
        {
            await _services.Tables.DeleteZoneAsync(zone.Id);
            _zoneId = 0;
            await ReloadAsync();
        }
        catch (Exception ex)
        {
            Prompt.Error(ex);
        }
    }
}
