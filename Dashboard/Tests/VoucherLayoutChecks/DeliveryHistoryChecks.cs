using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Xps.Packaging;
using System.Windows.Threading;
using System.Xml.Linq;
using ParSulfiteDashboard.Controls;
using ParSulfiteDashboard.Models;
using ParSulfiteDashboard.Services;
using ParSulfiteDashboard.Views;

internal static class DeliveryHistoryChecks
{
    public static FrameworkElement Run(string output)
    {
        var calendar = new PersianCalendar();
        var date = calendar.ToDateTime(1405, 8, 7, 0, 0, 0, 0);
        var old = Report(ProductCategory.Ravansaz, date.AddDays(-2), 221, "PSL-1-W25", 155);
        var detergent = Report(ProductCategory.Shooyande, date, 223, "KA-F08-A10-W20", 80);
        var metabisulfite = Report(ProductCategory.Metabisulfite, date.AddDays(-1), 222, "SMBS", 55);
        var latest = Report(ProductCategory.Ravansaz, date, 223, "PSL-2-W500", 157);
        latest.SubmittedAt = date.AddHours(11);
        var store = DeliveryTestData.Store(old, detergent, metabisulfite, latest);
        Require(store.GetReports().Select(report => report.Id).SequenceEqual(new[] { latest.Id, detergent.Id, metabisulfite.Id, old.Id }), "History must sort by report date, then submission time, newest first.");
        var snapshot = store.GetReports(ProductCategory.Ravansaz);
        Require(snapshot.Count == 2, "Category history must include only its saved reports.");
        snapshot[0].Lines[0].Quantity = 999;
        Require(latest.Lines[0].Quantity == 12, "History snapshots must not expose mutable saved rows.");

        var view = new DeliveryHistoryView(store, ProductCategory.Ravansaz);
        var list = (ListBox)view.FindName("HistoryList");
        var search = (TextBox)view.FindName("HistorySearchBox");
        var categories = (ComboBox)view.FindName("HistoryCategoryBox");
        Require(list.Items.Count == 2 && Selected(list).Id == latest.Id, "Opening history must select the latest report of the active category.");
        categories.SelectedIndex = 0;
        Require(list.Items.Count == 4, "The all-products filter must include all three categories.");
        search.Text = "۱۴۰۵/۰۸/۰۷ ۱۵۷ psl-2";
        Require(list.Items.Count == 1 && Selected(list).Id == latest.Id, "Persian date, Lab.No and lowercase product searches must combine.");
        search.Text = "٢٢٣";
        Require(list.Items.Count == 2, "Arabic-Indic report numbers must search like Persian and Latin digits.");
        search.Text = "1405-08-05";
        Require(list.Items.Count == 1 && Selected(list).Id == old.Id, "Latin dates with hyphens must match the Jalali date.");
        search.Text = "no-such-product";
        Require(list.Items.Count == 0 && !((Button)view.FindName("HistoryPrintButton")).IsEnabled
            && !((Button)view.FindName("HistoryExportButton")).IsEnabled
            && ((FrameworkElement)view.FindName("HistoryPreviewHost")).Visibility == Visibility.Collapsed,
            "A failed search must clear the preview and disable actions.");
        search.Clear();
        categories.SelectedIndex = 2;
        Require(list.Items.Count == 1 && Selected(list).Id == detergent.Id, "The detergent filter must show its own report.");
        typeof(DeliveryHistoryView).GetMethod("HistoryRow_Click", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(view, new object[] { new Button { Tag = list.SelectedItem }, new RoutedEventArgs(Button.ClickEvent) });
        Require(((FrameworkElement)view.FindName("HistoryDetailsPanel")).Visibility == Visibility.Visible
            && ((FrameworkElement)view.FindName("HistoryBrowsePanel")).Visibility == Visibility.Collapsed,
            "A history row must open its preview and actions inside the compact flyout.");
        var voucher = (DeliveryVoucherPage)view.FindName("HistoryVoucher");
        Require(!voucher.IsHitTestVisible && KeyboardNavigation.GetTabNavigation(voucher) == KeyboardNavigationMode.None, "The history preview must not accept edits.");
        var cells = ((Grid)voucher.FindName("DataRows")).Children.OfType<Border>().Select(border => border.Child).OfType<TextBox>().ToList();
        Require(cells.Any(cell => cell.Text == "KA-F08-A10-W20") && cells.All(cell => cell.IsReadOnly), "The selected report's original rows must appear in the preview read-only.");
        Click((Button)view.FindName("HistoryBackButton"));
        Require(((FrameworkElement)view.FindName("HistoryBrowsePanel")).Visibility == Visibility.Visible
            && list.Items.Count == 1 && categories.SelectedIndex == 2,
            "Returning from the preview must preserve the history filter and list.");

        var spec = DeliveryReportOutput.VoucherSpec(detergent);
        Require(spec.Number == 223 && spec.ReportDate == date && spec.Rows[0].LabNo == 80 && spec.Rows[0].Quantity == 12
            && spec.WarehouseReceiverSignature && !spec.LabOfficerSignature && spec.ProductionDelivererSignature
            && spec.EditableRows == 0 && !spec.Rows[0].IsPending && !spec.Rows[0].IsSuggested,
            "Reprints must preserve saved metadata, quantities and signatures without draft styling.");
        var document = DeliveryReportOutput.CreateDocument(detergent, new Size(793.70, 559.37), new Rect(19, 13, 745, 519));
        Require(document.DocumentPaginator.PageCount == 1, "A saved report must remain one A5 page.");
        var xpsPath = Path.Combine(output, "history-reprint.xps");
        if (File.Exists(xpsPath)) File.Delete(xpsPath);
        using (var xps = new XpsDocument(xpsPath, FileAccess.ReadWrite))
            XpsDocument.CreateXpsDocumentWriter(xps).Write(document.DocumentPaginator);
        using (var archive = ZipFile.OpenRead(xpsPath))
        {
            var page = archive.Entries.Single(entry => entry.FullName.EndsWith(".fpage"));
            using var stream = page.Open();
            var xml = XDocument.Load(stream);
            Require(!xml.Descendants().Any(element => element.Name.LocalName == "Glyphs")
                && !archive.Entries.Any(entry => entry.FullName.EndsWith(".odttf") || entry.FullName.EndsWith(".ttf")),
                "History reprints must retain the font-independent printing workaround.");
        }

        // Browsing history must leave an unfinished form and saved files intact.
        var before = JsonSerializer.Serialize(store.GetReports());
        var entry = new DeliveryEntryView(store);
        var number = (TextBox)entry.FindName("ReportNumberBox");
        number.Text = "۷۷۷";
        var row = (Grid)((StackPanel)entry.FindName("RavansazRows")).Children.OfType<Border>().Skip(1).First().Child;
        var quantity = row.Children.OfType<TextBox>().Single();
        quantity.Text = "۹";
        Click((Button)entry.FindName("DeliveryHistoryButton"));
        Require(!((Button)entry.FindName("SubmitReportButton")).IsDefault,
            "Searching history must not let Enter submit the background draft.");
        var history = (DeliveryHistoryView)((ContentControl)entry.FindName("DeliveryHistoryContent")).Content;
        ((TextBox)history.FindName("HistorySearchBox")).Text = "221";
        CloseHistory(history);
        Require(number.Text == "۷۷۷" && quantity.Text == "۹" && ((FrameworkElement)entry.FindName("EntryContent")).IsEnabled
            && ((FrameworkElement)entry.FindName("EntryContent")).IsHitTestVisible
            && ((Button)entry.FindName("SubmitReportButton")).IsDefault
            && ((FrameworkElement)entry.FindName("DeliveryHistoryOverlay")).Visibility == Visibility.Collapsed,
            "Closing history must return to the unchanged draft.");
        Require(JsonSerializer.Serialize(store.GetReports()) == before, "Browsing and printing history must not modify or duplicate saved reports.");
        var empty = new DeliveryHistoryView(DeliveryTestData.Store(), null);
        Require(((ListBox)empty.FindName("HistoryList")).Items.Count == 0
            && ((FrameworkElement)empty.FindName("HistoryEmptyPanel")).Visibility == Visibility.Visible,
            "A new installation must show a useful empty state.");
        var example = new DeliveryEntryView(store);
        Click((Button)example.FindName("DeliveryHistoryButton"));
        var exampleHistory = (DeliveryHistoryView)((ContentControl)example.FindName("DeliveryHistoryContent")).Content;
        ((ComboBox)exampleHistory.FindName("HistoryCategoryBox")).SelectedIndex = 0;
        return example;
    }

    private static DeliveryReport Report(ProductCategory category, DateTime date, int number, string code, int labNo) => new()
    {
        Category = category, ReportDate = date, Number = number, SubmittedAt = date.AddHours(10),
        WarehouseReceiverSignature = true, ProductionDelivererSignature = true,
        Lines = new() { new ReportLine { Category = category, ProductCode = code, LabNo = labNo, Quantity = 12, Unit = "جامبو فله ای" } },
    };

    private static DeliveryReport Selected(ListBox list) => ((DeliveryHistoryItem)list.SelectedItem).Report;
    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    private static void CloseHistory(DeliveryHistoryView view)
    {
        var closed = false;
        var frame = new DispatcherFrame();
        view.CloseRequested += (_, _) => { closed = true; frame.Continue = false; };
        var timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        timeout.Tick += (_, _) => frame.Continue = false;
        timeout.Start();
        Click((Button)view.FindName("CloseHistoryButton"));
        if (!closed) Dispatcher.PushFrame(frame);
        timeout.Stop();
        Require(closed, "The flyout's closing animation must finish and restore the entry form.");
    }
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
