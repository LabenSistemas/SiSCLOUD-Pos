using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace SiSCLOUD.Pos.Desktop.Views;

public partial class TicketWindow : Window
{
    public TicketWindow(string text)
    {
        InitializeComponent();
        TicketText.Text = text;
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Print_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new PrintDialog();
        if (dialog.ShowDialog() != true)
            return;
        var paragraph = new Paragraph(new Run(TicketText.Text))
        {
            FontFamily = new FontFamily("Consolas"),
            FontSize = 12,
            Margin = new Thickness(0)
        };
        var document = new FlowDocument(paragraph)
        {
            PageWidth = dialog.PrintableAreaWidth,
            PagePadding = new Thickness(24),
            ColumnWidth = dialog.PrintableAreaWidth
        };
        dialog.PrintDocument(((IDocumentPaginatorSource)document).DocumentPaginator, "SiSCLOUD");
    }
}
