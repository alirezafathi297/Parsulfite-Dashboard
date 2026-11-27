using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Xml.Linq;
using ParSulfiteDashboard.Controls;
using ParSulfiteDashboard.Models;
using ParSulfiteDashboard.Services;
using ParSulfiteDashboard.Views;

internal static class MetabisulfiteEntryChecks
{
    public static DeliveryEntryView Run(string output)
    {
        var view = NewView();
        var add = (Button)view.FindName("AddMetabisulfiteRowButton");
        var apply = (Button)view.FindName("AddMetabisulfiteToSheetButton");
        var list = (ItemsControl)view.FindName("LinesList");
        var lab = (TextBox)view.FindName("LabNoBox");
        var products = new[] { "متابی سولفیت سدیم گرید یک", "متابی سولفیت سدیم گرید سه", "سولفیت سدیم گرید یک", "سولفیت سدیم گرید سه", "بی سولفیت مایع", "سولفات سدیم سبک(فروش)" };
        var units = new[] { "کیلوگرم", "کیسه 20kg", "بشکه 200 کیلویی", "جامبو یک تنی", "جامبو 25 کیسه" };
        Require(Rows(view).Single().Code.Items.Cast<string>().SequenceEqual(products)
            && Rows(view)[0].Unit.Items.Cast<string>().SequenceEqual(units)
            && !Rows(view)[0].Code.IsEditable && !Rows(view)[0].Unit.IsEditable,
            "New metabisulfite inputs must offer the six products and five units.");
        Require(!apply.IsEnabled && !lab.IsEnabled && lab.Text.Length == 0
            && ((ContentControl)view.FindName("MetabisulfiteLabNoSlot")).Content == lab,
            "Lab.No must remain visible, blank and inactive; empty rows must not transfer.");
        var first = Rows(view)[0];
        Require(first.Unit.SelectedItem as string == "کیسه 20kg", "A new metabisulfite row must recommend a 20 kg bag.");
        foreach (var product in products)
        {
            first.Code.SelectedItem = product;
            var expected = product == "بی سولفیت مایع" ? "بشکه 200 کیلویی"
                : product == "سولفات سدیم سبک(فروش)" ? "کیلوگرم" : "کیسه 20kg";
            Require(first.Unit.SelectedItem as string == expected, "Changing any of the six products must suggest its requested unit.");
        }
        first.Code.SelectedItem = products[4];
        first.Unit.SelectedItem = "جامبو یک تنی";
        first.Quantity.Text = "۲";
        Require(first.Unit.SelectedItem as string == "جامبو یک تنی", "Typing a quantity must retain a manually chosen unit.");
        first.Quantity.Clear();
        first.Code.SelectedItem = products[0];
        while (Rows(view).Count < 6) Add(view);
        Require(Rows(view).Select(row => row.Unit.SelectedItem as string)
            .SequenceEqual(new[] { "کیسه 20kg", "کیسه 20kg", "کیسه 20kg", "کیسه 20kg", "بشکه 200 کیلویی", "کیلوگرم" }),
            "Added rows must start with the recommendation for their automatically selected product.");
        for (var index = 0; index < 6; index++)
        {
            var row = Rows(view)[index];
            row.Code.SelectedItem = products[index];
            row.Unit.SelectedItem = units[index % units.Length];
            row.Quantity.Text = (index + 10).ToString();
        }
        Require(list.Items.Count == 0 && TryReport(view, out var pending) && pending!.Lines.Count == 6
            && pending.Lines.All(line => line.LabNo == 0)
            && pending.Lines.Select(line => line.ProductCode).SequenceEqual(products),
            "Pending metabisulfite rows must export once, in entry order, without weight suffixes or required lab numbers.");
        Require(!TryReport(view, out _, sheetOnly: true), "Pending metabisulfite rows must be transferred before printing.");
        var categories = (ComboBox)view.FindName("CategoryBox");
        categories.SelectedIndex = 0;
        Require(lab.IsEnabled && lab.Text.Length > 0, "Other categories must keep their active Lab.No field.");
        categories.SelectedIndex = 1;
        categories.SelectedIndex = 2;
        Require(Rows(view).Select(row => row.Quantity.Text).SequenceEqual(Enumerable.Range(10, 6).Select(value => value.ToString()))
            && !lab.IsEnabled && lab.Text.Length == 0,
            "Category changes must preserve every metabisulfite input and restore its unused Lab.No state.");
        Click(apply);
        var built = Build(view);
        Require(list.Items.Count == 6 && built.Lines.Count == 6 && built.Lines.All(line => line.LabNo == 0)
            && Rows(view).All(row => row.Quantity.Text.Length == 0)
            && built.Lines.Select(line => line.Unit).SequenceEqual(Enumerable.Range(0, 6).Select(index => units[index % units.Length])),
            "Transfer must add all six products and clear only their quantities.");
        CheckOutput(view, built, output);
        Rows(view)[0].Quantity.Text = "۹";
        Edit(view, 1);
        Require(list.Items.Count == 5 && Rows(view)[0].Quantity.Text == "۹" && Rows(view)[1].Quantity.Text == "۱۱",
            "Editing a sheet line must use an empty input without overwriting another pending quantity.");
        Rows(view)[1].Quantity.Text = "0";
        Click(apply);
        Require(list.Items.Count == 5 && !TryReport(view, out _) && Rows(view)[0].Quantity.Text == "۹",
            "An invalid quantity must stop transfer/export without dropping the other pending rows.");
        Add(view);
        Require(Rows(view).Count == 7 && !add.IsEnabled, "Metabisulfite input rows must stop at seven.");
        Click(Rows(view)[^1].Remove);
        Require(Rows(view).Count == 6 && add.IsEnabled && list.Items.Count == 5,
            "Removing an input row must leave the sheet unchanged and permit another input row.");

        var full = NewView();
        while (Rows(full).Count < 7) Add(full);
        foreach (var row in Rows(full)) row.Quantity.Text = "۱";
        Click((Button)full.FindName("AddMetabisulfiteToSheetButton"));
        Rows(full)[0].Quantity.Text = "۲";
        Click((Button)full.FindName("AddMetabisulfiteToSheetButton"));
        Require(((ItemsControl)full.FindName("LinesList")).Items.Count == 7 && Rows(full)[0].Quantity.Text == "۲",
            "A full fixed-size sheet must reject extra transfers without losing pending input.");
        CheckImports();

        var example = NewView();
        Rows(example)[0].Quantity.Text = "۱۲۰۰";
        Add(example);
        Rows(example)[1].Code.SelectedItem = products[5];
        Rows(example)[1].Quantity.Text = "۴";
        Rows(example)[1].Unit.SelectedItem = units[3];
        return example;
    }

    private static void CheckOutput(DeliveryEntryView view, DeliveryReport report, string output)
    {
        view.Width = 1400; view.Height = 1000;
        view.Measure(new Size(view.Width, view.Height));
        view.Arrange(new Rect(0, 0, view.Width, view.Height));
        view.UpdateLayout();
        var voucher = (DeliveryVoucherPage)view.FindName("PreviewVoucher");
        var data = (Grid)voucher.FindName("DataRows");
        var labs = data.Children.OfType<Border>().Where(border => Grid.GetColumn(border) == 0).Select(border => border.Child).OfType<TextBox>();
        Require(labs.All(box => box.IsReadOnly && box.Text.Length == 0), "Preview Lab.No cells must be blank and inactive for new metabisulfite reports.");
        var codes = data.Children.OfType<Border>().Where(border => Grid.GetColumn(border) == 4).Select(border => border.Child).OfType<TextBox>().Take(6);
        foreach (var box in codes)
        {
            var text = new FormattedText(box.Text, CultureInfo.GetCultureInfo("fa-IR"), box.FlowDirection,
                new Typeface(box.FontFamily, box.FontStyle, box.FontWeight, box.FontStretch), box.FontSize, Brushes.Black,
                VisualTreeHelper.GetDpi(box).PixelsPerDip);
            Require(box.FlowDirection == FlowDirection.RightToLeft && box.FontFamily.Source.Contains("B Zar")
                && text.WidthIncludingTrailingWhitespace <= box.ActualWidth - box.Padding.Left - box.Padding.Right,
                "Every full Persian product name must fit its printed description cell and read right to left.");
        }
        Require(!new DeliveryHistoryItem(report).DetailText.Contains("Lab.No"), "History must not display Lab.No zero for a report without lab numbers.");
        var path = Path.Combine(output, "metabisulfite.xlsx");
        new ExcelReportService().Export(report, path);
        using var archive = ZipFile.OpenRead(path);
        XDocument Read(string part) { using var stream = archive.GetEntry(part)!.Open(); return XDocument.Load(stream); }
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        var sheet = Read("xl/worksheets/sheet1.xml");
        var styles = Read("xl/styles.xml");
        for (var index = 0; index < 6; index++)
        {
            var row = index + 4;
            var labCell = sheet.Descendants(ns + "c").Single(cell => (string?)cell.Attribute("r") == $"B{row}");
            var code = sheet.Descendants(ns + "c").Single(cell => (string?)cell.Attribute("r") == $"F{row}");
            Require(!labCell.Elements().Any() && code.Descendants(ns + "t").Single().Value == report.Lines[index].ProductCode,
                "Excel must preserve the full product names and leave unused Lab.No cells empty.");
            var format = styles.Root!.Element(ns + "cellXfs")!.Elements(ns + "xf").ElementAt((int)code.Attribute("s")!);
            var font = styles.Root.Element(ns + "fonts")!.Elements(ns + "font").ElementAt((int)format.Attribute("fontId")!);
            Require((string?)font.Element(ns + "name")?.Attribute("val") == "B Zar"
                && (string?)format.Element(ns + "alignment")?.Attribute("readingOrder") == "2"
                && (string?)format.Element(ns + "alignment")?.Attribute("shrinkToFit") == "1",
                "Excel's Persian descriptions must use the form font, RTL alignment and fitting.");
        }
    }

    private static void CheckImports()
    {
        var saved = new DeliveryReport
        {
            Category = ProductCategory.Metabisulfite, ReportDate = DateTime.Today.AddDays(-1), Number = 42,
            Lines = new() { new ReportLine { Category = ProductCategory.Metabisulfite, ProductCode = "SMBS", Quantity = 25, Unit = "جامبو فله ای", LabNo = 55 } },
        };
        var store = DeliveryTestData.Store(saved);
        var before = JsonSerializer.Serialize(store.GetReports());
        var entry = new DeliveryEntryView(store);
        ((ComboBox)entry.FindName("CategoryBox")).SelectedIndex = 2;
        Add(entry);
        Rows(entry)[1].Quantity.Text = "۹";
        void Apply(DeliveryReport draft) => typeof(DeliveryEntryView).GetMethod("ApplyHistoryImport", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(entry, new object[] { draft });
        Apply(DeliveryReportImport.CreateDraft(saved, store, false, DateTime.Today));
        Require(Build(entry).Lines.Single().LabNo == 55 && Rows(entry).All(row => row.Quantity.Text.Length == 0),
            "Original history imports must preserve saved Lab.No and clear all target pending quantities.");
        var today = DeliveryReportImport.CreateDraft(saved, store, true, DateTime.Today);
        Apply(today);
        var imported = Build(entry);
        Require(today.Lines.Single().LabNo == 0 && imported.Lines.Single().LabNo == 0
            && imported.Lines.Single().ProductCode == "SMBS" && ((TextBox)entry.FindName("LabNoBox")).Text.Length == 0
            && JsonSerializer.Serialize(store.GetReports()) == before,
            "Today imports must leave metabisulfite Lab.No unused and keep saved history intact.");
        Edit(entry, 0);
        Require(Rows(entry).Any(row => row.Code.SelectedItem as string == "SMBS" && row.Unit.SelectedItem as string == "جامبو یک تنی"),
            "Reusing an older report must retain its product and offer the replacement jumbo unit.");

        var liquid = new DeliveryReport
        {
            Category = ProductCategory.Metabisulfite, ReportDate = DateTime.Today,
            Lines = new() { new ReportLine { Category = ProductCategory.Metabisulfite, ProductCode = "بی سولفیت مایع", Unit = "کیلوگرم", Quantity = 200 } },
        };
        Apply(liquid);
        Require(Rows(entry).Any(row => row.Code.SelectedItem as string == "بی سولفیت مایع" && row.Unit.SelectedItem as string == "کیلوگرم")
            && Build(entry).Lines.Single().Unit == "کیلوگرم",
            "Loading a saved non-default unit must preserve it instead of replacing it with the new recommendation.");
    }

    private sealed record EntryRow(ComboBox Code, TextBox Quantity, ComboBox Unit, Button Remove);
    private static List<EntryRow> Rows(DeliveryEntryView view) => ((StackPanel)view.FindName("MetabisulfiteRows")).Children.OfType<Border>().Skip(1).Select(border =>
    {
        var grid = (Grid)border.Child;
        T Cell<T>(int column) where T : UIElement => grid.Children.OfType<T>().Single(child => Grid.GetColumn(child) == column);
        return new EntryRow(Cell<ComboBox>(0), Cell<TextBox>(2), Cell<ComboBox>(4), Cell<Button>(6));
    }).ToList();
    private static DeliveryEntryView NewView() { var view = new DeliveryEntryView(DeliveryTestData.Store()); ((ComboBox)view.FindName("CategoryBox")).SelectedIndex = 2; return view; }
    private static void Add(DeliveryEntryView view) { Click((Button)view.FindName("AddMetabisulfiteRowButton")); foreach (var row in Rows(view)) row.Code.IsDropDownOpen = false; }
    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    private static void Edit(DeliveryEntryView view, int index) => typeof(DeliveryEntryView).GetMethod("EditLine_Click", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(view, new object[] { new Button { Tag = index }, new RoutedEventArgs(Button.ClickEvent) });
    private static bool TryReport(DeliveryEntryView view, out DeliveryReport? report, bool sheetOnly = false)
    {
        object?[] args = { null, null, sheetOnly };
        var valid = (bool)typeof(DeliveryEntryView).GetMethod("TryBuildReport", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(view, args)!;
        report = args[0] as DeliveryReport;
        return valid;
    }
    private static DeliveryReport Build(DeliveryEntryView view) { Require(TryReport(view, out var report), "The metabisulfite report must build without a lab number."); return report!; }
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
