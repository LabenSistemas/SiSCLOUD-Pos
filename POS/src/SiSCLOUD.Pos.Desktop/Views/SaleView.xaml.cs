using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using SiSCLOUD.Pos.Desktop.ViewModels;

namespace SiSCLOUD.Pos.Desktop.Views;

public partial class SaleView : UserControl
{
    private Window? _window;
    private DispatcherTimer? _idle;

    public SaleView()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            FocusSearch();
            HookIdle();
            RestartIdle();
        };
        Unloaded += (_, _) => UnhookIdle();
    }

    public void FocusSearch() => SearchBox.Focus();

    private void HookIdle()
    {
        if (_window != null)
            return;
        _window = Window.GetWindow(this);
        if (_window is null)
            return;

        _idle = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _idle.Tick += (_, _) =>
        {
            _idle.Stop();
            if (!IsVisible || _window is not { IsActive: true })
                return;
            FocusSearch();
        };
        _window.PreviewMouseMove += OnMouseActivity;
        _window.PreviewMouseDown += OnMouseActivity;
        _window.PreviewMouseWheel += OnMouseActivity;
        _window.PreviewTouchDown += OnMouseActivity;
        _window.Activated += OnWindowActivated;
    }

    private void UnhookIdle()
    {
        if (_window is null)
            return;
        _window.PreviewMouseMove -= OnMouseActivity;
        _window.PreviewMouseDown -= OnMouseActivity;
        _window.PreviewMouseWheel -= OnMouseActivity;
        _window.PreviewTouchDown -= OnMouseActivity;
        _window.Activated -= OnWindowActivated;
        _idle?.Stop();
        _idle = null;
        _window = null;
    }

    private void OnWindowActivated(object? sender, EventArgs e)
    {
        if (IsVisible)
            RestartIdle();
    }

    private void OnMouseActivity(object? sender, InputEventArgs e)
    {
        if (IsVisible)
            RestartIdle();
    }

    private void RestartIdle()
    {
        if (_idle is null)
            return;
        _idle.Stop();
        _idle.Start();
    }

    private async void SearchBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || DataContext is not SaleViewModel sale)
            return;
        e.Handled = true;
        try
        {
            await sale.SearchEnterAsync();
        }
        catch (Exception ex)
        {
            Prompt.Error(ex);
        }

        FocusSearch();
    }
}
