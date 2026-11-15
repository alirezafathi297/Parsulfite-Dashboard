using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using ParSulfiteDashboard.Models;

namespace ParSulfiteDashboard.Controls;

internal static class DetergentRecipePreview
{
    private static readonly FontFamily BZar =
        new("pack://application:,,,/ParSulfiteDashboard;component/Assets/Fonts/#B Zar");
    private static readonly FontFamily PreviewSerif = new("Times New Roman");

    public static Canvas Create(DetergentRecipeCatalog catalog, DetergentRecipeSheet sheet, bool showHiddenRows)
    {
        var columns = CellBoundaries(sheet.Widths, []);
        var rows = CellBoundaries(catalog.RowHeights, showHiddenRows ? [] : catalog.HiddenRows);
        var content = new Canvas
        {
            SnapsToDevicePixels = true,
        };
        var width = columns[^1] + 1;
        var height = rows[^1] + 1;
        var preview = new Canvas
        {
            FlowDirection = FlowDirection.LeftToRight,
            Background = Brushes.White,
            Width = width,
            Height = height,
            SnapsToDevicePixels = true,
            UseLayoutRounding = true,
        };
        Place(preview, content, new Rect(0, 0, width, height));
        var rules = new GeometryGroup { FillRule = FillRule.Nonzero };

        foreach (var cell in sheet.Cells)
        {
            var top = rows[cell.Row];
            var bottom = rows[cell.Row + cell.RowSpan];
            if (top == bottom) continue;

            var left = columns[cell.Column];
            var right = columns[cell.Column + cell.ColumnSpan];
            var bounds = new Rect(left, top, right - left, bottom - top);
            var style = catalog.Styles[cell.Style];
            Place(content, MakeCell(cell, style), bounds);
            var edges = cell.Edges;
            if (cell.Column % 2 == 1 || (cell.Column == sheet.Widths.Length - 1 && cell.Row >= 3))
                edges |= DetergentCellEdges.Left;
            AddEdges(rules, edges, bounds);
            if (cell.Indicator)
            {
                var marker = new Polygon
                {
                    Points = new PointCollection { new(0, 0), new(6, 0), new(0, 6) },
                    Fill = Brushes.Green,
                    IsHitTestVisible = false,
                };
                Place(preview, marker, new Rect(left + 1, top + 1, 6, 6));
            }
        }
        rules.Freeze();
        Place(preview, new Path
        {
            Data = rules,
            Fill = Brushes.Black,
            IsHitTestVisible = false,
            SnapsToDevicePixels = true,
        }, new Rect(0, 0, width, height));
        Place(preview, new Rectangle { Fill = Brushes.DarkGray, IsHitTestVisible = false }, new Rect(0, 0, width, 1));
        return preview;
    }

    private static double[] CellBoundaries(double[] sizes, int[] hidden)
    {
        var edges = new double[sizes.Length + 1];
        for (var i = 0; i < sizes.Length; i++)
        {
            edges[i + 1] = edges[i];
            if (!hidden.Contains(i)) edges[i + 1] += sizes[i];
        }
        return edges;
    }

    private static Border MakeCell(DetergentSheetCell cell, DetergentCellStyle style)
    {
        var border = new Border { Style = null, Background = ReadBrush(style.Fill), ClipToBounds = true };
        if (string.IsNullOrEmpty(cell.Text)) return border;

        var rtl = cell.Text.Any(character => character is >= '\u0600' and <= '\u06FF' && char.IsLetter(character));
        var font = style.Font switch
        {
            "B Zar" => BZar,
            "Cambria" => PreviewSerif,
            _ => new FontFamily(style.Font),
        };
        var text = new TextBlock
        {
            Text = cell.Text,
            FontFamily = font,
            FontSize = style.Font == "B Zar" && rtl ? style.Size * .76 : style.Size,
            FontWeight = style.Bold ? FontWeights.Bold : FontWeights.Normal,
            Foreground = ReadBrush(style.Ink),
            FlowDirection = rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
            TextAlignment = TextAlignment.Center,
            TextWrapping = style.Wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
            VerticalAlignment = VerticalAlignment.Center,
        };
        TextOptions.SetTextFormattingMode(text, TextFormattingMode.Display);

        // Match Excel's tight cell line box while keeping the source font size.
        if (!style.Wrap)
        {
            text.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            text.LineHeight = style.Size * .8;
            var topInset = style.Size >= 30 ? 12 : style.Size >= 18 ? 8 : 5;
            text.Margin = new Thickness(2, topInset, 2, 0);
        }
        border.Child = style.Wrap
            ? text
            : new Viewbox
            {
                Stretch = Stretch.Uniform,
                StretchDirection = StretchDirection.DownOnly,
                HorizontalAlignment = style.Left ? HorizontalAlignment.Left : HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Child = text,
            };
        if (cell.Raw is { } raw && raw != cell.Text) border.ToolTip = raw;
        return border;
    }

    private static void AddEdges(GeometryGroup rules, DetergentCellEdges edges, Rect bounds)
    {
        // Adjacent cells share the same line so borders stay one pixel wide.
        if (edges.HasFlag(DetergentCellEdges.Left))
            rules.Children.Add(new RectangleGeometry(new Rect(bounds.Left, bounds.Top, 1, bounds.Height + 1)));
        if (edges.HasFlag(DetergentCellEdges.Top))
            rules.Children.Add(new RectangleGeometry(new Rect(bounds.Left, bounds.Top, bounds.Width + 1, 1)));
        if (edges.HasFlag(DetergentCellEdges.Right))
            rules.Children.Add(new RectangleGeometry(new Rect(bounds.Right, bounds.Top, 1, bounds.Height + 1)));
        if (edges.HasFlag(DetergentCellEdges.Bottom))
            rules.Children.Add(new RectangleGeometry(new Rect(bounds.Left, bounds.Bottom, bounds.Width + 1, 1)));
    }

    private static void Place(Canvas preview, FrameworkElement element, Rect bounds)
    {
        Canvas.SetLeft(element, bounds.Left);
        Canvas.SetTop(element, bounds.Top);
        element.Width = bounds.Width;
        element.Height = bounds.Height;
        preview.Children.Add(element);
    }

    private static Brush ReadBrush(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }
}
