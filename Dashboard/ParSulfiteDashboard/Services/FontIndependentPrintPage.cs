using System.Windows;
using System.Windows.Media;

namespace ParSulfiteDashboard.Services;

/// <summary>
/// A vector snapshot of a laid-out page. Outline text before XPS serialization
/// so a printer never has to subset font files (including affected Cambria
/// versions that render correctly but fail WPF's font-subsetting validation).
/// </summary>
internal sealed class FontIndependentPrintPage : FrameworkElement
{
    private readonly DrawingGroup _drawing;

    public FontIndependentPrintPage(FrameworkElement page)
    {
        Width = page.Width;
        Height = page.Height;
        FlowDirection = FlowDirection.LeftToRight;
        _drawing = Capture(page);
        _drawing.Freeze();
    }

    protected override void OnRender(DrawingContext drawingContext) => drawingContext.DrawDrawing(_drawing);

    private static DrawingGroup Capture(Visual visual)
    {
        var drawing = new DrawingGroup
        {
            ClipGeometry = VisualTreeHelper.GetClip(visual)?.CloneCurrentValue(),
            Opacity = VisualTreeHelper.GetOpacity(visual),
            OpacityMask = VisualTreeHelper.GetOpacityMask(visual)?.CloneCurrentValue(),
        };

        var content = VisualTreeHelper.GetDrawing(visual);
        if (content is not null) drawing.Children.Add(Outline(content));

        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(visual); i++)
            if (VisualTreeHelper.GetChild(visual, i) is Visual child)
                drawing.Children.Add(Capture(child));

        // Each child's drawing is in its own coordinates. Preserve both its
        // render transform and its layout/scroll offset, including RTL text.
        var transform = new TransformGroup();
        var localTransform = VisualTreeHelper.GetTransform(visual);
        if (localTransform is not null) transform.Children.Add(localTransform.CloneCurrentValue());
        var offset = VisualTreeHelper.GetOffset(visual);
        transform.Children.Add(new TranslateTransform(offset.X, offset.Y));
        drawing.Transform = transform;
        return drawing;
    }

    private static Drawing Outline(Drawing drawing)
    {
        if (drawing is GlyphRunDrawing glyphs)
            return new GeometryDrawing(glyphs.ForegroundBrush?.CloneCurrentValue(), null, glyphs.GlyphRun?.BuildGeometry());

        if (drawing is DrawingGroup group)
        {
            var outlined = group.CloneCurrentValue();
            outlined.Children.Clear();
            foreach (var child in group.Children) outlined.Children.Add(Outline(child));
            return outlined;
        }

        // Keep borders and bitmap artwork as they were drawn on the voucher.
        return drawing.CloneCurrentValue();
    }
}
