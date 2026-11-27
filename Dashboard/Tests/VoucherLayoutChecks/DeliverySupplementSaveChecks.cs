using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Xml.Linq;
using ParSulfiteDashboard.Models;
using ParSulfiteDashboard.Services;
using ParSulfiteDashboard.Views;

internal static class DeliverySupplementSaveChecks
{
    public static DeliverySupplementPrintView Run(string output)
    {
        var directory = Path.Combine(output, "supplement-save-" + Guid.NewGuid().ToString("N"));
        var store = new AppDataStore(directory);
        var chronologicalLatest = Report(ProductCategory.Ravansaz, DateTime.Today, 20, "PSL-4-W25");
        store.RecordReport(chronologicalLatest);
        chronologicalLatest.SubmittedAt = DateTime.Now.AddDays(-1);
        var lastSubmitted = Report(ProductCategory.Ravansaz, DateTime.Today.AddDays(-2), 18, "PSL-1-W25");
        lastSubmitted.Lines.Add(Line(ProductCategory.Ravansaz, "PSL-2-W25"));
        store.RecordReport(lastSubmitted);
        var other = Report(ProductCategory.Shooyande, DateTime.Today, 20, "KA-F08-A10-W20");
        store.RecordReport(other);
        var deleted = Report(ProductCategory.Ravansaz, DateTime.Today, 20, "PSL-3-W25");
        store.RecordReport(deleted);
        store.RemoveReport(ProductCategory.Ravansaz, deleted.Id);
        var targetBefore = JsonSerializer.Serialize(lastSubmitted);
        var otherPath = Path.Combine(directory, "shooyande.json");
        var otherBefore = File.ReadAllBytes(otherPath);
        var path = Path.Combine(directory, "ravansaz.json");
        var before = File.ReadAllBytes(path);

        var entry = new DeliveryEntryView(store);
        var pendingGrid = (Grid)((StackPanel)entry.FindName("RavansazRows")).Children.OfType<Border>().Skip(1).First().Child;
        var pending = pendingGrid.Children.OfType<TextBox>().Single();
        pending.Text = "۹";
        Click(entry, "SupplementPrintButton");
        var panel = (DeliverySupplementPrintView)((ContentControl)entry.FindName("SupplementPrintContent")).Content;
        var guide = (DeliveryVoucherSpec)typeof(DeliverySupplementPrintView)
            .GetField("_guide", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(panel)!;
        Require(guide.Number == 18 && guide.ReportDate == lastSubmitted.ReportDate
            && guide.Rows[0].ProductCode == "PSL-1-W25" && ((Button)panel.FindName("SaveChangesButton")).IsEnabled,
            "Saving must target the last submission of this category, including a backdated report, and exclude deleted reports.");
        Click(panel, "SaveChangesButton");
        Require(before.SequenceEqual(File.ReadAllBytes(path)) && Feedback(panel).Contains("کامل کنید"),
            "Incomplete additions must not change the saved report.");

        ((ComboBox)panel.FindName("RecordCountPicker")).SelectedIndex = 1;
        Destination(panel, 0, 0);
        Enter(panel, "PSL-3", "۳۴", "۱۰۱");
        Destination(panel, 1, 6);
        Enter(panel, "PSL-4", "۵۶", "۱۰۲");
        Click(panel, "SaveChangesButton");
        var saved = Saved();
        Require(saved.Lines.Count == 3 && saved.PositionedLines().Select(item => item.Row).SequenceEqual(new[] { 0, 1, 6 })
            && saved.Lines[0].Quantity == 34 && saved.Lines[1].ProductCode == "PSL-2-W25"
            && saved.Lines[2].Quantity == 56 && saved.Id == lastSubmitted.Id
            && saved.ReportDate == lastSubmitted.ReportDate && saved.Number == 18
            && saved.SubmittedAt == lastSubmitted.SubmittedAt && saved.WarehouseReceiverSignature
            && saved.ProductionDelivererSignature && !saved.LabOfficerSignature,
            "Saving must replace selected rows, keep other rows, preserve their positions and retain the report's identity and headers.");
        Require(store.GetReports().Count == 3 && otherBefore.SequenceEqual(File.ReadAllBytes(otherPath))
            && pending.Text == "۹" && Feedback(panel).Contains("ذخیره شد"),
            "Saving must refresh history without creating a new submission or changing another category or the pending main form.");
        Click(panel, "SaveChangesButton");
        Require(Saved().Lines.Count == 3, "Repeated saves must not duplicate additions.");

        Destination(panel, 0, 4);
        ((ComboBox)panel.FindName("RecordCountPicker")).SelectedIndex = 0;
        Click(panel, "SaveChangesButton");
        saved = Saved();
        Require(saved.PositionedLines().Select(item => item.Row).SequenceEqual(new[] { 0, 1, 4 })
            && saved.Lines[0].ProductCode == "PSL-1-W25" && saved.Lines[2].Quantity == 34,
            "Resaving a moved addition or fewer records must restore the original rows and remove obsolete saved copies.");
        var reopened = new AppDataStore(directory).GetReports(ProductCategory.Ravansaz).Single(report => report.Id == lastSubmitted.Id);
        var spec = DeliveryReportOutput.VoucherSpec(reopened);
        Require(spec.Rows.Count == 5 && spec.Rows[2].ProductCode.Length == 0 && spec.Rows[3].Quantity == 0
            && spec.Rows[4].ProductCode == "PSL-3-W25" && spec.Rows[4].Quantity == 34,
            "Reopening and reprinting must preserve blank gaps and the chosen printed row.");
        var workbook = Path.Combine(directory, "saved-supplement.xlsx");
        new ExcelReportService().Export(reopened, workbook);
        using (var archive = ZipFile.OpenRead(workbook))
        using (var stream = archive.GetEntry("xl/worksheets/sheet1.xml")!.Open())
        {
            var xml = XDocument.Load(stream);
            XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            XElement Cell(string reference) => xml.Descendants(ns + "c").Single(cell => (string?)cell.Attribute("r") == reference);
            Require(Cell("F8").Value == "PSL-3-W25" && Cell("F6").Value.Length == 0 && Cell("F10").Value.Length == 0,
                "Excel exports must use persisted row positions and leave unused rows blank.");
        }

        var successful = JsonSerializer.Serialize(Saved());
        before = File.ReadAllBytes(path);
        ((TextBox)panel.FindName("QuantityInput")).Text = "۹۹";
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None)) Click(panel, "SaveChangesButton");
        Require(JsonSerializer.Serialize(Saved()) == successful && before.SequenceEqual(File.ReadAllBytes(path))
            && Feedback(panel).StartsWith("خطا در ذخیره") && !Directory.EnumerateFiles(directory, "*.tmp").Any(),
            "A failed save must roll back memory, preserve the file and keep inputs available for retry.");
        Click(panel, "SaveChangesButton");
        Require(Saved().Lines.Single(line => line.VoucherRowIndex == 4).Quantity == 99,
            "Retry after a failed save must persist the current input exactly once.");
        Click(panel, "CloseButton");
        Require(pending.Text == "۹" && ((ContentControl)entry.FindName("SupplementPrintContent")).Content is null,
            "Closing after saving must keep unfinished main-form data.");

        var empty = new DeliverySupplementPrintView(new DeliveryVoucherSpec { Category = ProductCategory.Metabisulfite }, store);
        Require(!((Button)empty.FindName("SaveChangesButton")).IsEnabled,
            "Saving must be disabled until a report has been submitted in this category.");
        store.RemoveReport(ProductCategory.Ravansaz, lastSubmitted.Id);
        Click(panel, "SaveChangesButton");
        Require(Feedback(panel).Contains("دیگر در تاریخچه موجود نیست") && store.GetReports().All(report => report.Id != lastSubmitted.Id),
            "A report removed after the panel opens must not be recreated by saving.");
        Require(targetBefore != JsonSerializer.Serialize(lastSubmitted), "The original report must have received the saved changes.");
        return new DeliverySupplementPrintView(DeliveryReportOutput.VoucherSpec(saved), new AppDataStore(directory));

        DeliveryReport Saved() => store.GetReports(ProductCategory.Ravansaz).Single(report => report.Id == lastSubmitted.Id);
    }

    private static DeliveryReport Report(ProductCategory category, DateTime date, int number, string code) => new()
    {
        Category = category, ReportDate = date, Number = number,
        WarehouseReceiverSignature = true, ProductionDelivererSignature = true,
        Lines = new() { Line(category, code) },
    };

    private static ReportLine Line(ProductCategory category, string code) => new()
    {
        Category = category, ProductCode = code, Quantity = 12, Unit = "جامبو 25 کیسه", LabNo = 80,
    };

    private static void Enter(DeliverySupplementPrintView panel, string code, string quantity, string lab)
    {
        ((ComboBox)panel.FindName("ProductPicker")).SelectedItem = code;
        ((TextBox)panel.FindName("QuantityInput")).Text = quantity;
        ((TextBox)panel.FindName("LabNumberInput")).Text = lab;
    }

    private static void Destination(DeliverySupplementPrintView panel, int record, int row)
    {
        var destination = (ComboBox)((DockPanel)((StackPanel)panel.FindName("DestinationRows")).Children[record]).Children[0];
        destination.SelectedItem = destination.Items.Cast<object>().Single(item => (int)item.GetType().GetProperty("Index")!.GetValue(item)! == row);
    }

    private static string Feedback(DeliverySupplementPrintView panel) => ((TextBlock)panel.FindName("PrintFeedback")).Text;
    private static void Click(FrameworkElement view, string name) => ((Button)view.FindName(name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
