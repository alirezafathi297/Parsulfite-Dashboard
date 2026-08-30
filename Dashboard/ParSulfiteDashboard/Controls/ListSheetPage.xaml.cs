using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ParSulfiteDashboard.Models;

namespace ParSulfiteDashboard.Controls;

/// <summary>
/// One A5 sheet of list tags. Every label on it is the same, so unlike the jumbo
/// sheet there is no page index to work out — each sheet of a run is identical.
/// Preview, printer and PDF all render this same control.
/// </summary>
public partial class ListSheetPage : UserControl
{
    public ListSheetPage()
    {
        InitializeComponent();
    }

    public void Apply(ListSheetSpec spec)
    {
        var lineStyle = (Style)FindResource("ListLine");

        Rows.RowDefinitions.Clear();
        Rows.Children.Clear();

        for (var tag = 0; tag < spec.TagsPerPage; tag++)
        {
            Rows.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            foreach (var line in spec.Lines)
                lines.Children.Add(new TextBlock { Text = line, Style = lineStyle });

            // One Viewbox around the whole label, not around each line: the lines
            // of a label have to share a scale, or a short word would be drawn
            // larger than the long one above it. DownOnly keeps a label the same
            // size however many of them fit on the sheet.
            var cell = new Viewbox
            {
                Child = lines,
                Stretch = Stretch.Uniform,
                StretchDirection = StretchDirection.DownOnly,
                Margin = new Thickness(0, 6, 0, 6),
            };

            Grid.SetRow(cell, tag);
            Rows.Children.Add(cell);
        }
    }
}
