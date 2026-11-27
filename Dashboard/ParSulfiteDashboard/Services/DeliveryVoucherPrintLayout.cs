using System;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using ParSulfiteDashboard.Controls;

namespace ParSulfiteDashboard.Services;

/// <summary>Fits a voucher inside the selected printer's actual imageable area.</summary>
public static class DeliveryVoucherPrintLayout
{
    // The form already has about 6 mm of paper margin. Add only a small guard
    // inside the driver's hard margins rather than shrinking the whole page.
    public const double SafetyMargin = 0.5 * 96 / 25.4;

    public static Size ResolvePaperSize(PrintTicket ticket, PrintCapabilities? capabilities, Size fallback)
    {
        if (capabilities?.OrientedPageMediaWidth is double width && Positive(width) &&
            capabilities.OrientedPageMediaHeight is double height && Positive(height))
            return new Size(width, height);

        // The printable extent is not the paper size. Use the validated
        // ticket when the driver omits oriented media dimensions.
        if (ticket.PageMediaSize?.Width is double mediaWidth && Positive(mediaWidth) &&
            ticket.PageMediaSize.Height is double mediaHeight && Positive(mediaHeight))
        {
            return ticket.PageOrientation is PageOrientation.Landscape or PageOrientation.ReverseLandscape
                ? new Size(mediaHeight, mediaWidth)
                : new Size(mediaWidth, mediaHeight);
        }

        return fallback;
    }

    public static FixedDocument CreateDocument(FrameworkElement sheet, Size paperSize, Rect imageableArea) =>
        CreateDocument(CreatePage(sheet, paperSize, imageableArea));

    internal static FixedDocument CreateDocument(FrameworkElement layout)
    {
        var page = new FixedPage
        {
            Width = layout.Width,
            Height = layout.Height,
            FlowDirection = FlowDirection.LeftToRight,
        };
        page.Children.Add(new FontIndependentPrintPage(layout));
        var content = new PageContent { Child = page };
        var document = new FixedDocument();
        document.DocumentPaginator.PageSize = new Size(layout.Width, layout.Height);
        document.Pages.Add(content);
        return document;
    }

    public static FrameworkElement CreatePage(FrameworkElement sheet, Size paperSize, Rect imageableArea)
    {
        if (!Positive(paperSize.Width) || !Positive(paperSize.Height) ||
            !Positive(sheet.Width) || !Positive(sheet.Height) ||
            imageableArea.IsEmpty || !double.IsFinite(imageableArea.X) || !double.IsFinite(imageableArea.Y) ||
            !Positive(imageableArea.Width) || !Positive(imageableArea.Height))
            throw new ArgumentException("The printer did not provide valid page dimensions.");

        imageableArea.Intersect(new Rect(paperSize));
        if (imageableArea.IsEmpty || imageableArea.Width <= 2 * SafetyMargin || imageableArea.Height <= 2 * SafetyMargin)
            throw new ArgumentException("The printer's printable area is too small for the voucher.");

        var available = new Rect(
            imageableArea.X + SafetyMargin, imageableArea.Y + SafetyMargin,
            imageableArea.Width - 2 * SafetyMargin, imageableArea.Height - 2 * SafetyMargin);

        sheet.LayoutTransform = Transform.Identity;
        sheet.RenderTransform = Transform.Identity;
        sheet.RenderTransformOrigin = new Point();
        var sheetSize = new Size(sheet.Width, sheet.Height);
        sheet.Measure(sheetSize);
        sheet.Arrange(new Rect(sheetSize));
        sheet.UpdateLayout();
        var content = sheet is DeliveryVoucherPage voucher ? voucher.PrintContentBounds : new Rect(sheetSize);

        var turn = paperSize.Height > paperSize.Width;
        var orientation = turn
            ? new Matrix(0, 1, -1, 0, sheet.Height, 0)
            : Matrix.Identity;
        var orientedContent = new MatrixTransform(orientation).TransformBounds(content);
        var nominalSize = turn ? new Size(sheet.Height, sheet.Width) : sheetSize;
        var scale = Math.Min(1, Math.Min(available.Width / orientedContent.Width, available.Height / orientedContent.Height));
        var width = orientedContent.Width * scale;
        var height = orientedContent.Height * scale;

        // Retain the reference form's position on A5. Larger paper carries the
        // same A5 form in its centre. Only move/shrink ink that would be clipped.
        var desiredX = (paperSize.Width - nominalSize.Width) / 2 + orientedContent.Left + (orientedContent.Width - width) / 2;
        var desiredY = (paperSize.Height - nominalSize.Height) / 2 + orientedContent.Top;
        var left = Math.Clamp(desiredX, available.Left, Math.Max(available.Left, available.Right - width));
        var top = Math.Clamp(desiredY, available.Top, Math.Max(available.Top, available.Bottom - height));
        orientation.Scale(scale, scale);
        sheet.RenderTransform = new MatrixTransform(orientation);
        Canvas.SetLeft(sheet, left - orientedContent.Left * scale);
        Canvas.SetTop(sheet, top - orientedContent.Top * scale);

        // Retain the hardware margin's origin in physical paper coordinates.
        var page = new Canvas
        {
            Width = paperSize.Width,
            Height = paperSize.Height,
            FlowDirection = FlowDirection.LeftToRight,
        };
        page.Children.Add(sheet);
        page.Measure(paperSize);
        page.Arrange(new Rect(paperSize));
        page.UpdateLayout();
        return page;
    }

    private static bool Positive(double value) => double.IsFinite(value) && value > 0;
}
