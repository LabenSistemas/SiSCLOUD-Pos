using System.Windows;
using System.Windows.Controls;
using SiSCLOUD.Pos.Domain;
using SiSCLOUD.Pos.Infrastructure;

namespace SiSCLOUD.Pos.Desktop.Views;

public sealed class CustomerPickWindow : Window
{
    private readonly AppServices _services;
    private readonly TextBox _search = new() { Style = Prompt.StyleOf("FieldBox") };
    private readonly ListBox _list = new() { Margin = new Thickness(0, 12, 0, 12) };
    public int? CustomerId { get; private set; }

    public CustomerPickWindow(AppServices services, int? currentId)
    {
        _services = services;
        Title = "Cliente";
        Width = 520;
        Height = 560;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Prompt.Brush("CreamBrush");
        var root = new DockPanel { Margin = new Thickness(18) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var create = Prompt.Ghost("Nuevo");
        create.Click += async (_, _) => await CreateAsync();
        var cancel = Prompt.Ghost("Cancelar");
        cancel.Click += (_, _) => DialogResult = false;
        var ok = Prompt.Primary("Elegir");
        ok.Click += (_, _) => Choose();
        buttons.Children.Add(create);
        buttons.Children.Add(cancel);
        buttons.Children.Add(ok);
        DockPanel.SetDock(buttons, Dock.Bottom);
        var search = _search;
        search.TextChanged += async (_, _) => await LoadAsync();
        DockPanel.SetDock(search, Dock.Top);
        root.Children.Add(buttons);
        root.Children.Add(search);
        root.Children.Add(_list);
        Content = root;
        Loaded += async (_, _) => await LoadAsync();
        _ = currentId;
    }

    private async Task LoadAsync()
    {
        var rows = await _services.Customers.SearchAsync(_search.Text);
        _list.Items.Clear();
        foreach (var row in rows.Where(r => r.IsActive))
            _list.Items.Add(new Item(row.Id, $"{row.Name}  ·  {row.ConditionName}"));
    }

    private void Choose()
    {
        if (_list.SelectedItem is not Item item)
        {
            Prompt.Info("Elegí un cliente.");
            return;
        }

        CustomerId = item.Id;
        DialogResult = true;
    }

    private async Task CreateAsync()
    {
        var name = Prompt.Text("Nuevo cliente", "Nombre");
        if (string.IsNullOrWhiteSpace(name))
            return;
        var account = Prompt.Confirm("¿Habilitar cuenta corriente?");
        await _services.Customers.SaveAsync(new CustomerEditor(null, name, null, VatCondition.ConsumidorFinal, "", "", "", 1, account, true));
        await LoadAsync();
    }

    private sealed record Item(int Id, string Label)
    {
        public override string ToString() => Label;
    }
}
