using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace ParSulfiteDashboard.Controls;

public sealed class PackagingItemText : TextBlock
{
    private static readonly Regex Dimensions = new(@"\d+(?:\s*\*\s*\d+)+");

    public static readonly DependencyProperty DescriptionProperty = DependencyProperty.Register(
        nameof(Description), typeof(string), typeof(PackagingItemText),
        new PropertyMetadata(string.Empty, Description_Changed));

    public string Description
    {
        get => (string)GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }

    private static void Description_Changed(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        var label = (PackagingItemText)sender;
        var description = (string?)e.NewValue ?? string.Empty;
        label.Inlines.Clear();
        var start = 0;
        foreach (Match match in Dimensions.Matches(description))
        {
            label.Inlines.Add(new Run(description[start..match.Index]));
            // WPF can reverse the dimension groups inside a Persian paragraph.
            label.Inlines.Add(new Run(match.Value) { FlowDirection = FlowDirection.LeftToRight });
            start = match.Index + match.Length;
        }
        label.Inlines.Add(new Run(description[start..]));
    }
}
