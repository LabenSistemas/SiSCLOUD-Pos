using System.Windows;
using SiSCLOUD.Pos.Infrastructure;

namespace SiSCLOUD.Pos.Desktop.Views;

public partial class FamiliesWindow : Window
{
    private readonly AppServices _services;

    public FamiliesWindow(AppServices services)
    {
        InitializeComponent();
        _services = services;
        Loaded += async (_, _) => await ReloadAsync();
    }

    private async Task ReloadAsync()
    {
        var rows = await _services.Catalog.FamiliesAsync();
        Grid.ItemsSource = rows.Select(f => new FamilyLine(f.Id, f.Name, f.Color, f.SortOrder, f.IsActive, f.Products, f.IsActive ? "Sí" : "No")).ToList();
    }

    private FamilyLine? Selected => Grid.SelectedItem as FamilyLine;

    private async void Edit_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not FamilyLine family)
        {
            Prompt.Info("Elegí una familia.");
            return;
        }

        var name = Prompt.Text("Editar familia", "Nombre", family.Name);
        if (string.IsNullOrWhiteSpace(name))
            return;
        var color = Prompt.Color(family.Color);
        if (color is null)
            return;
        try
        {
            await _services.Catalog.SaveFamilyAsync(new FamilyEditor(family.Id, name, color, family.SortOrder, family.IsActive));
            await ReloadAsync();
        }
        catch (Exception ex)
        {
            Prompt.Error(ex);
        }
    }

    private async void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not FamilyLine family)
        {
            Prompt.Info("Elegí una familia.");
            return;
        }

        if (!Prompt.Confirm($"¿Borrar la familia {family.Name}?"))
            return;
        try
        {
            await _services.Catalog.DeleteFamilyAsync(family.Id);
            await ReloadAsync();
        }
        catch (Exception ex)
        {
            Prompt.Error(ex);
        }
    }

    private sealed record FamilyLine(int Id, string Name, string Color, int SortOrder, bool IsActive, int Products, string Active);
}
