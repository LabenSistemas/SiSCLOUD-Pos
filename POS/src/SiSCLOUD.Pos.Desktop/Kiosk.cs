using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;

namespace SiSCLOUD.Pos.Desktop;

internal static class Kiosk
{
    private const int WhKeyboardLl = 13;
    private const int WmKeyDown = 0x0100;
    private const int WmSysKeyDown = 0x0104;
    private const int WmKeyUp = 0x0101;
    private const int WmSysKeyUp = 0x0105;
    private const int SwHide = 0;
    private const int SwShow = 5;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpShowWindow = 0x0040;
    private static readonly IntPtr HwndTopMost = new(-1);
    private const uint MonitorDefaultToNearest = 2;

    private static readonly HookProc Proc = OnKey;
    private static IntPtr _hook;
    private static bool _active;

    public static bool AllowSystemClose { get; set; }

    public static bool IsDebugging => Debugger.IsAttached;

    public static void Enter()
    {
        if (IsDebugging || _active)
            return;
        _active = true;
        SetTaskbar(false);
        _hook = SetWindowsHookEx(WhKeyboardLl, Proc, GetModuleHandle(null), 0);
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Leave();
    }

    public static void Leave()
    {
        if (!_active)
            return;
        _active = false;
        AllowSystemClose = false;
        if (_hook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }

        SetTaskbar(true);
    }

    public static void RestartExplorer()
    {
        if (IsDebugging)
            return;

        if (_hook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }

        foreach (var process in Process.GetProcessesByName("explorer"))
        {
            try
            {
                process.Kill();
                process.WaitForExit(4000);
            }
            catch (Exception)
            {
                // El shell puede estar cerrándose solo.
            }
        }

        var until = Environment.TickCount64 + 1500;
        while (Environment.TickCount64 < until && Process.GetProcessesByName("explorer").Length == 0)
            Thread.Sleep(100);

        if (Process.GetProcessesByName("explorer").Length == 0)
            Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true });
    }

    public static void Apply(Window window)
    {
        if (IsDebugging)
        {
            window.WindowStyle = WindowStyle.SingleBorderWindow;
            window.ResizeMode = ResizeMode.CanResize;
            window.WindowState = WindowState.Normal;
            window.ShowInTaskbar = true;
            window.Topmost = false;
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            if (window is MainWindow)
            {
                window.Width = 1280;
                window.Height = 800;
            }
            else if (window is ConnectionWindow)
            {
                window.Width = 640;
                window.Height = 760;
            }
            else
            {
                window.Width = 480;
                window.Height = 680;
            }

            return;
        }

        window.WindowStyle = WindowStyle.None;
        window.ResizeMode = ResizeMode.NoResize;
        window.WindowState = WindowState.Maximized;
        window.ShowInTaskbar = false;
        window.Topmost = true;
        window.SourceInitialized += (_, _) => Fit(window);
    }

    public static void WatchTextFields()
    {
        EventManager.RegisterClassHandler(typeof(TextBox), UIElement.GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(OnTextField));
        EventManager.RegisterClassHandler(typeof(PasswordBox), UIElement.GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(OnTextField));
        EventManager.RegisterClassHandler(typeof(TextBox), UIElement.PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler(OnTextField));
        EventManager.RegisterClassHandler(typeof(PasswordBox), UIElement.PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler(OnTextField));
        EventManager.RegisterClassHandler(typeof(Window), Keyboard.PreviewKeyDownEvent, new KeyEventHandler(OnWindowKey), true);
    }

    private static void OnWindowKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.F7 || sender is not Window window)
            return;
        e.Handled = true;
        ShowKeyboard(window, windows: true);
    }

    public static void ShowKeyboard(Window window, IInputElement? target = null, bool windows = false)
    {
        target ??= Keyboard.FocusedElement;
        if (!windows && target is TextBox box && NumericInput.GetIsNumeric(box))
        {
            NumericPad.ShowFor(window, box);
            return;
        }

        ShowWindowsKeyboard(window);
    }

    private static void ShowWindowsKeyboard(Window window)
    {
        NumericPad.Hide();
        for (var current = window; current != null; current = current.Owner)
            current.Topmost = false;
        try
        {
            var hwnd = FindOsk();
            if (hwnd == IntPtr.Zero)
            {
                Process.Start(new ProcessStartInfo(OskPath()) { UseShellExecute = true });
                var until = Environment.TickCount64 + 2000;
                while (hwnd == IntPtr.Zero && Environment.TickCount64 < until)
                {
                    Thread.Sleep(40);
                    hwnd = FindOsk();
                }
            }

            if (hwnd == IntPtr.Zero)
                throw new InvalidOperationException("No se pudo abrir el teclado de Windows.");

            ShowWindow(hwnd, SwShow);
            SetWindowPos(hwnd, HwndTopMost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpShowWindow);
            SetForegroundWindow(hwnd);
        }
        catch (Exception ex)
        {
            Prompt.Error(ex);
        }
    }

    private static string OskPath()
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (!Environment.Is64BitProcess && Environment.Is64BitOperatingSystem)
            return Path.Combine(windows, "Sysnative", "osk.exe");
        return Path.Combine(windows, "System32", "osk.exe");
    }

    private static IntPtr FindOsk()
    {
        var found = IntPtr.Zero;
        EnumWindows((hwnd, _) =>
        {
            var name = new StringBuilder(64);
            if (GetClassName(hwnd, name, name.Capacity) > 0 && name.ToString() == "OSKMainClass")
            {
                found = hwnd;
                return false;
            }

            return true;
        }, IntPtr.Zero);
        return found;
    }

    private static bool HasPhysicalKeyboard()
    {
        try
        {
            return new Windows.Devices.Input.KeyboardCapabilities().KeyboardPresent > 0;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static void OnTextField(object sender, RoutedEventArgs e)
    {
        if (HasPhysicalKeyboard())
            return;
        if (sender is TextBox { IsReadOnly: true } or TextBox { IsEnabled: false } or PasswordBox { IsEnabled: false })
            return;
        if (sender is not DependencyObject field)
            return;
        var window = Window.GetWindow(field);
        if (window is null)
            return;
        ShowKeyboard(window, sender as IInputElement);
    }

    private static void Fit(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        var monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info))
            return;

        var source = PresentationSource.FromVisual(window);
        if (source?.CompositionTarget is null)
            return;

        var toDip = source.CompositionTarget.TransformFromDevice;
        var origin = toDip.Transform(new Point(info.Monitor.Left, info.Monitor.Top));
        var corner = toDip.Transform(new Point(info.Monitor.Right, info.Monitor.Bottom));
        window.WindowState = WindowState.Normal;
        window.Left = origin.X;
        window.Top = origin.Y;
        window.Width = Math.Max(1, corner.X - origin.X);
        window.Height = Math.Max(1, corner.Y - origin.Y);
    }

    private static void SetTaskbar(bool visible)
    {
        var command = visible ? SwShow : SwHide;
        Show(FindWindow("Shell_TrayWnd", null), command);
        Show(FindWindow("Shell_SecondaryTrayWnd", null), command);
    }

    private static void Show(IntPtr hwnd, int command)
    {
        if (hwnd != IntPtr.Zero)
            ShowWindow(hwnd, command);
    }

    private static IntPtr OnKey(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0)
        {
            var message = (int)wParam;
            var key = Marshal.PtrToStructure<KbdLlHook>(lParam).VkCode;
            var down = message is WmKeyDown or WmSysKeyDown;
            var up = message is WmKeyUp or WmSysKeyUp;
            if ((down || up) && key is 0x5B or 0x5C)
                return 1;
            if (down && IsEscapeCombo(key))
                return 1;
        }

        return CallNextHookEx(_hook, code, wParam, lParam);
    }

    private static bool IsEscapeCombo(uint key)
    {
        var alt = Down(0x12);
        var ctrl = Down(0x11);
        if (key == 0x09 && alt)
            return true;
        if (key == 0x1B && (alt || ctrl))
            return true;
        if (key == 0x73 && alt && !AllowSystemClose)
            return true;
        return false;
    }

    private static bool Down(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;

    private delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);
    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct KbdLlHook
    {
        public uint VkCode;
        public uint ScanCode;
        public uint Flags;
        public uint Time;
        public nuint Extra;
    }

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

    [DllImport("user32.dll")]
    private static extern IntPtr SetWindowsHookEx(int idHook, HookProc proc, IntPtr module, uint threadId);

    [DllImport("user32.dll")]
    private static extern bool UnhookWindowsHookEx(IntPtr hook);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? module);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string className, string? windowName);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hwnd, int command);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc proc, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int count);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
}
