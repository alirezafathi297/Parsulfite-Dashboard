using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Xml.Linq;
using ParSulfiteDashboard.Models;
using ParSulfiteDashboard.Utils;

namespace ParSulfiteDashboard.Services;

/// <summary>
/// Produces the daily delivery report by filling the company's own workbook
/// (form WAH-FO-21) in place, editing only the cell values and the header
/// shapes inside the .xlsx package. Everything else — logos, borders, fonts,
/// column widths — is carried over byte for byte. Printing is fitted onto
/// one A5 landscape page with safe margins for a physical printer.
///
/// Deliberately does not use a spreadsheet library: round-tripping this
/// template through ClosedXML rewrites its drawing part and loses one of the
/// four logos.
/// </summary>
public class ExcelReportService
{
    private const string TemplateUri = "pack://application:,,,/Assets/report-template.xlsx";
    private const string SheetPart = "xl/worksheets/sheet1.xml";
    private const string WorkbookPart = "xl/workbook.xml";
    private const string DrawingPart = "xl/drawings/drawing1.xml";
    private const string DrawingRelsPart = "xl/drawings/_rels/drawing1.xml.rels";

    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private const int BlockHeight = 14;
    private const int BlocksInTemplate = 4;
    private const int RowsPerVoucher = 7;

    /// <summary>The template's first data row — the one formatted to print.</summary>
    private const int FirstDataRow = 4;

    /// <summary>English Metric Units per pixel at 96 dpi.</summary>
    private const int EmuPerPixel = 9525;

    // Column letters of the template layout.
    private const string ColLabNo = "B";
    private const string ColNote = "C";
    private const string ColUnit = "D";
    private const string ColQuantity = "E";
    private const string ColDescription = "F";

    /// <summary>Data columns whose formatting is normalised across blocks.</summary>
    private static readonly string[] StyledColumns = { "B", "C", "D", "E", "F", "G", "H" };

    /// <summary>
    /// Where a signature goes: a zero-based cell, a pixel offset into it, and
    /// the width to draw it at — its height follows from the artwork's shape.
    /// </summary>
    private sealed record SignaturePlacement(
        byte[] Png, int Column0, int OffsetXPx, int Row0, int OffsetYPx, int WidthPx);

    /// <summary>
    /// Writes one report as one voucher: the template's first block carries it,
    /// and the print area is cut down to that block alone.
    /// </summary>
    public void Export(DeliveryReport report, string filePath)
    {
        var template = ReadResource(TemplateUri)
            ?? throw new FileNotFoundException("قالب گزارش اکسل در برنامه یافت نشد.");
        var destination = Path.GetFullPath(filePath);
        var temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temporary, template);
            using (var archive = ZipFile.Open(temporary, ZipArchiveMode.Update))
            {
                var signatures = FillSheet(archive, report);
                SetPrintArea(archive, BlockHeight);
                ConfigureVoucherPrinting(archive);
                PatchDrawing(archive, report.ReportDate, report.Number, 1, signatures);
            }
            File.Move(temporary, destination, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    /// <summary>Bytes of a resource compiled into the app, or null when it is missing.</summary>
    private static byte[]? ReadResource(string uri)
    {
        try
        {
            var resource = Application.GetResourceStream(new Uri(uri, UriKind.Absolute));
            if (resource is null) return null;

            using var stream = resource.Stream;
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            return buffer.ToArray();
        }
        catch (IOException)
        {
            // A signature whose artwork has not been added to Assets/ yet.
            return null;
        }
    }

    private static List<SignaturePlacement> FillSheet(ZipArchive archive, DeliveryReport report)
    {
        var signatures = new List<SignaturePlacement>();

        var entry = archive.GetEntry(SheetPart)
            ?? throw new InvalidDataException("قالب اکسل ساختار مورد انتظار را ندارد.");

        var document = XDocument.Parse(ReadEntry(entry));
        var sheetData = document.Root!.Element(Main + "sheetData")!;

        for (var b = 0; b < BlocksInTemplate; b++)
        {
            var top = 1 + b * BlockHeight;

            // The report goes in the first block; the rest are cleared of the
            // template's sample rows and fall outside the print area.
            var entries = b == 0 ? report.PositionedLines().ToDictionary(item => item.Row, item => item.Line)
                : new Dictionary<int, ReportLine>();

            for (var i = 0; i < RowsPerVoucher; i++)
            {
                var row = top + 3 + i;

                // Every data row takes the first one's formatting. The template
                // hides its sample rows by setting rows 2–4 of each block in
                // white text, so a line written there prints white on white;
                // and one block is styled for Persian product names that would
                // render this app's Latin codes in a different font.
                if (row != FirstDataRow) CopyRowStyles(sheetData, FirstDataRow, row);

                foreach (var column in new[] { ColLabNo, ColNote, ColUnit, ColQuantity, ColDescription })
                    ClearCell(sheetData, column + row);

                if (!entries.TryGetValue(i, out var record)) continue;
                if (record.LabNo > 0) SetNumber(sheetData, ColLabNo + row, record.LabNo);
                SetText(sheetData, ColUnit + row, record.Unit);
                SetNumber(sheetData, ColQuantity + row, record.Quantity);
                SetText(sheetData, ColDescription + row, record.ProductCode);
            }

            EnsureDescriptionMerges(document, top);

            if (b == 0) CollectSignatures(signatures, top, report);
        }

        ApplyPersianDescriptionStyle(archive, sheetData, report);
        FitToOnePage(document);

        WriteEntry(archive, SheetPart, document.ToString(SaveOptions.DisableFormatting));
        return signatures;
    }

    private static void ApplyPersianDescriptionStyle(ZipArchive archive, XElement sheetData, DeliveryReport report)
    {
        var rows = report.PositionedLines().Select(item => (line: item.Line, row: FirstDataRow + item.Row))
            .Where(item => item.line.ProductCode.Any(character => character is >= '\u0600' and <= '\u06FF')).ToList();
        if (rows.Count == 0) return;
        var entry = archive.GetEntry("xl/styles.xml") ?? throw new InvalidDataException("قالب اکسل فاقد قالب‌بندی است.");
        var styles = XDocument.Parse(ReadEntry(entry));
        var fonts = styles.Root!.Element(Main + "fonts")!;
        var formats = styles.Root.Element(Main + "cellXfs")!;
        var baseIndex = (int?)FindCell(sheetData, ColDescription + FirstDataRow)?.Attribute("s") ?? 0;
        var format = new XElement(formats.Elements(Main + "xf").ElementAt(baseIndex));
        var fontIndex = fonts.Elements(Main + "font").Count();
        fonts.Add(new XElement(Main + "font", new XElement(Main + "b"), new XElement(Main + "sz", new XAttribute("val", 20)),
            new XElement(Main + "color", new XAttribute("rgb", "FF000000")),
            new XElement(Main + "name", new XAttribute("val", "B Zar")), new XElement(Main + "charset", new XAttribute("val", 178))));
        fonts.SetAttributeValue("count", fontIndex + 1);
        format.SetAttributeValue("fontId", fontIndex);
        format.SetAttributeValue("applyFont", 1);
        format.SetAttributeValue("applyAlignment", 1);
        format.Element(Main + "alignment")?.Remove();
        format.Add(new XElement(Main + "alignment", new XAttribute("horizontal", "right"), new XAttribute("vertical", "center"),
            new XAttribute("readingOrder", 2), new XAttribute("shrinkToFit", 1)));
        var styleIndex = formats.Elements(Main + "xf").Count();
        formats.Add(format);
        formats.SetAttributeValue("count", styleIndex + 1);
        foreach (var item in rows) FindCell(sheetData, ColDescription + item.row)?.SetAttributeValue("s", styleIndex);
        WriteEntry(archive, "xl/styles.xml", styles.ToString(SaveOptions.DisableFormatting));
    }

    /// <summary>
    /// Scales the voucher onto a single page. The template prints at 100%, and
    /// its columns come out wider than an A5 sheet under the fonts this machine
    /// has, which pushes ردیف — and the شماره/تاریخ labels — onto a second page.
    /// </summary>
    private static void FitToOnePage(XDocument document)
    {
        var root = document.Root!;

        // sheetPr has to be the worksheet's first child.
        var sheetPr = root.Element(Main + "sheetPr");
        if (sheetPr is null)
        {
            sheetPr = new XElement(Main + "sheetPr");
            root.AddFirst(sheetPr);
        }

        var setUp = sheetPr.Element(Main + "pageSetUpPr");
        if (setUp is null)
        {
            setUp = new XElement(Main + "pageSetUpPr");
            sheetPr.Add(setUp);
        }

        setUp.SetAttributeValue("fitToPage", 1);

        var pageSetup = root.Element(Main + "pageSetup");
        pageSetup?.SetAttributeValue("fitToWidth", 1);
        pageSetup?.SetAttributeValue("fitToHeight", 1);
    }

    private static XElement? FindCell(XElement sheetData, string reference)
    {
        var rowNumber = int.Parse(Regex.Match(reference, @"\d+").Value);
        var row = sheetData.Elements(Main + "row")
            .FirstOrDefault(r => (string?)r.Attribute("r") == rowNumber.ToString());

        return row?.Elements(Main + "c")
            .FirstOrDefault(c => (string?)c.Attribute("r") == reference);
    }

    private static void ClearCell(XElement sheetData, string reference)
    {
        var cell = FindCell(sheetData, reference);
        if (cell is null) return;

        cell.Attribute("t")?.Remove();
        cell.RemoveNodes();
    }

    private static void SetNumber(XElement sheetData, string reference, int value)
    {
        var cell = FindCell(sheetData, reference);
        if (cell is null) return;

        cell.Attribute("t")?.Remove();
        cell.RemoveNodes();
        cell.Add(new XElement(Main + "v", value));
    }

    /// <summary>
    /// Written as an inline string so the shared string table is left untouched.
    /// </summary>
    private static void SetText(XElement sheetData, string reference, string value)
    {
        var cell = FindCell(sheetData, reference);
        if (cell is null) return;

        cell.SetAttributeValue("t", "inlineStr");
        cell.RemoveNodes();
        cell.Add(new XElement(Main + "is", new XElement(Main + "t", value)));
    }

    private static void CopyRowStyles(XElement sheetData, int sourceRow, int targetRow)
    {
        foreach (var column in StyledColumns)
        {
            var source = FindCell(sheetData, column + sourceRow);
            var target = FindCell(sheetData, column + targetRow);
            var style = source?.Attribute("s")?.Value;

            if (target is not null && style is not null)
                target.SetAttributeValue("s", style);
        }
    }

    /// <summary>
    /// شرح spans F:H. The template merges only six of each block's seven data
    /// rows, so the seventh would otherwise render inside column F alone.
    /// </summary>
    private static void EnsureDescriptionMerges(XDocument document, int top)
    {
        var mergeCells = document.Root!.Element(Main + "mergeCells");
        if (mergeCells is null) return;

        var existing = mergeCells.Elements(Main + "mergeCell")
            .Select(m => (string?)m.Attribute("ref"))
            .ToHashSet();

        var added = 0;
        for (var i = 0; i < RowsPerVoucher; i++)
        {
            var row = top + 3 + i;
            var reference = $"F{row}:H{row}";
            if (existing.Contains(reference)) continue;

            mergeCells.Add(new XElement(Main + "mergeCell", new XAttribute("ref", reference)));
            added++;
        }

        if (added > 0)
        {
            var count = mergeCells.Elements(Main + "mergeCell").Count();
            mergeCells.SetAttributeValue("count", count);
        }
    }

    /// <summary>
    /// Places the signatures the way they fall on a signed form: large, over
    /// their box's label and rules, running out past the box. Each is anchored
    /// from the top of the label row, and its box's first column — the same
    /// spots DeliveryVoucherPage puts them on the preview.
    /// </summary>
    private static void CollectSignatures(List<SignaturePlacement> target, int top, DeliveryReport report)
    {
        // Anchors are zero-based; this is the row carrying the labels.
        var labelRow0 = top + 9;

        //  signed                              artwork                              col  x   y   width
        Add(report.LabOfficerSignature,          "signature-lab-officer.png",          0, 43, 18, 180); // A: مسئول آزمایشگاه
        Add(report.WarehouseReceiverSignature,   "signature-warehouse-receiver.png",   3,  1, 12, 175); // D: تحویل گیرنده
        Add(report.ProductionDelivererSignature, "signature-production-deliverer.png", 6, 33,  0, 100); // G: تحویل دهنده

        void Add(bool signed, string asset, int column0, int offsetX, int offsetY, int width)
        {
            if (!signed) return;

            // The artwork is fixed, so it is read straight out of the app rather
            // than kept with every report.
            if (ReadResource($"pack://application:,,,/Assets/{asset}") is { Length: > 0 } png)
                target.Add(new SignaturePlacement(png, column0, offsetX, labelRow0, offsetY, width));
        }
    }

    /// <summary>Limits printing to the blocks that actually carry data.</summary>
    private static void SetPrintArea(ZipArchive archive, int lastRow)
    {
        var entry = archive.GetEntry(WorkbookPart);
        if (entry is null) return;

        var document = XDocument.Parse(ReadEntry(entry));
        var root = document.Root!;

        root.Element(Main + "definedNames")?.Remove();

        var definedNames = new XElement(Main + "definedNames",
            new XElement(Main + "definedName",
                new XAttribute("name", "_xlnm.Print_Area"),
                new XAttribute("localSheetId", 0),
                $"Sheet1!$A$1:$I${lastRow}"));

        // Schema order: definedNames comes directly after sheets.
        root.Element(Main + "sheets")!.AddAfterSelf(definedNames);

        WriteEntry(archive, WorkbookPart, document.ToString(SaveOptions.DisableFormatting));
    }

    /// <summary>Fits the exported voucher onto one page instead of printing edge to edge.</summary>
    private static void ConfigureVoucherPrinting(ZipArchive archive)
    {
        var entry = archive.GetEntry(SheetPart)
            ?? throw new InvalidDataException("قالب اکسل ساختار مورد انتظار را ندارد.");
        var document = XDocument.Parse(ReadEntry(entry));
        var root = document.Root!;

        var sheetProperties = root.Element(Main + "sheetPr");
        if (sheetProperties is null)
        {
            sheetProperties = new XElement(Main + "sheetPr");
            root.AddFirst(sheetProperties);
        }
        var setupProperties = sheetProperties.Element(Main + "pageSetUpPr");
        if (setupProperties is null)
        {
            setupProperties = new XElement(Main + "pageSetUpPr");
            sheetProperties.Add(setupProperties);
        }
        setupProperties.SetAttributeValue("fitToPage", "1");

        // The company's template has these elements already, in schema order.
        var margins = root.Element(Main + "pageMargins")
            ?? throw new InvalidDataException("حاشیه‌های چاپ قالب اکسل یافت نشد.");
        foreach (var side in new[] { "left", "right", "top", "bottom" })
            margins.SetAttributeValue(side, "0.2"); // Inches: 5.08 mm.

        var setup = root.Element(Main + "pageSetup")
            ?? throw new InvalidDataException("تنظیمات چاپ قالب اکسل یافت نشد.");
        setup.SetAttributeValue("paperSize", "11"); // A5.
        setup.SetAttributeValue("orientation", "landscape");
        setup.SetAttributeValue("fitToWidth", "1");
        setup.SetAttributeValue("fitToHeight", "1");
        setup.Attribute("scale")?.Remove();
        // Do not reuse the template author's cached printer DEVMODE, which
        // can override paper/scaling for a different printer.
        XNamespace relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        setup.Attribute(relationships + "id")?.Remove();

        WriteEntry(archive, SheetPart, document.ToString(SaveOptions.DisableFormatting));
    }

    /// <summary>
    /// Sets the شماره / تاریخ shapes (rounded rectangles in the drawing, not
    /// cells) and appends the signature images.
    /// </summary>
    private static void PatchDrawing(
        ZipArchive archive, DateTime reportDate, int? number, int usedBlocks, List<SignaturePlacement> signatures)
    {
        var drawing = archive.GetEntry(DrawingPart);
        var rels = archive.GetEntry(DrawingRelsPart);
        if (drawing is null || rels is null) return;

        var drawingXml = SetHeaderShapeText(ReadEntry(drawing), reportDate, number, usedBlocks);
        var relsXml = ReadEntry(rels);

        if (signatures.Count > 0)
        {
            var anchors = new StringBuilder();
            var relationships = new StringBuilder();
            var nextId = NextRelationshipId(relsXml);

            for (var i = 0; i < signatures.Count; i++)
            {
                var relationshipId = $"rIdSig{nextId + i}";
                var mediaName = $"sig{nextId + i}.png";

                var media = archive.CreateEntry($"xl/media/{mediaName}");
                using (var stream = media.Open())
                    stream.Write(signatures[i].Png, 0, signatures[i].Png.Length);

                relationships.Append(
                    $"<Relationship Id=\"{relationshipId}\" " +
                    "Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/image\" " +
                    $"Target=\"../media/{mediaName}\"/>");

                anchors.Append(BuildAnchor(signatures[i], relationshipId, 5000 + i));
            }

            relsXml = relsXml.Replace("</Relationships>", relationships + "</Relationships>");
            drawingXml = drawingXml.Replace("</xdr:wsDr>", anchors + "</xdr:wsDr>");
        }

        WriteEntry(archive, DrawingPart, drawingXml);
        WriteEntry(archive, DrawingRelsPart, relsXml);
    }

    /// <summary>
    /// Every block carries two rounded rectangles — شماره then تاریخ — and they
    /// appear in the drawing in block order with one text run each.
    /// </summary>
    private static string SetHeaderShapeText(string xml, DateTime reportDate, int? number, int usedBlocks)
    {
        var date = PersianDigits.ToPersian(FormatPersianDate(reportDate));

        // A report without a شماره leaves the box blank for the pen, rather than
        // showing the template's sample number.
        var serial = number is int n ? PersianDigits.ToPersian(n.ToString()) : string.Empty;
        var index = 0;

        return Regex.Replace(xml, "<a:t>.*?</a:t>", _ =>
        {
            var block = index / 2;
            var isDate = index % 2 == 1;
            index++;

            if (block >= usedBlocks) return "<a:t></a:t>";

            return isDate ? $"<a:t>{date}</a:t>" : $"<a:t>{serial}</a:t>";
        }, RegexOptions.Singleline);
    }

    private static string BuildAnchor(SignaturePlacement placement, string relationshipId, int shapeId)
    {
        var (width, height) = ReadPngSize(placement.Png);
        var scale = width > 0 ? placement.WidthPx / (double)width : 1;

        var cx = (long)placement.WidthPx * EmuPerPixel;
        var cy = (long)Math.Round(height * scale) * EmuPerPixel;

        return "<xdr:oneCellAnchor>" +
               "<xdr:from>" +
               $"<xdr:col>{placement.Column0}</xdr:col><xdr:colOff>{(long)placement.OffsetXPx * EmuPerPixel}</xdr:colOff>" +
               $"<xdr:row>{placement.Row0}</xdr:row><xdr:rowOff>{(long)placement.OffsetYPx * EmuPerPixel}</xdr:rowOff>" +
               "</xdr:from>" +
               $"<xdr:ext cx=\"{cx}\" cy=\"{cy}\"/>" +
               "<xdr:pic>" +
               "<xdr:nvPicPr>" +
               $"<xdr:cNvPr id=\"{shapeId}\" name=\"Signature {shapeId}\"/>" +
               "<xdr:cNvPicPr><a:picLocks noChangeAspect=\"1\"/></xdr:cNvPicPr>" +
               "</xdr:nvPicPr>" +
               "<xdr:blipFill>" +
               "<a:blip xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" " +
               $"r:embed=\"{relationshipId}\"/>" +
               "<a:stretch><a:fillRect/></a:stretch>" +
               "</xdr:blipFill>" +
               "<xdr:spPr>" +
               $"<a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"{cx}\" cy=\"{cy}\"/></a:xfrm>" +
               "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>" +
               "</xdr:spPr>" +
               "</xdr:pic>" +
               "<xdr:clientData/>" +
               "</xdr:oneCellAnchor>";
    }

    /// <summary>Width/height straight from the PNG IHDR chunk — no imaging dependency.</summary>
    private static (int Width, int Height) ReadPngSize(byte[] png)
    {
        if (png.Length < 24) return (0, 0);
        return (BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16, 4)),
                BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20, 4)));
    }

    private static int NextRelationshipId(string relsXml) =>
        Regex.Matches(relsXml, "Id=\"rId(\\d+)\"")
            .Select(m => int.Parse(m.Groups[1].Value))
            .DefaultIfEmpty(0)
            .Max() + 1;

    private static string ReadEntry(ZipArchiveEntry entry)
    {
        using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static void WriteEntry(ZipArchive archive, string path, string content)
    {
        archive.GetEntry(path)?.Delete();
        var entry = archive.CreateEntry(path);
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        writer.Write(content);
    }

    private static string FormatPersianDate(DateTime date)
    {
        var calendar = new System.Globalization.PersianCalendar();
        return $"{calendar.GetYear(date)}/{calendar.GetMonth(date):00}/{calendar.GetDayOfMonth(date):00}";
    }
}
