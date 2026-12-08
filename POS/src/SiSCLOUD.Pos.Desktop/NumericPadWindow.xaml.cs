using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;

namespace SiSCLOUD.Pos.Desktop;

public partial class NumericPadWindow : Window
{
    private const int GwlExStyle = -20;
    private const int WsExNoActivate = 0x08000000;
    private TextBox? _target;
    private bool _arming;

    public NumericPadWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            var style = GetWindowLong(hwnd, GwlExStyle);
            SetWindowLong(hwnd, GwlExStyle, style | WsExNoActivate);
        };
    }

    public void Attach(Window owner, TextBox box)
    {
        if (!ReferenceEquals(Owner, owner))
        {
            Owner = owner;
            owner.Closed += (_, _) => Hide();
        }

        if (!ReferenceEquals(_target, box))
        {
            if (_target != null)
                _target.LostKeyboardFocus -= TargetLost;
            _target = box;
            box.LostKeyboardFocus += TargetLost;
        }

        _arming = true;
        if (!IsVisible)
            Show();
        Dispatcher.BeginInvoke(() =>
        {
            _target?.Focus();
            _arming = false;
            Place();
        });
    }

    public void Detach()
    {
        if (_target != null)
            _target.LostKeyboardFocus -= TargetLost;
        _target = null;
    }

    private void TargetLost(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (_arming)
            return;
        Dispatcher.BeginInvoke(() =>
        {
            if (_arming || !IsVisible || _target is null)
                return;
            if (_target.IsKeyboardFocused || IsMouseOver)
            {
                if (!_target.IsKeyboardFocused)
                    _target.Focus();
                return;
            }

            if (Keyboard.FocusedElement is TextBox next && NumericInput.GetIsNumeric(next) && Owner != null)
            {
                Attach(Owner, next);
                return;
            }

            Detach();
            Hide();
        });
    }

    private void Place()
    {
        if (Owner is null)
            return;
        UpdateLayout();
        var width = ActualWidth > 0 ? ActualWidth : 270;
        var height = ActualHeight > 0 ? ActualHeight : 320;
        Left = Owner.Left + Math.Max(0, Owner.ActualWidth - width - 28);
        Top = Owner.Top + Math.Max(0, Owner.ActualHeight - height - 48);
    }

    private void Key_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || _target is null)
            return;
        Insert(_target, button.Content?.ToString() ?? "");
        _target.Focus();
    }

    private void Back_Click(object sender, RoutedEventArgs e)
    {
        if (_target is null)
            return;
        var box = _target;
        var start = box.SelectionStart;
        var length = box.SelectionLength;
        if (length == 0)
        {
            if (start == 0)
                return;
            start--;
            length = 1;
        }

        box.Text = box.Text.Remove(start, length);
        box.SelectionStart = start;
        box.Focus();
    }

    private void Done_Click(object sender, RoutedEventArgs e)
    {
        Detach();
        Hide();
    }

    private static void Insert(TextBox box, string digit)
    {
        if (digit.Length != 1 || !char.IsDigit(digit[0]))
            return;
        var start = box.SelectionStart;
        var text = box.Text.Remove(start, box.SelectionLength).Insert(start, digit);
        if (text.Length > 9)
            return;
        box.Text = text;
        box.SelectionStart = start + 1;
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLong")]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
}

internal static class NumericPad
{
    private static NumericPadWindow? _window;

    public static void ShowFor(Window owner, TextBox box)
    {
        _window ??= new NumericPadWindow();
        _window.Attach(owner, box);
    }

    public static void Hide()
    {
        if (_window is null || !_window.IsVisible)
            return;
        _window.Detach();
        _window.Hide();
    }
}
