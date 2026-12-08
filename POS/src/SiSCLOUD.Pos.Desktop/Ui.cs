using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using SiSCLOUD.Pos.Domain;

namespace SiSCLOUD.Pos.Desktop;

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        return true;
    }

    protected void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class AsyncCommand : ICommand
{
    private readonly Func<object?, Task> _execute;
    private bool _busy;

    public AsyncCommand(Func<Task> execute) : this(_ => execute())
    {
    }

    public AsyncCommand(Func<object?, Task> execute) => _execute = execute;

    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter) => !_busy;

    public async void Execute(object? parameter)
    {
        if (!CanExecute(parameter))
            return;
        _busy = true;
        CanExecuteChanged?.Invoke(this, EventArgs.Empty);
        try
        {
            await _execute(parameter);
        }
        catch (Exception ex)
        {
            Prompt.Error(ex);
        }
        finally
        {
            _busy = false;
            CanExecuteChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}

public sealed class HexBrushConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        try
        {
            var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(value as string ?? "#1F6F8B")!;
            brush.Freeze();
            return brush;
        }
        catch
        {
            return Brushes.Teal;
        }
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public static class Prompt
{
    public static void Info(string text) =>
        Show(text, "SiSCLOUD", MessageBoxButton.OK, MessageBoxImage.Information);

    public static void Error(Exception ex)
    {
        var message = ex is DomainException ? ex.Message : ex.GetBaseException().Message;
        Show(message, "No se pudo completar", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    public static bool Confirm(string text) =>
        Show(text, "Confirmar", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

    private static MessageBoxResult Show(string text, string title, MessageBoxButton buttons, MessageBoxImage image)
    {
        var owner = Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive)
            ?? Application.Current?.MainWindow;
        if (owner is null || !owner.IsLoaded)
            return MessageBox.Show(text, title, buttons, image);
        return MessageBox.Show(owner, text, title, buttons, image);
    }

    public static string? Text(string title, string label, string value = "")
    {
        var box = Box(title, label, value, false);
        return box.ShowDialog() == true ? box.Value : null;
    }

    public static string? Password(string title, string label)
    {
        var box = new PasswordWindow(title, label);
        return box.ShowDialog() == true ? box.Value : null;
    }

    public static string? Choice(string title, string text, params string[] options)
    {
        var box = new ChoiceWindow(title, text, options);
        return box.ShowDialog() == true ? box.Value : null;
    }

    public static string? Color(string current = "#1F6F8B")
    {
        var box = new ColorWindow(current);
        return box.ShowDialog() == true ? box.Value : null;
    }

    public static decimal? Amount(string title, string label, decimal current = 0)
    {
        var box = Box(title, label, current == 0 ? "" : current.ToString("0.##", Money.Culture), true);
        if (box.ShowDialog() != true)
            return null;
        if (!Money.TryParse(box.Value, out var amount))
            throw new DomainException("El importe no es válido.");
        return amount;
    }

    private static InputWindow Box(string title, string label, string value, bool selectAll) => new(title, label, value, selectAll);

    private sealed class ChoiceWindow : Window
    {
        public string? Value { get; private set; }

        public ChoiceWindow(string title, string text, string[] options)
        {
            Title = title;
            Width = 420;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            Owner = Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive)
                ?? Application.Current?.MainWindow;
            WindowStartupLocation = Owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
            Topmost = true;
            Background = Brush("CreamBrush");
            var root = new StackPanel { Margin = new Thickness(22) };
            root.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 16, Margin = new Thickness(0, 0, 0, 16) });
            var first = true;
            foreach (var option in options)
            {
                var choice = option;
                var button = first ? Primary(choice) : Ghost(choice);
                first = false;
                button.Margin = new Thickness(0, 0, 0, 8);
                button.HorizontalAlignment = HorizontalAlignment.Stretch;
                button.Click += (_, _) =>
                {
                    Value = choice;
                    DialogResult = true;
                };
                root.Children.Add(button);
            }

            var cancel = Ghost("Cancelar");
            cancel.Margin = new Thickness(0, 0, 0, 0);
            cancel.HorizontalAlignment = HorizontalAlignment.Stretch;
            cancel.Click += (_, _) => DialogResult = false;
            root.Children.Add(cancel);
            Content = root;
        }
    }

    private sealed class PasswordWindow : Window
    {
        private readonly PasswordBox _input;
        public string Value => _input.Password;

        public PasswordWindow(string title, string label)
        {
            Title = title;
            Width = 440;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            Owner = Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive)
                ?? Application.Current?.MainWindow;
            WindowStartupLocation = Owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
            Topmost = true;
            Background = Brush("CreamBrush");
            _input = new PasswordBox { Height = 42, Padding = new Thickness(12, 6, 12, 6), FontSize = 16 };
            _input.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    DialogResult = true;
                    e.Handled = true;
                }
            };
            var root = new StackPanel { Margin = new Thickness(22) };
            root.Children.Add(new TextBlock { Text = label, Style = StyleOf("FieldLabel") });
            root.Children.Add(_input);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
            var cancel = Ghost("Cancelar");
            cancel.Click += (_, _) => DialogResult = false;
            var ok = Primary("Salir");
            ok.IsDefault = true;
            ok.Click += (_, _) => DialogResult = true;
            buttons.Children.Add(cancel);
            buttons.Children.Add(ok);
            root.Children.Add(buttons);
            Content = root;
            ContentRendered += (_, _) => _input.Focus();
        }
    }

    private sealed class InputWindow : Window
    {
        private readonly TextBox _input;
        public string Value => _input.Text;

        public InputWindow(string title, string label, string value, bool selectAll)
        {
            Title = title;
            Width = 440;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            Owner = Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive)
                ?? Application.Current?.MainWindow;
            WindowStartupLocation = Owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
            Topmost = true;
            Background = Brush("CreamBrush");
            Content = Form(label, value, selectAll, out _input);
        }

        private UIElement Form(string label, string value, bool selectAll, out TextBox input)
        {
            var root = new StackPanel { Margin = new Thickness(22) };
            root.Children.Add(new TextBlock { Text = label, Style = StyleOf("FieldLabel") });
            input = new TextBox { Text = value, Style = StyleOf("FieldBox") };
            var field = input;
            if (selectAll)
                field.SelectAll();
            root.Children.Add(field);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
            var cancel = Ghost("Cancelar");
            cancel.Click += (_, _) => DialogResult = false;
            var ok = Primary("Aceptar");
            ok.IsDefault = true;
            ok.Click += (_, _) => DialogResult = true;
            buttons.Children.Add(cancel);
            buttons.Children.Add(ok);
            root.Children.Add(buttons);
            ContentRendered += (_, _) => field.Focus();
            return root;
        }
    }

    private sealed class ColorWindow : Window
    {
        private static readonly string[] Palette =
        [
            "#102033", "#1A365D", "#1F6F8B", "#117A65", "#1E8449", "#2F6F5E", "#0E6655", "#145A32",
            "#6C3483", "#4A235A", "#7B241C", "#9F2D2D", "#A04000", "#D35400", "#E07A3D", "#9A7D0A",
            "#1B4F72", "#2471A3", "#148F77", "#196F3D", "#784212", "#6E2C00", "#34495E", "#566573"
        ];

        private readonly Border _preview;
        private readonly TextBox _hex;
        private readonly TextBlock _error;
        private readonly Slider _red;
        private readonly Slider _green;
        private readonly Slider _blue;
        private readonly List<(string Hex, Border Chip)> _chips = [];
        private bool _updating;

        public string Value { get; private set; } = "#1F6F8B";

        public ColorWindow(string current)
        {
            Title = "Color";
            Width = 460;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            Owner = Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive)
                ?? Application.Current?.MainWindow;
            WindowStartupLocation = Owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
            Topmost = true;
            Background = Brush("CreamBrush");

            var root = new StackPanel { Margin = new Thickness(22) };
            root.Children.Add(new TextBlock { Text = "Elegí un color", Style = StyleOf("FieldLabel") });

            var grid = new UniformGrid { Columns = 8, Margin = new Thickness(0, 0, 0, 12) };
            foreach (var hex in Palette)
            {
                var chip = new Border
                {
                    Width = 36,
                    Height = 36,
                    Margin = new Thickness(4),
                    CornerRadius = new CornerRadius(8),
                    Background = Paint(hex),
                    BorderBrush = Brush("LineBrush"),
                    BorderThickness = new Thickness(1),
                    Cursor = Cursors.Hand
                };
                var code = hex;
                chip.MouseLeftButtonUp += (_, _) =>
                {
                    if (TryParse(code, out var color))
                        Apply(color, writeHex: true);
                };
                _chips.Add((hex, chip));
                grid.Children.Add(chip);
            }
            root.Children.Add(grid);

            _preview = new Border
            {
                Height = 44,
                CornerRadius = new CornerRadius(8),
                Margin = new Thickness(0, 0, 12, 0)
            };
            _hex = new TextBox { Text = current, Style = StyleOf("FieldBox"), VerticalAlignment = VerticalAlignment.Center };
            _hex.TextChanged += (_, _) =>
            {
                if (_updating)
                    return;
                if (TryParse(_hex.Text, out var color))
                    Apply(color, writeHex: false);
            };
            var sample = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            sample.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(72) });
            sample.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetColumn(_hex, 1);
            sample.Children.Add(_preview);
            sample.Children.Add(_hex);
            root.Children.Add(sample);

            _red = Channel();
            _green = Channel();
            _blue = Channel();
            root.Children.Add(ChannelRow("Rojo", _red));
            root.Children.Add(ChannelRow("Verde", _green));
            root.Children.Add(ChannelRow("Azul", _blue));
            _red.ValueChanged += (_, _) => OnChannel();
            _green.ValueChanged += (_, _) => OnChannel();
            _blue.ValueChanged += (_, _) => OnChannel();

            _error = new TextBlock { Foreground = Brush("DangerBrush"), Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap };
            root.Children.Add(_error);

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
            var cancel = Ghost("Cancelar");
            cancel.Click += (_, _) => DialogResult = false;
            var ok = Primary("Aceptar");
            ok.IsDefault = true;
            ok.Click += (_, _) =>
            {
                if (!TryParse(_hex.Text, out var color))
                {
                    _error.Text = "Usá un color como #1F6F8B.";
                    return;
                }
                Value = ToHex(color);
                DialogResult = true;
            };
            buttons.Children.Add(cancel);
            buttons.Children.Add(ok);
            root.Children.Add(buttons);
            Content = root;

            if (!TryParse(current, out var initial))
                initial = (Color)ColorConverter.ConvertFromString("#1F6F8B")!;
            Apply(initial, writeHex: true);
        }

        private void OnChannel()
        {
            if (_updating)
                return;
            Apply(System.Windows.Media.Color.FromRgb((byte)_red.Value, (byte)_green.Value, (byte)_blue.Value), writeHex: true);
        }

        private void Apply(Color color, bool writeHex)
        {
            _updating = true;
            try
            {
                var hex = ToHex(color);
                _preview.Background = Paint(hex);
                _red.Value = color.R;
                _green.Value = color.G;
                _blue.Value = color.B;
                if (writeHex)
                    _hex.Text = hex;
                foreach (var (code, chip) in _chips)
                {
                    var on = string.Equals(code, hex, StringComparison.OrdinalIgnoreCase);
                    chip.BorderBrush = on ? Brush("InkBrush") : Brush("LineBrush");
                    chip.BorderThickness = new Thickness(on ? 3 : 1);
                }
                _error.Text = "";
            }
            finally
            {
                _updating = false;
            }
        }

        private static Slider Channel() => new()
        {
            Minimum = 0,
            Maximum = 255,
            TickFrequency = 1,
            IsSnapToTickEnabled = true,
            VerticalAlignment = VerticalAlignment.Center
        };

        private static UIElement ChannelRow(string label, Slider slider)
        {
            var row = new Grid { Margin = new Thickness(0, 4, 0, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
            Grid.SetColumn(slider, 1);
            row.Children.Add(slider);
            return row;
        }

        private static bool TryParse(string text, out Color color)
        {
            color = default;
            var raw = text.Trim();
            if (raw.Length == 4 && raw[0] == '#')
                raw = $"#{raw[1]}{raw[1]}{raw[2]}{raw[2]}{raw[3]}{raw[3]}";
            if (raw.Length != 7 || raw[0] != '#' || !uint.TryParse(raw.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb))
                return false;
            color = System.Windows.Media.Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
            return true;
        }

        private static string ToHex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

        private static SolidColorBrush Paint(string hex)
        {
            var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
            brush.Freeze();
            return brush;
        }
    }

    public static Button Primary(string text) => Button(text, "PrimaryButton");
    public static Button Dark(string text) => Button(text, "DarkButton");
    public static Button Ghost(string text) => Button(text, "GhostButton");
    public static Button Danger(string text) => Button(text, "DangerButton");

    private static Button Button(string text, string style) => new()
    {
        Content = text,
        Style = StyleOf(style),
        Margin = new Thickness(8, 0, 0, 0),
        MinWidth = 120
    };

    public static Style StyleOf(string key) => (Style)Application.Current.FindResource(key);
    public static Brush Brush(string key) => (Brush)Application.Current.FindResource(key);
}

public sealed class WorkstationSettings
{
    public string ConnectionString { get; set; } = "";
    public int TerminalId { get; set; }
}

public static class SettingsStore
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string Folder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SiSCLOUD Point Of Sale");

    private static string FilePath => Path.Combine(Folder, "settings.json");

    public static WorkstationSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath))
                return new WorkstationSettings();
            return JsonSerializer.Deserialize<WorkstationSettings>(File.ReadAllText(FilePath)) ?? new WorkstationSettings();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return new WorkstationSettings();
        }
    }

    public static void Save(WorkstationSettings settings)
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(settings, Json));
    }
}
