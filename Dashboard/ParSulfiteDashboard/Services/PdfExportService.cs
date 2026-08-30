using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ParSulfiteDashboard.Services;

/// <summary>
/// Writes a run of laid-out WPF pages to a PDF, one page each.
///
/// The pages are live controls, so rather than re-describing their layout with
/// PDF drawing operators — a second source of truth that would drift from what
/// the preview and the printer show — each is rasterised at print resolution
/// and embedded as one full-page image. That also keeps the feature
/// dependency-free: what follows is a minimal hand-written PDF container.
/// </summary>
public class PdfExportService
{
    /// <summary>Rasterisation resolution. 300 dpi is the usual office-print floor.</summary>
    private const double RenderDpi = 300.0;

    private const double DipPerInch = 96.0;
    private const double PointsPerInch = 72.0;

    /// <summary>Catalog, page tree, and the content stream every page shares.</summary>
    private const int FixedObjectCount = 3;

    /// <param name="pages">
    /// Laid-out page controls, all the same size. They must not be attached to a
    /// window: each is rendered on its own, at its own size.
    /// </param>
    public void Export(IReadOnlyList<FrameworkElement> pages, string filePath)
    {
        if (pages.Count == 0) throw new ArgumentException("No pages to export.", nameof(pages));

        var images = new List<RasterPage>(pages.Count);
        foreach (var page in pages)
            images.Add(Rasterize(page));

        var pdf = BuildPdf(
            images,
            pages[0].Width / DipPerInch * PointsPerInch,
            pages[0].Height / DipPerInch * PointsPerInch);

        File.WriteAllBytes(filePath, pdf);
    }

    private readonly record struct RasterPage(byte[] Deflated, int Width, int Height);

    private static RasterPage Rasterize(FrameworkElement element)
    {
        var pixelWidth = (int)Math.Round(element.Width * RenderDpi / DipPerInch);
        var pixelHeight = (int)Math.Round(element.Height * RenderDpi / DipPerInch);

        var target = new RenderTargetBitmap(
            pixelWidth, pixelHeight, RenderDpi, RenderDpi, PixelFormats.Pbgra32);

        // A fresh RenderTargetBitmap is transparent, and transparent pixels
        // convert to black in Rgb24 — so lay down paper white first.
        var background = new DrawingVisual();
        using (var context = background.RenderOpen())
            context.DrawRectangle(Brushes.White, null, new Rect(0, 0, element.Width, element.Height));

        target.Render(background);
        target.Render(element);

        // /DeviceRGB expects three bytes per pixel in R, G, B order.
        var converted = new FormatConvertedBitmap(target, PixelFormats.Rgb24, null, 0);
        var stride = pixelWidth * 3;
        var pixels = new byte[stride * pixelHeight];
        converted.CopyPixels(pixels, stride, 0);

        return new RasterPage(Deflate(pixels), pixelWidth, pixelHeight);
    }

    private static byte[] BuildPdf(List<RasterPage> pages, double pageWidthPt, double pageHeightPt)
    {
        var content = Encoding.ASCII.GetBytes(
            $"q {Num(pageWidthPt)} 0 0 {Num(pageHeightPt)} 0 0 cm /Im0 Do Q\n");

        // Object ids: 1 catalog, 2 page tree, 3 content, then a page and an image
        // object per sheet.
        var objectCount = FixedObjectCount + 2 * pages.Count;
        int PageId(int index) => FixedObjectCount + 1 + 2 * index;
        int ImageId(int index) => PageId(index) + 1;

        using var output = new MemoryStream();

        // Byte offsets of every object, for the cross-reference table below.
        var offsets = new long[objectCount + 1];

        void Write(string text)
        {
            var bytes = Encoding.ASCII.GetBytes(text);
            output.Write(bytes, 0, bytes.Length);
        }

        void StartObject(int id)
        {
            offsets[id] = output.Position;
            Write($"{id} 0 obj\n");
        }

        Write("%PDF-1.4\n");
        // High-byte comment: marks the file as binary for tools that would
        // otherwise "helpfully" transcode line endings.
        output.Write(new byte[] { 0x25, 0xE2, 0xE3, 0xCF, 0xD3, 0x0A }, 0, 6);

        StartObject(1);
        Write("<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");

        StartObject(2);
        var kids = string.Join(" ", Enumerable.Range(0, pages.Count).Select(i => $"{PageId(i)} 0 R"));
        Write($"<< /Type /Pages /Kids [{kids}] /Count {pages.Count} >>\nendobj\n");

        StartObject(3);
        Write($"<< /Length {content.Length} >>\nstream\n");
        output.Write(content, 0, content.Length);
        Write("endstream\nendobj\n");

        for (var index = 0; index < pages.Count; index++)
        {
            StartObject(PageId(index));
            Write($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {Num(pageWidthPt)} {Num(pageHeightPt)}] " +
                  $"/Resources << /XObject << /Im0 {ImageId(index)} 0 R >> >> /Contents 3 0 R >>\nendobj\n");

            var image = pages[index];
            StartObject(ImageId(index));
            Write($"<< /Type /XObject /Subtype /Image /Width {image.Width} /Height {image.Height} " +
                  $"/ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /FlateDecode /Length {image.Deflated.Length} >>\nstream\n");
            output.Write(image.Deflated, 0, image.Deflated.Length);
            Write("\nendstream\nendobj\n");
        }

        var xrefPosition = output.Position;

        // Each entry is exactly 20 bytes, including the trailing "n \n".
        Write($"xref\n0 {objectCount + 1}\n");
        Write("0000000000 65535 f \n");
        for (var id = 1; id <= objectCount; id++)
            Write($"{offsets[id]:D10} 00000 n \n");

        Write($"trailer\n<< /Size {objectCount + 1} /Root 1 0 R >>\nstartxref\n{xrefPosition}\n%%EOF\n");

        return output.ToArray();
    }

    /// <summary>zlib-wrapped deflate, which is what /FlateDecode means.</summary>
    private static byte[] Deflate(byte[] data)
    {
        using var buffer = new MemoryStream();
        using (var compressor = new ZLibStream(buffer, CompressionLevel.Optimal, leaveOpen: true))
            compressor.Write(data, 0, data.Length);
        return buffer.ToArray();
    }

    private static string Num(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
}
