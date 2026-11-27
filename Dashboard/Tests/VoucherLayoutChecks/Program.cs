using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Xps.Packaging;
using System.Xml.Linq;
using ParSulfiteDashboard;
using ParSulfiteDashboard.Controls;
using ParSulfiteDashboard.Models;
using ParSulfiteDashboard.Services;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            // Load exactly the same resources and styles as the real preview.
            var app = new App();
            app.InitializeComponent();

            var output = args.Length > 0 ? args[0] : Path.Combine(Path.GetTempPath(), "ParsulfiteVoucherChecks");
            Directory.CreateDirectory(output);

            DeliveryNumberingChecks.Run(output);

            var (materialRequest, materialRequestDraft) = MaterialRequestChecks.Run();
            materialRequest.Width = 1400;
            materialRequest.Height = 800;
            Layout(materialRequest);
            Save(Render(materialRequest), Path.Combine(output, "material-request.png"));
            CheckMaterialRequestPreviewAndPrint(materialRequest, materialRequestDraft, output);

            var packagingRequest = PackagingRequestChecks.Run();
            Layout(packagingRequest.View);
            Save(Render(packagingRequest.View), Path.Combine(output, "packaging-request.png"));
            Save(Render(packagingRequest.PrintedPage), Path.Combine(output, "packaging-request-print.png"));

            var preview = Voucher();
            Layout(preview);
            var bitmap = Render(preview);
            Save(bitmap, Path.Combine(output, "voucher-preview.png"));
            CheckReferenceRules(Render(preview, 300));
            CheckIdealFormSize(preview);
            CheckEditing();
            CheckTypography();

            var entry = DeliveryEntryChecks.Run();
            entry.Width = 1400;
            entry.Height = 900;
            Layout(entry);
            Save(Render(entry), Path.Combine(output, "delivery-entry-dropdowns.png"));

            var supplementPanel = DeliveryEntryChecks.RunSupplementPrint();
            supplementPanel.Width = 1280;
            supplementPanel.Height = 700;
            Layout(supplementPanel);
            Save(Render(supplementPanel), Path.Combine(output, "delivery-supplement-preview.png"));

            var supplementSave = DeliverySupplementSaveChecks.Run(output);
            supplementSave.Width = 1280;
            supplementSave.Height = 740;
            Layout(supplementSave);
            Save(Render(supplementSave), Path.Combine(output, "delivery-supplement-save.png"));

            var detergentEntry = DeliveryEntryChecks.RunShooyande();
            Save(Render(detergentEntry), Path.Combine(output, "delivery-entry-shooyande.png"));

            var metabisulfiteEntry = MetabisulfiteEntryChecks.Run(output);
            metabisulfiteEntry.Width = 1400;
            metabisulfiteEntry.Height = 900;
            Layout(metabisulfiteEntry);
            Save(Render(metabisulfiteEntry), Path.Combine(output, "delivery-entry-metabisulfite.png"));

            var history = DeliveryHistoryChecks.Run(output);
            history.Width = 1400;
            history.Height = 850;
            Layout(history);
            Save(Render(history), Path.Combine(output, "delivery-history.png"));

            var removal = DeliveryHistoryRemovalChecks.Run(output);
            removal.Width = 1400;
            removal.Height = 850;
            Layout(removal);
            Save(Render(removal), Path.Combine(output, "delivery-history-remove.png"));

            var importViews = DeliveryHistoryImportChecks.Run();
            importViews.Preview.Width = 1050;
            importViews.Preview.Height = 740;
            Layout(importViews.Preview);
            Save(Render(importViews.Preview), Path.Combine(output, "delivery-history-large-preview.png"));
            importViews.Import.Width = 500;
            importViews.Import.Height = 460;
            Layout(importViews.Import);
            Save(Render(importViews.Import), Path.Combine(output, "delivery-history-import.png"));

            // Asymmetric hardware margins reproduce the original failure;
            // portrait checks the fallback when a driver rejects landscape.
            CheckPrint("a5-landscape", new Size(793.70, 559.37), new Rect(19, 13, 745, 519), output);
            CheckPrint("a5-portrait", new Size(559.37, 793.70), new Rect(14, 25, 510, 740), output);
            CheckPrint("a4-landscape", new Size(1122.52, 793.70), new Rect(20, 16, 1080, 750), output);
            CheckPrint("borderless", new Size(793.70, 559.37), new Rect(0, 0, 793.70, 559.37), output);
            CheckPrint("narrow-margins", new Size(793.70, 559.37), new Rect(45, 30, 680, 480), output);
            CheckPrint("extent-clamped-to-paper", new Size(793.70, 559.37), new Rect(20, 20, 790, 550), output);
            CheckMediaFallback();
            CheckSpoolPage(output);
            CheckSpoolPage(output, portrait: true);
            CheckSupplementPrint(output);
            CheckExcelPrinting(output);
            CheckInvalidArea();

            Console.WriteLine("PASS: packaging requests/five blank slots/workbook options/live preview/A5 output, material requests/live previews/three category drafts/editing/decimal quantities/A5 output, daily report numbers and per-report category Lab.No sequences/reopening, history removal/persistence/cancel/save failures/numbering, large previews/history imports, delivery history/search/draft preservation/reprints, product dropdown rows/editing, voucher rules/fonts/editing, six print layouts, media fallback, font-independent XPS printing, Excel print fitting, and invalid-area handling.");
            Console.WriteLine($"Rendered previews: {output}");
            app.Shutdown();
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    private static DeliveryVoucherPage Voucher(bool editable = false, bool signed = false)
    {
        var sheet = new DeliveryVoucherPage();
        sheet.Apply(new DeliveryVoucherSpec
        {
            Number = 137,
            ReportDate = new PersianCalendar().ToDateTime(1405, 5, 13, 0, 0, 0, 0),
            EditableRows = editable ? 1 : 0,
            LabOfficerSignature = signed,
            WarehouseReceiverSignature = signed,
            ProductionDelivererSignature = signed,
            Rows = new[] { new DeliveryVoucherRow { LabNo = 80, Unit = "جامبو ۲۵ کیسه", Quantity = 78, ProductCode = "KA-F08-A10-W20" } },
        });
        return sheet;
    }

    private static void CheckPrint(string name, Size paper, Rect area, string output)
    {
        var sheet = Voucher();
        var page = DeliveryVoucherPrintLayout.CreatePage(sheet, paper, area);
        area.Intersect(new Rect(paper));
        var safe = area;
        safe.Inflate(-DeliveryVoucherPrintLayout.SafetyMargin, -DeliveryVoucherPrintLayout.SafetyMargin);
        var inkBounds = sheet.TransformToAncestor(page).TransformBounds(sheet.PrintContentBounds);
        var tolerance = safe;
        tolerance.Inflate(0.01, 0.01);
        Require(tolerance.Contains(inkBounds), $"{name}: content extends outside the safe printable area.");
        var content = sheet.PrintContentBounds;
        Require(Math.Abs(inkBounds.Width / inkBounds.Height - (paper.Width > paper.Height ? content.Width / content.Height : content.Height / content.Width)) < 0.001,
            $"{name}: the aspect ratio or orientation changed.");
        if (name is "a4-landscape" or "borderless")
            Require(Math.Abs(inkBounds.Width - content.Width) < 0.01, "A5 content must retain its physical size when it already fits.");
        if (name == "a5-landscape")
        {
            Require(inkBounds.Width * 25.4 / 96 >= 194, "Normal A5 printing must fill the page like the ideal form, without shrinking its existing margins twice.");
            Require(inkBounds.Top * 25.4 / 96 < 8, "The voucher must start near the top of A5, not be vertically recentered below its own top margin.");
        }
        Save(Render(page), Path.Combine(output, $"print-{name}.png"));
    }

    private static void CheckReferenceRules(BitmapSource bitmap)
    {
        // At 300 DPI, even the narrower gap between the doubled strokes has
        // distinct pixels. Screen-scale antialiasing can blend that gap.
        var ratio = bitmap.DpiX / 120;
        var dark = ReadInk(bitmap);

        void Pair(int a, int b, int fixedCoordinate, bool vertical) => RequireRulePair(dark,
            (int)Math.Floor((a - 1) * ratio), (int)Math.Ceiling((b + 2) * ratio),
            (int)Math.Round(fixedCoordinate * ratio), vertical);

        foreach (var (a, b) in new[] { (30, 33), (119, 122), (165, 168), (207, 210), (249, 252), (291, 294), (333, 336), (375, 378), (417, 420), (459, 462), (573, 576) })
            Pair(a, b, 50, false);
        foreach (var (a, b) in new[] { (30, 33), (325, 328), (444, 447), (537, 540), (898, 901), (959, 962) })
            Pair(a, b, 270, true);
        foreach (var (a, b) in new[] { (30, 33), (325, 328), (634, 637), (959, 962) })
            Pair(a, b, 560, true);
        Require(!dark((int)(446 * ratio), (int)(560 * ratio)) && !dark((int)(539 * ratio), (int)(560 * ratio)) && !dark((int)(900 * ratio), (int)(560 * ratio)), "Table dividers must not split the merged signature boxes.");
    }

    private static void CheckMaterialRequestPreviewAndPrint(FrameworkElement view, MaterialRequest request, string output)
    {
        var preview = (MaterialRequestPage)view.FindName("RequestPreview");
        var previewBounds = preview.TransformToAncestor(view).TransformBounds(new Rect(preview.RenderSize));
        CheckMaterialRequestRules(Render(view, 300), 1, previewBounds.TopLeft, strokeWidth: 0.8);

        var sheet = MaterialRequestPage.CreateForPrint(request);
        var paper = new Size(793.70, 559.37);
        var document = DeliveryVoucherPrintLayout.CreateDocument(sheet, paper, new Rect(14, 14, 765, 530));
        Require(((System.Windows.Shapes.Path)sheet.FindName("FormRules")).StrokeThickness == 1.3,
            "The request print page must add half a device-independent pixel to each stroke.");
        var printedPage = (FrameworkElement)document.DocumentPaginator.GetPage(0).Visual;
        var printed = Render(printedPage, 300);
        CheckMaterialRequestRules(printed, sheet.RenderTransform.Value.M11,
            new Point(Canvas.GetLeft(sheet), Canvas.GetTop(sheet)), strokeWidth: 1.3);
        Save(printed, Path.Combine(output, "material-request-print.png"));
    }

    private static void CheckMaterialRequestRules(BitmapSource bitmap, double scale, Point origin, double strokeWidth)
    {
        // The preview's fractional placement can antialias the outermost pixels.
        var dark = ReadInk(bitmap, threshold: 128);
        var ratio = bitmap.DpiX / 96;
        var strokePixels = strokeWidth * scale * ratio;

        int Pixel(double dip, double offset) => (int)Math.Round((dip * scale + offset) * ratio);
        void Pair(double edge, double cross, bool vertical)
        {
            var axisOrigin = vertical ? origin.X : origin.Y;
            RequireRulePair(dark, Pixel(edge - 2.5, axisOrigin), Pixel(edge + 2.5, axisOrigin),
                Pixel(cross, vertical ? origin.Y : origin.X), vertical,
                (int)Math.Floor(strokePixels), (int)Math.Ceiling(strokePixels));
        }

        foreach (var y in new[] { 25.6, 93.2, 207.2, 237.2, 271.2, 305.2, 339.2, 373.2, 407.2, 499.77 })
            Pair(y, 50, vertical: false);
        foreach (var x in new[] { 25.6, 195.2, 241.2, 327.2, 421.2, 726.5, 768.1 })
            Pair(x, 245, vertical: true);
        Pair(195.2, 53, vertical: true);
        Require(!dark(Pixel(420, origin.X), Pixel(465, origin.Y)),
            "Request table rules must stop before the handover fields.");
    }

    private static Func<int, int, bool> ReadInk(BitmapSource bitmap, byte threshold = 180)
    {
        var stride = bitmap.PixelWidth * 4;
        var pixels = new byte[stride * bitmap.PixelHeight];
        bitmap.CopyPixels(pixels, stride, 0);
        return (x, y) =>
        {
            var p = y * stride + x * 4;
            return pixels[p] < threshold && pixels[p + 1] < threshold && pixels[p + 2] < threshold;
        };
    }

    private static void RequireRulePair(Func<int, int, bool> dark, int start, int end, int cross, bool vertical,
        int minWidth = 2, int maxWidth = 3)
    {
        var runs = new List<int>();
        var length = 0;
        for (var p = start; p <= end; p++)
        {
            if (vertical ? dark(p, cross) : dark(cross, p)) length++;
            else if (length > 0)
            {
                runs.Add(length);
                length = 0;
            }
        }
        if (length > 0) runs.Add(length);
        Require(runs.Count == 2, $"Expected two separate rules between pixels {start} and {end} at {cross}; found {runs.Count}.");
        Require(runs.All(width => width >= minWidth && width <= maxWidth),
            $"Expected {minWidth}–{maxWidth} pixels per stroke at 300 DPI; found {string.Join(',', runs)}.");
    }

    private static void CheckIdealFormSize(DeliveryVoucherPage sheet)
    {
        const double millimetresPerDip = 25.4 / 96;
        var rules = (FrameworkElement)sheet.FindName("FormRules");
        var frame = rules.TransformToAncestor(sheet).TransformBounds(VisualTreeHelper.GetDescendantBounds(rules));
        Require(sheet.Width == 793.70 && sheet.Height == 559.37, "The A5 paper size must not change with thicker borders or larger text.");
        Require(Math.Abs(frame.Width - 747.8) < 0.01 && Math.Abs(frame.Height - 438.8) < 0.01,
            "Thicker borders must retain the previous outside form dimensions.");
        // Independent measurements from the lower, ideal paper in the user's
        // photo, allowing for camera perspective and the slightly curved paper.
        Require(Math.Abs(frame.Width * millimetresPerDip - 197.2) < 2, "Form width must match the approximately 197 mm reference.");
        Require(Math.Abs(frame.Height * millimetresPerDip - 116.2) < 2, "Form height must match the approximately 116 mm reference.");
        Require(frame.Left * millimetresPerDip is >= 5 and <= 8, "The reference has a small left paper margin.");
        Require(frame.Top * millimetresPerDip is >= 5 and <= 8, "The reference has a small top paper margin.");
        var grid = (Grid)sheet.FindName("Sheet");
        Require(grid.RowDefinitions[9].Height.Value * millimetresPerDip is >= 23 and <= 26, "Signature boxes must retain the reference's taller writing space.");
    }

    private static void CheckEditing()
    {
        var sheet = Voucher(editable: true);
        var rows = (Grid)sheet.FindName("DataRows");
        var code = rows.Children.OfType<Border>().Select(b => b.Child).OfType<TextBox>()
            .Single(b => b.Text == "KA-F08-A10-W20");
        Require(!code.IsReadOnly, "The double-rule overlay must preserve editable preview cells.");
        Require(!((UIElement)sheet.FindName("FormRules")).IsHitTestVisible, "Rules must not intercept cell editing.");
    }

    private static void CheckInvalidArea()
    {
        try
        {
            DeliveryVoucherPrintLayout.CreatePage(Voucher(), new Size(793.70, 559.37), new Rect(0, 0, 1, 1));
            throw new InvalidOperationException("Invalid printer dimensions were accepted.");
        }
        catch (ArgumentException) { }
    }

    private static void CheckMediaFallback()
    {
        var ticket = new PrintTicket
        {
            PageMediaSize = new PageMediaSize(PageMediaSizeName.ISOA5, 559.37, 793.70),
            PageOrientation = PageOrientation.Landscape,
        };
        var size = DeliveryVoucherPrintLayout.ResolvePaperSize(ticket, null, new Size(700, 500));
        Require(size == new Size(793.70, 559.37), "A missing media capability must use the ticket's oriented paper size, not the printable extent.");
        ticket.PageOrientation = PageOrientation.Portrait;
        size = DeliveryVoucherPrintLayout.ResolvePaperSize(ticket, null, new Size(700, 500));
        Require(size == new Size(559.37, 793.70), "Portrait media dimensions must not be rotated twice.");
    }

    private static void CheckSpoolPage(string output, bool portrait = false)
    {
        var paper = portrait ? new Size(559.37, 793.70) : new Size(793.70, 559.37);
        var area = portrait ? new Rect(14, 25, 510, 740) : new Rect(19, 13, 745, 519);
        var suffix = portrait ? "-portrait" : string.Empty;
        var document = DeliveryVoucherPrintLayout.CreateDocument(Voucher(signed: true), paper, area);
        Require(document.DocumentPaginator.PageSize == paper, "The spool page must use the same physical paper size as the layout.");
        Require(document.DocumentPaginator.PageCount == 1, "A voucher must spool as one page.");
        var path = Path.Combine(output, $"delivery-print{suffix}.xps");
        if (File.Exists(path)) File.Delete(path);
        using (var xps = new XpsDocument(path, FileAccess.ReadWrite))
            XpsDocument.CreateXpsDocumentWriter(xps).Write(document.DocumentPaginator);

        using var archive = ZipFile.OpenRead(path);
        var pages = archive.Entries.Where(e => e.FullName.EndsWith(".fpage", StringComparison.OrdinalIgnoreCase)).ToList();
        Require(pages.Count == 1, "Serialization changed the one-page print job.");
        using var stream = pages[0].Open();
        var page = XDocument.Load(stream).Root!;
        Require(Math.Abs((double)page.Attribute("Width")! - paper.Width) < 0.01 &&
                Math.Abs((double)page.Attribute("Height")! - paper.Height) < 0.01,
            "The serialized print job lost the A5 landscape media dimensions.");
        XNamespace xpsNamespace = "http://schemas.microsoft.com/xps/2005/06";
        Require(!page.Descendants(xpsNamespace + "Glyphs").Any(),
            "The print job still contains text that would trigger font subsetting.");
        Require(!archive.Entries.Any(e => e.FullName.EndsWith(".odttf", StringComparison.OrdinalIgnoreCase) ||
                                         e.FullName.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase)),
            "The print job must not depend on embedded/subset system font files.");
        Require(page.Descendants(xpsNamespace + "Path").Any(), "Printed text and rules must remain vector paths.");

        var printedPage = (FrameworkElement)document.DocumentPaginator.GetPage(0).Visual;
        var printed = Render(printedPage);
        Save(printed, Path.Combine(output, $"font-independent-print{suffix}.png"));
        var reference = Render(DeliveryVoucherPrintLayout.CreatePage(Voucher(signed: true), paper, area));
        CheckPrintAppearance(reference, printed);
    }

    private static void CheckSupplementPrint(string output)
    {
        var report = new DeliveryReport
        {
            Number = 137,
            ReportDate = new DateTime(2026, 8, 4),
            Category = ProductCategory.Ravansaz,
            WarehouseReceiverSignature = true,
            ProductionDelivererSignature = true,
            Lines = Enumerable.Range(1, 7).Select(row => new ReportLine
            {
                ProductCode = $"PSL-{row}-W25", Quantity = row + 11, LabNo = row + 100, Unit = "جامبو 25 کیسه",
            }).ToList(),
        };

        var fullSpec = DeliveryReportOutput.VoucherSpec(report);
        var guide = new DeliveryVoucherSpec
        {
            ReportDate = fullSpec.ReportDate,
            Number = fullSpec.Number,
            Category = fullSpec.Category,
            WarehouseReceiverSignature = true,
            ProductionDelivererSignature = true,
            Rows = new[] { new DeliveryVoucherRow { ProductCode = "PS234-1-W25", Quantity = 10, LabNo = 12, Unit = "جامبو 50 کیسه" } },
        };

        CheckPlacement(new Size(793.70, 559.37), new Rect(34, 18, 710, 505), new[] { 2, 5 }, "landscape");
        CheckPlacement(new Size(559.37, 793.70), new Rect(14, 25, 510, 740), new[] { 0, 6 }, "portrait");

        void CheckPlacement(Size paper, Rect area, int[] targets, string orientation)
        {
            var voucher = new DeliveryVoucherPage();
            voucher.Apply(fullSpec);
            var layout = DeliveryVoucherPrintLayout.CreatePage(voucher, paper, area);
            var cells = ((Grid)voucher.FindName("DataRows")).Children.OfType<Border>()
                .Where(cell => cell.Child is TextBox && targets.Contains(Grid.GetRow(cell)) && Grid.GetColumn(cell) < 7)
                .Select(cell => cell.TransformToAncestor(layout).TransformBounds(new Rect(cell.RenderSize)))
                .ToArray();

            var full = DeliveryReportOutput.CreateDocument(report, paper, area);
            var additions = targets.ToDictionary(row => row, row => fullSpec.Rows[row]);
            var partial = DeliveryReportOutput.CreateSupplementDocument(guide, additions, paper, area);
            Require(partial.DocumentPaginator.PageCount == 1 && partial.DocumentPaginator.PageSize == paper,
                "Added rows must print together on one page with the regular voucher's media size.");
            var expected = Render((FrameworkElement)full.DocumentPaginator.GetPage(0).Visual);
            var actual = Render((FrameworkElement)partial.DocumentPaginator.GetPage(0).Visual);
            Save(actual, Path.Combine(output, $"delivery-supplement-print-{orientation}.png"));
            var fullInk = ReadInk(expected);
            var rowInk = ReadInk(actual);
            var pixelsPerDip = actual.DpiX / 96;
            var fieldInk = new int[cells.Length];
            // Ignore the fractional edge pixels outside the paper.
            var paperPixelsWide = (int)Math.Floor(paper.Width * pixelsPerDip);
            var paperPixelsHigh = (int)Math.Floor(paper.Height * pixelsPerDip);
            for (var y = 0; y < paperPixelsHigh; y++)
            for (var x = 0; x < paperPixelsWide; x++)
            {
                if (!rowInk(x, y)) continue;
                var point = new Point((x + 0.5) / pixelsPerDip, (y + 0.5) / pixelsPerDip);
                var field = Array.FindIndex(cells, bounds => bounds.Contains(point));
                Require(field >= 0 && fullInk(x, y), $"Unexpected supplemental ink at {point} ({orientation}, field {field}).");
                fieldInk[field]++;
            }
            Require(fieldInk.Length == 4 * targets.Length && fieldInk.All(count => count > 20),
                "All four fields of each added row must print.");
        }
    }

    private static void CheckPrintAppearance(BitmapSource expected, BitmapSource actual)
    {
        Require(expected.PixelWidth == actual.PixelWidth && expected.PixelHeight == actual.PixelHeight,
            "Outlining changed the printed page dimensions.");
        var stride = expected.PixelWidth * 4;
        var before = new byte[stride * expected.PixelHeight];
        var after = new byte[before.Length];
        expected.CopyPixels(before, stride, 0);
        actual.CopyPixels(after, stride, 0);
        long difference = 0;
        for (var i = 0; i < before.Length; i += 4)
            difference += Math.Abs(before[i] - after[i]) + Math.Abs(before[i + 1] - after[i + 1]) + Math.Abs(before[i + 2] - after[i + 2]);
        // Text hinting can change slightly when glyphs become outlines. The
        // overall image must still match, including clips, margins and RTL.
        var averageDifference = (double)difference / (expected.PixelWidth * expected.PixelHeight * 3);
        Require(averageDifference < 2, $"Outlining moved or lost printed content (mean pixel difference {averageDifference:F3}).");
    }

    private static void CheckExcelPrinting(string output)
    {
        var path = Path.Combine(output, "delivery-print.xlsx");
        var service = new ExcelReportService();
        service.Export(new DeliveryReport
        {
            ReportDate = new DateTime(2026, 8, 4),
            Number = 137,
            Lines = new List<ReportLine>
            {
                new() { ProductCode = "KA-F08-A10-W20", LabNo = 80, Quantity = 78, Unit = "جامبو ۲۵ کیسه" },
            },
        }, path);
        var original = File.ReadAllBytes(path);
        var temporaryCount = Directory.GetFiles(output, "delivery-print.xlsx.*.tmp").Length;
        try
        {
            service.Export(new DeliveryReport
            {
                Lines = new() { new ReportLine { ProductCode = "invalid\u0001" } },
            }, path);
            throw new InvalidOperationException("An invalid XML character should fail the export.");
        }
        catch (ArgumentException)
        {
            Require(original.SequenceEqual(File.ReadAllBytes(path))
                && Directory.GetFiles(output, "delivery-print.xlsx.*.tmp").Length == temporaryCount,
                "A failed export must preserve the previous workbook and clean up its staging file.");
        }

        using var archive = ZipFile.OpenRead(path);
        using var stream = archive.GetEntry("xl/worksheets/sheet1.xml")!.Open();
        var root = XDocument.Load(stream).Root!;
        XNamespace main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        XNamespace relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        Require((string?)root.Element(main + "sheetPr")?.Element(main + "pageSetUpPr")?.Attribute("fitToPage") == "1",
            "Excel must enable fit-to-page mode.");
        var setup = root.Element(main + "pageSetup")!;
        Require((string?)setup.Attribute("fitToWidth") == "1" && (string?)setup.Attribute("fitToHeight") == "1",
            "Excel must fit the full voucher onto one page.");
        Require((string?)setup.Attribute("paperSize") == "11" && (string?)setup.Attribute("orientation") == "landscape",
            "Excel must request A5 landscape.");
        Require(setup.Attribute("scale") is null && setup.Attribute(relationships + "id") is null,
            "Cached printer settings or fixed enlargement must not override Excel's fit.");
        var margins = root.Element(main + "pageMargins")!;
        foreach (var side in new[] { "left", "right", "top", "bottom" })
            Require((double)margins.Attribute(side)! >= 0.19, "Excel margins must protect the outer rules.");
        var row = root.Element(main + "sheetData")!.Elements(main + "row").Single(r => (string?)r.Attribute("r") == "4");
        Require(row.Elements(main + "c").Single(c => (string?)c.Attribute("r") == "E4").Element(main + "v")?.Value == "78",
            "Print fitting must preserve the exported delivery values.");
        Require(archive.GetEntry("xl/drawings/drawing1.xml") is not null, "Print fitting must preserve the report artwork.");
    }

    private static void CheckTypography()
    {
        var sheet = Voucher();
        foreach (var (resource, expectedName) in new[] { ("FormFont", "B Zar"), ("HeaderFont", "B Nazanin") })
        {
            var family = (FontFamily)sheet.FindResource(resource);
            foreach (var weight in new[] { FontWeights.Normal, FontWeights.Bold })
            {
                var face = new Typeface(family, FontStyles.Normal, weight, FontStretches.Normal);
                Require(face.TryGetGlyphTypeface(out var glyph), $"{expectedName} {weight}: font did not resolve.");
                Require(glyph.FamilyNames.Values.Contains(expectedName), $"{expectedName} {weight}: a fallback font was used.");
                Require(glyph.FontUri.OriginalString.Contains(";component/Assets/Fonts/", StringComparison.OrdinalIgnoreCase),
                    $"{expectedName} {weight}: the font must load from the app's resources.");
                Require(glyph.CharacterToGlyphMap.ContainsKey('ش') && glyph.CharacterToGlyphMap.ContainsKey('۷'),
                    $"{expectedName} {weight}: Persian letters or digits are missing.");
            }
        }
    }

    private static void Layout(FrameworkElement element)
    {
        var size = new Size(element.Width, element.Height);
        element.Measure(size);
        element.Arrange(new Rect(size));
        element.UpdateLayout();
    }

    private static RenderTargetBitmap Render(FrameworkElement element, double dpi = 120)
    {
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(element.Width * dpi / 96), (int)Math.Ceiling(element.Height * dpi / 96), dpi, dpi, PixelFormats.Pbgra32);
        // Printing has a transparent page host. Composite it onto paper for QA.
        var visual = new DrawingVisual();
        using (var drawing = visual.RenderOpen())
        {
            drawing.DrawRectangle(Brushes.White, null, new Rect(element.RenderSize));
        }
        bitmap.Render(visual);
        bitmap.Render(element);
        return bitmap;
    }

    private static void Save(BitmapSource bitmap, string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
