using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using ParSulfiteDashboard.Models;
using ParSulfiteDashboard.Services;
using ParSulfiteDashboard.Views;

internal static class DeliveryHistoryRemovalChecks
{
    public static FrameworkElement Run(string output)
    {
        CheckMigrationRetry(output);
        CheckUnreadableHistory(output);

        // Real persistence, isolated from the operator's AppData and reports.
        var directory = Path.Combine(output, "history-removal-" + Guid.NewGuid().ToString("N"));
        var store = new AppDataStore(directory);
        var old = Report(ProductCategory.Ravansaz, 221, DateTime.Today.AddDays(-2), "PSL-1-W25", 155);
        var latest = Report(ProductCategory.Ravansaz, 223, DateTime.Today, "PSL-2-W500", 157);
        var detergent = Report(ProductCategory.Shooyande, 223, DateTime.Today, "KA-F08-A10-W20", 80);
        foreach (var report in new[] { old, latest, detergent }) store.RecordReport(report);
        var categoryPath = Path.Combine(directory, "ravansaz.json");
        var otherPath = Path.Combine(directory, "shooyande.json");
        var categoryBefore = File.ReadAllBytes(categoryPath);
        var otherBefore = File.ReadAllBytes(otherPath);
        var date = DateTime.Today.AddDays(2);
        var labBefore = store.GetNextLabNo(ProductCategory.Ravansaz);
        var numberBefore = store.GetDailyReportNumber(date);

        var history = new DeliveryHistoryView(store, ProductCategory.Ravansaz);
        var list = (ListBox)history.FindName("HistoryList");
        var search = (TextBox)history.FindName("HistorySearchBox");
        search.Text = "PSL";
        var selected = list.SelectedItem;
        var item = list.Items.Cast<DeliveryHistoryItem>().Single(entry => entry.Report.Id == latest.Id);
        var changes = 0;
        history.ReportsChanged += (_, _) => changes++;
        RequestRemoval(history, item);
        Require(Visible(history, "HistoryDeleteOverlay") && !Visible(history, "HistoryDetailsPanel")
            && ((TextBlock)history.FindName("HistoryDeleteTitle")).Text.Contains(item.Title)
            && ((TextBlock)history.FindName("HistoryDeleteDetail")).Text.Contains(item.DateText)
            && store.GetReports().Count == 3 && categoryBefore.SequenceEqual(File.ReadAllBytes(categoryPath)),
            "The trash icon must show the chosen report's confirmation without opening its preview or changing data.");
        Click(history, "CancelHistoryDeleteButton");
        Require(!Visible(history, "HistoryDeleteOverlay") && ReferenceEquals(list.SelectedItem, selected)
            && search.Text == "PSL" && changes == 0 && categoryBefore.SequenceEqual(File.ReadAllBytes(categoryPath)),
            "Cancel must preserve saved history, filters and selection.");

        RequestRemoval(history, item);
        Click(history, "ConfirmHistoryDeleteButton");
        Require(changes == 1 && list.Items.Count == 1 && search.Text == "PSL"
            && ((DeliveryHistoryItem)list.SelectedItem).Report.Id == old.Id
            && !Visible(history, "HistoryDeleteOverlay") && store.GetReports().Count == 2
            && otherBefore.SequenceEqual(File.ReadAllBytes(otherPath)),
            "Confirmed removal must affect exactly the chosen report, refresh the filtered list and leave the other category intact.");
        var reopened = new AppDataStore(directory);
        Require(reopened.GetReports().All(report => report.Id != latest.Id)
            && reopened.LatestReport(ProductCategory.Ravansaz)?.Id == old.Id
            && reopened.GetNextLabNo(ProductCategory.Ravansaz) == labBefore
            && reopened.GetDailyReportNumber(date) == numberBefore,
            "Removal must persist after reopening and retain report/Lab.No numbering references.");
        var afterDelete = File.ReadAllBytes(categoryPath);
        Require(!store.RemoveReport(ProductCategory.Shooyande, old.Id)
            && !store.RemoveReport(ProductCategory.Ravansaz, latest.Id)
            && afterDelete.SequenceEqual(File.ReadAllBytes(categoryPath)),
            "Missing, already removed and wrong-category IDs must be harmless.");

        // Deleting the last suggested report must not change an unfinished form.
        var entry = new DeliveryEntryView(store);
        var number = (TextBox)entry.FindName("ReportNumberBox");
        number.Text = "۷۷۷";
        var row = (Grid)((StackPanel)entry.FindName("RavansazRows")).Children.OfType<Border>().Skip(1).First().Child;
        var quantity = row.Children.OfType<TextBox>().Single();
        quantity.Text = "۹";
        ((Button)entry.FindName("DeliveryHistoryButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var entryHistory = (DeliveryHistoryView)((ContentControl)entry.FindName("DeliveryHistoryContent")).Content;
        var entryList = (ListBox)entryHistory.FindName("HistoryList");
        RequestRemoval(entryHistory, (DeliveryHistoryItem)entryList.SelectedItem);
        Click(entryHistory, "ConfirmHistoryDeleteButton");
        Require(number.Text == "۷۷۷" && quantity.Text == "۹" && !Visible(entry, "SuggestionPanel")
            && store.LatestReport(ProductCategory.Ravansaz) is null && entryList.Items.Count == 0
            && Visible(entryHistory, "HistoryEmptyPanel")
            && !((Button)entryHistory.FindName("HistoryPrintButton")).IsEnabled
            && !((Button)entryHistory.FindName("HistoryImportButton")).IsEnabled,
            "Removing the last item must clear stale suggestions/previews and keep pending form entries unchanged.");

        // Simulate a write failure: the old file and in-memory item must survive.
        var failureHistory = new DeliveryHistoryView(store, ProductCategory.Shooyande);
        var failureList = (ListBox)failureHistory.FindName("HistoryList");
        RequestRemoval(failureHistory, (DeliveryHistoryItem)failureList.SelectedItem);
        using (File.Open(otherPath, FileMode.Open, FileAccess.Read, FileShare.None))
            Click(failureHistory, "ConfirmHistoryDeleteButton");
        Require(Visible(failureHistory, "HistoryDeleteOverlay") && Visible(failureHistory, "HistoryDeleteError")
            && failureList.Items.Count == 1 && store.GetReports().Single().Id == detergent.Id
            && otherBefore.SequenceEqual(File.ReadAllBytes(otherPath))
            && !Directory.EnumerateFiles(directory, "*.tmp").Any(),
            "A failed save must keep the report and old file intact and offer cancellation or retry.");
        Click(failureHistory, "CancelHistoryDeleteButton");

        using (File.Open(categoryPath, FileMode.Open, FileAccess.Read, FileShare.None))
            Click(entry, "SubmitReportButton");
        Require(Visible(entry, "ValidationMessage") && store.GetReports().Single().Id == detergent.Id
            && quantity.Text == "۹" && number.Text == "۷۷۷",
            "Failed submission must preserve the draft without adding a phantom report.");
        Click(entry, "SubmitReportButton");
        Require(new AppDataStore(directory).GetReports().Count(report => report.Number == 777) == 1,
            "Retrying a failed submission must save the report exactly once.");

        var sample = new DeliveryHistoryView(DeliveryTestData.Store(
            Report(ProductCategory.Ravansaz, 223, DateTime.Today, "PSL-2-W25", 157)), ProductCategory.Ravansaz);
        RequestRemoval(sample, (DeliveryHistoryItem)((ListBox)sample.FindName("HistoryList")).SelectedItem);
        return sample;
    }

    private static void CheckMigrationRetry(string output)
    {
        var directory = Path.Combine(output, "migration-" + Guid.NewGuid().ToString("N"));
        var store = new AppDataStore(directory);
        var today = DateTime.Today;
        var detergent = Report(ProductCategory.Shooyande, 1, today, "KA-F08-A10-W20", 80);
        store.RecordReport(detergent);
        var mixed = Report(ProductCategory.Ravansaz, 2, today, "PSL-1-W25", 90);
        mixed.Lines.Add(detergent.Lines[0]);
        var source = Path.Combine(directory, "data.json");
        File.WriteAllText(source, JsonSerializer.Serialize(new AppState { Reports = new() { mixed } }));
        using (File.Open(Path.Combine(directory, "shooyande.json"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            _ = new AppDataStore(directory);
            Require(File.Exists(source) && File.Exists(Path.Combine(directory, "ravansaz.json")),
                "A partial migration must leave its original file for retry.");
        }
        var migrated = new AppDataStore(directory);
        Require(migrated.GetReports().Count(report => report.Number == 2) == 2
            && migrated.GetReports().Count == 3 && File.Exists(source + ".migrated") && !File.Exists(source),
            "Retry must preserve the two category parts once each and archive the source after success.");
    }

    private static void CheckUnreadableHistory(string output)
    {
        var directory = Directory.CreateDirectory(Path.Combine(output, "unreadable-" + Guid.NewGuid().ToString("N")));
        var path = Path.Combine(directory.FullName, "ravansaz.json");
        const string unreadable = "{\"Reports\":[null]}";
        File.WriteAllText(path, unreadable);
        var store = new AppDataStore(directory.FullName);
        var report = Report(ProductCategory.Ravansaz, 1, DateTime.Today, "PSL-1-W25", 80);
        Require(store.GetNextLabNo(ProductCategory.Ravansaz) > 0,
            "An unreadable category must still allow a Lab.No to be displayed.");
        try
        {
            store.RecordReport(report);
            throw new InvalidOperationException("Submitting over unreadable history should fail.");
        }
        catch (IOException)
        {
            Require(store.GetReports().Count == 0 && report.SubmittedAt == default
                && File.ReadAllText(path) == unreadable,
                "Unreadable history must be preserved without a phantom submission.");
        }
    }

    private static DeliveryReport Report(ProductCategory category, int number, DateTime date, string code, int lab) => new()
    {
        Category = category, Number = number, ReportDate = date,
        Lines = new() { new ReportLine { Category = category, ProductCode = code, LabNo = lab, Quantity = 12, Unit = "جامبو 45 کیسه" } },
    };

    private static void RequestRemoval(DeliveryHistoryView view, DeliveryHistoryItem item) => typeof(DeliveryHistoryView)
        .GetMethod("RemoveHistory_Click", BindingFlags.Instance | BindingFlags.NonPublic)!
        .Invoke(view, new object[] { new Button { Tag = item }, new RoutedEventArgs(Button.ClickEvent) });

    private static void Click(FrameworkElement view, string name) => ((Button)view.FindName(name))
        .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static bool Visible(FrameworkElement view, string name) => ((FrameworkElement)view.FindName(name)).Visibility == Visibility.Visible;

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
