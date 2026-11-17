using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ShapePath = System.Windows.Shapes.Path;

namespace ParSulfiteDashboard.Controls;

/// <summary>Draws the paired rules used by the printed forms.</summary>
internal sealed class DoubleFormRules
{
    public const double DefaultStrokeWidth = 0.8;
    public const double HalfGap = 1.2;

    private readonly double _strokeWidth;
    private readonly List<(Point Start, Point End)> _lines = new();

    public DoubleFormRules(double strokeWidth = DefaultStrokeWidth) => _strokeWidth = strokeWidth;

    public double EdgeInset => HalfGap + _strokeWidth / 2;

    public void Horizontal(double y, double left, double right)
    {
        _lines.Add((new Point(left, y - HalfGap), new Point(right, y - HalfGap)));
        _lines.Add((new Point(left, y + HalfGap), new Point(right, y + HalfGap)));
    }

    public void Vertical(double x, double top, double bottom)
    {
        _lines.Add((new Point(x - HalfGap, top), new Point(x - HalfGap, bottom)));
        _lines.Add((new Point(x + HalfGap, top), new Point(x + HalfGap, bottom)));
    }

    public void Outline(Rect frame)
    {
        Horizontal(frame.Top, frame.Left - HalfGap, frame.Right + HalfGap);
        Horizontal(frame.Bottom, frame.Left - HalfGap, frame.Right + HalfGap);
        Vertical(frame.Left, frame.Top - HalfGap, frame.Bottom + HalfGap);
        Vertical(frame.Right, frame.Top - HalfGap, frame.Bottom + HalfGap);
    }

    public void DrawOn(ShapePath path, double offset = 0)
    {
        var rules = new StreamGeometry();
        using (var drawing = rules.Open())
        {
            foreach (var (start, end) in _lines)
            {
                drawing.BeginFigure(start, isFilled: false, isClosed: false);
                drawing.LineTo(end, isStroked: true, isSmoothJoin: false);
            }
        }

        // WPF clips negative path bounds. Move the path itself back by the
        // same distance when the rules extend above or left of the grid.
        rules.Transform = new TranslateTransform(offset, offset);
        rules.Freeze();
        Canvas.SetLeft(path, -offset);
        Canvas.SetTop(path, -offset);
        path.StrokeThickness = _strokeWidth;
        path.Data = rules;
    }
}
