using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Xml.Linq;
using ParSulfiteDashboard.Models;

namespace ParSulfiteDashboard.Services;

internal static class DetergentRecipeExcelExport
{
    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace OfficeRel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace PackageRel = "http://schemas.openxmlformats.org/package/2006/relationships";
    private static readonly XNamespace Types = "http://schemas.openxmlformats.org/package/2006/content-types";
    private const string SpreadsheetType = "application/vnd.openxmlformats-officedocument.spreadsheetml.";

    public static void Export(DetergentRecipeCatalog catalog, IReadOnlyList<DetergentRecipe> recipes, bool showHiddenRows, string path)
    {
        if (recipes.Count == 0) throw new ArgumentException("هیچ فرمولی انتخاب نشده است.");
        var groups = DetergentRecipeOutput.Group(recipes).ToArray();
        var styles = new Dictionary<CellStyle, int>();
        var worksheets = groups.Select(sheet => Worksheet(catalog, sheet, showHiddenRows, styles)).ToArray();
        var destination = Path.GetFullPath(path);
        var temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew))
            using (var archive = new ZipArchive(file, ZipArchiveMode.Create))
            {
                var ids = Enumerable.Range(1, groups.Length).ToArray();
                var sheets = ids.Select(id => new XElement(Main + "sheet", new XAttribute("name", $"برگه {id}"),
                    new XAttribute("sheetId", id), new XAttribute(OfficeRel + "id", $"rId{id}")));
                var printAreas = ids.Select(id => new XElement(Main + "definedName", new XAttribute("name", "_xlnm.Print_Area"),
                    new XAttribute("localSheetId", id - 1),
                    $"'برگه {id}'!$A$1:${ColumnName(groups[id - 1].Widths.Length - 1)}${catalog.RowHeights.Length}"));

                Write(archive, "[Content_Types].xml", new XElement(Types + "Types",
                    new XElement(Types + "Default", new XAttribute("Extension", "rels"),
                        new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")),
                    new XElement(Types + "Default", new XAttribute("Extension", "xml"), new XAttribute("ContentType", "application/xml")),
                    PartType("/xl/workbook.xml", "sheet.main"), PartType("/xl/styles.xml", "styles"),
                    ids.Select(id => PartType($"/xl/worksheets/sheet{id}.xml", "worksheet"))));
                Write(archive, "_rels/.rels", new XElement(PackageRel + "Relationships", Relationship(1, "officeDocument", "xl/workbook.xml")));
                Write(archive, "xl/workbook.xml", new XElement(Main + "workbook", new XAttribute(XNamespace.Xmlns + "r", OfficeRel),
                    new XElement(Main + "bookViews", new XElement(Main + "workbookView")),
                    new XElement(Main + "sheets", sheets), new XElement(Main + "definedNames", printAreas)));
                Write(archive, "xl/_rels/workbook.xml.rels", new XElement(PackageRel + "Relationships",
                    ids.Select(id => Relationship(id, "worksheet", $"worksheets/sheet{id}.xml")),
                    Relationship(groups.Length + 1, "styles", "styles.xml")));
                Write(archive, "xl/styles.xml", Styles(catalog, styles));
                for (var index = 0; index < worksheets.Length; index++)
                    Write(archive, $"xl/worksheets/sheet{index + 1}.xml", worksheets[index]);
            }
            File.Move(temporary, destination, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    private readonly record struct CellStyle(int Source, DetergentCellEdges Edges, int Format);

    private static XElement Worksheet(DetergentRecipeCatalog catalog, DetergentRecipeSheet sheet,
        bool showHiddenRows, Dictionary<CellStyle, int> styles)
    {
        var cells = new XElement?[catalog.RowHeights.Length, sheet.Widths.Length];
        var merges = new List<XElement>();
        foreach (var cell in sheet.Cells)
        {
            var first = CellName(cell.Row, cell.Column);
            var last = CellName(cell.Row + cell.RowSpan - 1, cell.Column + cell.ColumnSpan - 1);
            if (first != last) merges.Add(new XElement(Main + "mergeCell", new XAttribute("ref", $"{first}:{last}")));
            var format = NumberFormat(cell);
            var edges = cell.Edges;
            if (cell.Column % 2 == 1 || (cell.Column == sheet.Widths.Length - 1 && cell.Row >= 3))
                edges |= DetergentCellEdges.Left;

            for (var row = 0; row < cell.RowSpan; row++)
            {
                for (var column = 0; column < cell.ColumnSpan; column++)
                {
                    var anchor = row == 0 && column == 0;
                    var cellEdges = anchor ? edges : MergeEdges(edges, row, column, cell.RowSpan, cell.ColumnSpan);
                    var style = new CellStyle(cell.Style, cellEdges, anchor ? format : 0);
                    if (!styles.TryGetValue(style, out var styleId))
                    {
                        styleId = styles.Count + 1;
                        styles.Add(style, styleId);
                    }
                    var address = CellName(cell.Row + row, cell.Column + column);
                    var node = new XElement(Main + "c", new XAttribute("r", address), new XAttribute("s", styleId));
                    if (anchor && cell.Raw is { } raw)
                    {
                        if (format >= 0)
                            node.Add(new XElement(Main + "v", raw));
                        else
                            node.Add(new XAttribute("t", "inlineStr"), new XElement(Main + "is",
                                new XElement(Main + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), cell.Text)));
                    }
                    cells[cell.Row + row, cell.Column + column] = node;
                }
            }
        }

        var rows = catalog.RowHeights.Select((height, row) =>
        {
            var element = new XElement(Main + "row", new XAttribute("r", row + 1), new XAttribute("ht", height * 0.9),
                new XAttribute("customHeight", 1));
            if (!showHiddenRows && catalog.HiddenRows.Contains(row)) element.Add(new XAttribute("hidden", 1));
            for (var column = 0; column < sheet.Widths.Length; column++) element.Add(cells[row, column]);
            return element;
        });
        return new XElement(Main + "worksheet",
            new XElement(Main + "sheetPr", new XElement(Main + "pageSetUpPr", new XAttribute("fitToPage", 1))),
            new XElement(Main + "sheetViews", new XElement(Main + "sheetView", new XAttribute("workbookViewId", 0), new XAttribute("showGridLines", 0))),
            new XElement(Main + "sheetFormatPr", new XAttribute("defaultRowHeight", 15)),
            new XElement(Main + "cols", sheet.Widths.Select((width, index) => new XElement(Main + "col",
                new XAttribute("min", index + 1), new XAttribute("max", index + 1),
                new XAttribute("width", Math.Round(width / 6.7, 2)), new XAttribute("customWidth", 1)))),
            new XElement(Main + "sheetData", rows),
            merges.Count == 0 ? null : new XElement(Main + "mergeCells", new XAttribute("count", merges.Count), merges),
            new XElement(Main + "printOptions", new XAttribute("horizontalCentered", 1)),
            new XElement(Main + "pageMargins", new XAttribute("left", .25), new XAttribute("right", .25),
                new XAttribute("top", .3), new XAttribute("bottom", .3), new XAttribute("header", 0), new XAttribute("footer", 0)),
            new XElement(Main + "pageSetup", new XAttribute("paperSize", 9), new XAttribute("fitToWidth", 1),
                new XAttribute("fitToHeight", 1), new XAttribute("orientation", sheet.Widths.Length > 3 ? "landscape" : "portrait")));
    }

    // The preview already has the worksheet's displayed precision. Keep the raw
    // number editable and use Excel formatting for the displayed decimal places.
    private static int NumberFormat(DetergentSheetCell cell)
    {
        if (cell.Row < 6 || !decimal.TryParse(cell.Raw, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
            return -1;
        var separator = cell.Text.IndexOf('/');
        return separator >= 0 ? 164 + cell.Text.Length - separator - 1
            : cell.Text.Contains('.') || cell.Text.Contains("e", StringComparison.OrdinalIgnoreCase) ? 0 : 1;
    }

    private static DetergentCellEdges MergeEdges(DetergentCellEdges edges, int row, int column, int rows, int columns)
    {
        var outer = (row == 0 ? DetergentCellEdges.Top : 0) | (row == rows - 1 ? DetergentCellEdges.Bottom : 0)
            | (column == 0 ? DetergentCellEdges.Left : 0) | (column == columns - 1 ? DetergentCellEdges.Right : 0);
        return edges & outer;
    }

    private static XElement Styles(DetergentRecipeCatalog catalog, Dictionary<CellStyle, int> styles)
    {
        XElement Side(string name, int bits, DetergentCellEdges side) => (bits & (int)side) == 0
            ? new XElement(Main + name)
            : new XElement(Main + name, new XAttribute("style", "thin"),
                new XElement(Main + "color", new XAttribute("rgb", "FF000000")));

        XElement Font(string name, double size, bool bold, string color) =>
            new(Main + "font", bold ? new XElement(Main + "b") : null,
                new XElement(Main + "sz", new XAttribute("val", size)),
                new XElement(Main + "color", new XAttribute("rgb", "FF" + color[1..])),
                new XElement(Main + "name", new XAttribute("val", name)));

        XElement Fill(string pattern, string? color = null) => new(Main + "fill",
            new XElement(Main + "patternFill", new XAttribute("patternType", pattern), color is null ? null :
                new XElement(Main + "fgColor", new XAttribute("rgb", "FF" + color[1..]))));

        var usedStyles = styles.OrderBy(pair => pair.Value).Select(pair => pair.Key).ToArray();
        return new XElement(Main + "styleSheet",
            new XElement(Main + "numFmts", new XAttribute("count", 3),
                Enumerable.Range(1, 3).Select(decimals => new XElement(Main + "numFmt",
                    new XAttribute("numFmtId", 164 + decimals), new XAttribute("formatCode", "0." + new string('0', decimals))))),
            new XElement(Main + "fonts", new XAttribute("count", catalog.Styles.Length + 1), Font("Calibri", 11, false, "#000000"),
                catalog.Styles.Select(style => Font(style.Font, Math.Round(style.Size * .9, 1), style.Bold, style.Ink))),
            new XElement(Main + "fills", new XAttribute("count", catalog.Styles.Length + 2), Fill("none"), Fill("gray125"),
                catalog.Styles.Select(style => Fill("solid", style.Fill))),
            new XElement(Main + "borders", new XAttribute("count", 16), Enumerable.Range(0, 16).Select(bits =>
                new XElement(Main + "border", Side("left", bits, DetergentCellEdges.Left), Side("right", bits, DetergentCellEdges.Right),
                    Side("top", bits, DetergentCellEdges.Top), Side("bottom", bits, DetergentCellEdges.Bottom), new XElement(Main + "diagonal")))),
            new XElement(Main + "cellStyleXfs", new XAttribute("count", 1), Format(0, 0, 0, 0)),
            new XElement(Main + "cellXfs", new XAttribute("count", styles.Count + 1), Format(0, 0, 0, 0),
                usedStyles.Select(key => Format(Math.Max(0, key.Format), key.Source + 1, key.Source + 2, (int)key.Edges, catalog.Styles[key.Source]))),
            new XElement(Main + "cellStyles", new XAttribute("count", 1),
                new XElement(Main + "cellStyle", new XAttribute("name", "Normal"), new XAttribute("xfId", 0), new XAttribute("builtinId", 0))));
    }

    private static XElement Format(int number, int font, int fill, int border, DetergentCellStyle? style = null) =>
        new(Main + "xf", new XAttribute("numFmtId", number), new XAttribute("fontId", font),
            new XAttribute("fillId", fill), new XAttribute("borderId", border),
            style is null ? null : new object[]
            {
                new XAttribute("xfId", 0), new XAttribute("applyNumberFormat", 1), new XAttribute("applyAlignment", 1),
                new XAttribute("applyFont", 1), new XAttribute("applyFill", 1), new XAttribute("applyBorder", 1),
                new XElement(Main + "alignment", new XAttribute("horizontal", style.Left ? "left" : "center"),
                    new XAttribute("vertical", "center"), new XAttribute("wrapText", style.Wrap ? 1 : 0),
                    new XAttribute("shrinkToFit", style.Wrap ? 0 : 1)),
            });

    private static char ColumnName(int column) => (char)('A' + column);
    private static string CellName(int row, int column) => $"{ColumnName(column)}{row + 1}";
    private static XElement PartType(string path, string type) =>
        new(Types + "Override", new XAttribute("PartName", path), new XAttribute("ContentType", SpreadsheetType + type + "+xml"));
    private static XElement Relationship(int id, string kind, string target) =>
        new(PackageRel + "Relationship", new XAttribute("Id", $"rId{id}"),
            new XAttribute("Type", $"{OfficeRel}/{kind}"), new XAttribute("Target", target));
    private static void Write(ZipArchive archive, string path, XElement data)
    {
        using var stream = archive.CreateEntry(path).Open();
        data.Save(stream, SaveOptions.DisableFormatting);
    }
}
