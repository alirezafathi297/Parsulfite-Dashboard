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
/// column widths, printer settings — is carried over byte for byte.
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

    /// <summary>English Metric Units per pixel at 96 dpi.</summary>
    private const int EmuPerPixel = 9525;
    private const int SignatureHeightPx = 40;

    // Column letters of the template layout.
    private const string ColLabNo = "B";
    private const string ColNote = "C";
    private const string ColUnit = "D";
    private const string ColQuantity = "E";
    private const string ColDescription = "F";

    /// <summary>Data columns whose formatting is normalised across blocks.</summary>
    private static readonly string[] StyledColumns = { "B", "C", "D", "E", "F", "G", "H" };

    private sealed record SignaturePlacement(byte[] Png, int Column0, int Row0);

    public void Export(
        IEnumerable<IGrouping<ProductCategory, SubmissionRecord>> vouchers,
        DateTime reportDate,
        string filePath)
    {
        var blocks = vouchers.Take(BlocksInTemplate).ToList();

        File.WriteAllBytes(filePath, ReadTemplate());

        using var archive = ZipFile.Open(filePath, ZipArchiveMode.Update);

        var signatures = FillSheet(archive, blocks);
        SetPrintArea(archive, Math.Max(blocks.Count, 1) * BlockHeight);
        PatchDrawing(archive, reportDate, blocks.Count, signatures);
    }

    private static byte[] ReadTemplate()
    {
        var resource = Application.GetResourceStream(new Uri(TemplateUri, UriKind.Absolute))
            ?? throw new FileNotFoundException("قالب گزارش اکسل در برنامه یافت نشد.");

        using var stream = resource.Stream;
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    private static List<SignaturePlacement> FillSheet(
        ZipArchive archive, List<IGrouping<ProductCategory, SubmissionRecord>> blocks)
    {
        var signatures = new List<SignaturePlacement>();

        var entry = archive.GetEntry(SheetPart)
            ?? throw new InvalidDataException("قالب اکسل ساختار مورد انتظار را ندارد.");

        var document = XDocument.Parse(ReadEntry(entry));
        var sheetData = document.Root!.Element(Main + "sheetData")!;

        for (var b = 0; b < BlocksInTemplate; b++)
        {
            var top = 1 + b * BlockHeight;
            var entries = b < blocks.Count ? blocks[b].ToList() : new List<SubmissionRecord>();

            for (var i = 0; i < RowsPerVoucher; i++)
            {
                var row = top + 3 + i;

                // Every voucher block reuses the first block's formatting, so the
                // one template block styled for Persian product names does not
                // render this app's Latin codes in a different font.
                if (b > 0) CopyRowStyles(sheetData, 4 + i, row);

                foreach (var column in new[] { ColLabNo, ColNote, ColUnit, ColQuantity, ColDescription })
                    ClearCell(sheetData, column + row);

                if (i >= entries.Count) continue;

                var record = entries[i];
                SetNumber(sheetData, ColLabNo + row, record.LabNo);
                SetText(sheetData, ColUnit + row, record.Unit);
                SetNumber(sheetData, ColQuantity + row, record.Quantity);
                SetText(sheetData, ColDescription + row, record.ProductCode);
            }

            EnsureDescriptionMerges(document, top);

            if (entries.FirstOrDefault() is { } first)
                CollectSignatures(signatures, top, first);
        }

        WriteEntry(archive, SheetPart, document.ToString(SaveOptions.DisableFormatting));
        return signatures;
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

    private static void CollectSignatures(List<SignaturePlacement> target, int top, SubmissionRecord entry)
    {
        // Anchors are zero-based; signatures sit in the row under the labels.
        var row0 = top + 10;

        Add(entry.ProductionDelivererSignaturePng, 7); // H
        Add(entry.WarehouseReceiverSignaturePng, 4);   // E
        Add(entry.LabOfficerSignaturePng, 1);          // B

        void Add(byte[]? png, int column0)
        {
            if (png is { Length: > 0 })
                target.Add(new SignaturePlacement(png, column0, row0));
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

    /// <summary>
    /// Sets the شماره / تاریخ shapes (rounded rectangles in the drawing, not
    /// cells) and appends the signature images.
    /// </summary>
    private static void PatchDrawing(
        ZipArchive archive, DateTime reportDate, int usedBlocks, List<SignaturePlacement> signatures)
    {
        var drawing = archive.GetEntry(DrawingPart);
        var rels = archive.GetEntry(DrawingRelsPart);
        if (drawing is null || rels is null) return;

        var drawingXml = SetHeaderShapeText(ReadEntry(drawing), reportDate, usedBlocks);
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
    private static string SetHeaderShapeText(string xml, DateTime reportDate, int usedBlocks)
    {
        var date = PersianDigits.ToPersian(FormatPersianDate(reportDate));
        var index = 0;

        return Regex.Replace(xml, "<a:t>.*?</a:t>", _ =>
        {
            var block = index / 2;
            var isDate = index % 2 == 1;
            index++;

            if (block >= usedBlocks) return "<a:t></a:t>";

            // شماره is a pre-printed serial the app does not track, so it is
            // blanked for hand-filling rather than left showing template data.
            return isDate ? $"<a:t>{date}</a:t>" : "<a:t></a:t>";
        }, RegexOptions.Singleline);
    }

    private static string BuildAnchor(SignaturePlacement placement, string relationshipId, int shapeId)
    {
        var (width, height) = ReadPngSize(placement.Png);
        var scale = height > 0 ? SignatureHeightPx / (double)height : 1;

        var cx = (long)Math.Round(width * scale) * EmuPerPixel;
        var cy = (long)SignatureHeightPx * EmuPerPixel;

        return "<xdr:oneCellAnchor>" +
               "<xdr:from>" +
               $"<xdr:col>{placement.Column0}</xdr:col><xdr:colOff>{6 * EmuPerPixel}</xdr:colOff>" +
               $"<xdr:row>{placement.Row0}</xdr:row><xdr:rowOff>{2 * EmuPerPixel}</xdr:rowOff>" +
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
