using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace SiSCLOUD.Pos.Desktop;

public static class NumericInput
{
    public static readonly DependencyProperty IsNumericProperty = DependencyProperty.RegisterAttached(
        "IsNumeric",
        typeof(bool),
        typeof(NumericInput),
        new PropertyMetadata(false, OnChanged));

    public static void SetIsNumeric(DependencyObject element, bool value) => element.SetValue(IsNumericProperty, value);

    public static bool GetIsNumeric(DependencyObject element) => (bool)element.GetValue(IsNumericProperty);

    private static void OnChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is not TextBox box || e.NewValue is not true)
            return;

        box.PreviewTextInput += (_, args) => args.Handled = args.Text.Any(ch => !char.IsDigit(ch));
        box.PreviewKeyDown += (_, args) =>
        {
            if (args.Key == Key.Space)
                args.Handled = true;
        };
        DataObject.AddPastingHandler(box, (_, args) =>
        {
            var text = args.DataObject.GetData(DataFormats.Text) as string;
            if (string.IsNullOrEmpty(text) || text.Any(ch => !char.IsDigit(ch)))
                args.CancelCommand();
        });
    }
}
