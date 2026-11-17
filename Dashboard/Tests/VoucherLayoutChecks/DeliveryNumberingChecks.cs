using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using ParSulfiteDashboard.Controls;
using ParSulfiteDashboard.Models;
using ParSulfiteDashboard.Services;
using ParSulfiteDashboard.Utils;
using ParSulfiteDashboard.Views;

internal static class DeliveryNumberingChecks
{
    public static void Run(string output)
    {
        var today = DateTime.Today;
        var directory = Directory.CreateDirectory(Path.Combine(output, "numbering-" + Guid.NewGuid().ToString("N"))).FullName;
        File.WriteAllText(Path.Combine(directory, "ravansaz.json"), JsonSerializer.Serialize(new CategoryFile
        {
            LabNoSeed = new CategoryState { LabNo = 3500, LabNoDate = today.AddDays(-100) },
        }));
        var store = new AppDataStore(directory);
        var entry = new DeliveryEntryView(store);
        Require(Value(entry, "ReportNumberBox") == 1 && Value(entry, "LabNoBox") == 3500,
            "A fresh form must fill report number 1 and use the saved Lab.No seed without calendar increments.");
        Require(DateText(entry) == PersianDate.Format(today)
            && new AppDataStore(directory).GetReportNumber(today.AddDays(3)) == 4,
            "Both defaults must follow the system day, even across a restart before the first submission.");

        Box(entry, "ReportNumberBox").Text = "۴۱۰";
        var rows = (StackPanel)entry.FindName("RavansazRows");
        ((Grid)rows.Children.OfType<Border>().Skip(1).First().Child).Children.OfType<TextBox>().Single().Text = "۱۲";
        Click(entry, "AddProductRowButton");
        ((Grid)rows.Children.OfType<Border>().Last().Child).Children.OfType<TextBox>().Single().Text = "۸";
        Click(entry, "SubmitReportButton");
        Require(store.GetReports().Single().Lines.Count == 2
            && store.GetReports().Single().Lines.All(line => line.LabNo == 3500)
            && Value(entry, "LabNoBox") == 3501 && Value(entry, "ReportNumberBox") == 410,
            "Saving multiple rows must advance Lab.No once per report and retain the day's report number.");

        Click(entry, "SubmitReportButton");
        Require(store.GetReports().Count == 2 && store.GetReports().Any(report => report.Lines.All(line => line.LabNo == 3501))
            && Value(entry, "LabNoBox") == 3502 && Value(entry, "ReportNumberBox") == 410,
            "A second report on the same date must use the next Lab.No and retain the day's report number.");

        SelectDate(entry, today.AddDays(12));
        Require(Value(entry, "ReportNumberBox") == 411 && Value(entry, "LabNoBox") == 3502,
            "Changing the delivery date must suggest the next report number without changing Lab.No.");
        SelectDate(entry, today);
        var categories = (ComboBox)entry.FindName("CategoryBox");
        categories.SelectedIndex = 1;
        Box(entry, "FormulaBox").Text = "KA-F08-A10";
        Box(entry, "WeightBox").Text = "20";
        Box(entry, "QuantityBox").Text = "۵";
        Box(entry, "LabNoBox").Text = "۸۰";
        Click(entry, "SubmitReportButton");
        Require(store.GetReports(ProductCategory.Shooyande).Single().Lines.Single().LabNo == 80
            && Value(entry, "LabNoBox") == 81 && Value(entry, "ReportNumberBox") == 410,
            "Detergent must advance its own Lab.No independently while sharing the day's report number.");
        categories.SelectedIndex = 0;
        Require(Value(entry, "LabNoBox") == 3502,
            "Submitting another category must not advance this category's Lab.No.");

        Box(entry, "LabNoBox").Text = "۹۰۰۰";
        Box(entry, "ReportNumberBox").Text = "۵۰۰";
        Click(entry, "SubmitReportButton");
        Require(Value(entry, "LabNoBox") == 9001 && Value(entry, "ReportNumberBox") == 500,
            "Submitted manual corrections must become the basis for following reports.");
        SelectDate(entry, today.AddDays(-20));
        Box(entry, "ReportNumberBox").Text = "۳۰۰";
        Click(entry, "SubmitReportButton");
        Require(Value(entry, "LabNoBox") == 9002 && Value(entry, "ReportNumberBox") == 300,
            "A backdated submission must keep its chosen number and advance Lab.No once.");

        var reopened = new AppDataStore(directory);
        var reopenedEntry = new DeliveryEntryView(reopened);
        SelectDate(reopenedEntry, today);
        Require(Value(reopenedEntry, "ReportNumberBox") == 500 && Value(reopenedEntry, "LabNoBox") == 9002
            && reopened.GetNextLabNo(ProductCategory.Shooyande) == 81
            && reopened.GetNextLabNo(ProductCategory.Metabisulfite) == 0
            && reopened.GetReportNumber(today.AddDays(30)) == 501
            && reopened.GetReportNumber(today.AddDays(-3)) == 301
            && reopened.GetReportNumber(today.AddDays(-20)) == 300,
            "Reopening must derive numbers from report dates and preserve the separate Lab.No sequence.");

        RefreshSystemDay(reopenedEntry, today.AddDays(1));
        Require(Value(reopenedEntry, "ReportNumberBox") == 501 && DateText(reopenedEntry) == PersianDate.Format(today.AddDays(1)),
            "An open form must advance both automatic fields when the system day changes.");
        SelectDate(reopenedEntry, today.AddDays(-3));
        RefreshSystemDay(reopenedEntry, today.AddDays(2));
        Require(Value(reopenedEntry, "ReportNumberBox") == 301 && DateText(reopenedEntry) == PersianDate.Format(today.AddDays(-3)),
            "A backdated header must keep the number for its selected date when the system day advances.");
        SelectDate(reopenedEntry, today.AddDays(2));
        Box(reopenedEntry, "ReportNumberBox").Text = "۶۰۰";
        RefreshSystemDay(reopenedEntry, today.AddDays(3));
        Require(Value(reopenedEntry, "ReportNumberBox") == 600 && DateText(reopenedEntry) == PersianDate.Format(today.AddDays(3)),
            "The automatic date must advance independently of a manually edited number.");

        var legacy = DeliveryTestData.Store(new DeliveryReport
        {
            Category = ProductCategory.Ravansaz, ReportDate = today.AddDays(-1), Number = null,
            Lines = new() { new ReportLine { Category = ProductCategory.Ravansaz, LabNo = 7066 } },
        });
        var legacyEntry = new DeliveryEntryView(legacy);
        Require(Value(legacyEntry, "ReportNumberBox") == 1 && Value(legacyEntry, "LabNoBox") == 7067,
            "Unnumbered legacy reports must not leave the number input empty or lose the last submitted Lab.No.");
    }

    private static TextBox Box(DeliveryEntryView entry, string name) => (TextBox)entry.FindName(name);
    private static int Value(DeliveryEntryView entry, string name) => int.Parse(PersianDigits.ToLatin(Box(entry, name).Text));
    private static void Click(DeliveryEntryView entry, string name) => ((Button)entry.FindName(name))
        .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    private static void SelectDate(DeliveryEntryView entry, DateTime date) => typeof(DeliveryEntryView)
        .GetMethod("SelectDate", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(entry, new object[] { date });
    private static void RefreshSystemDay(DeliveryEntryView entry, DateTime date) => typeof(DeliveryEntryView)
        .GetMethod("RefreshSystemDay", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(entry, new object[] { date });
    private static string DateText(DeliveryEntryView entry) => PersianDate.Format(((PersianDatePicker)entry.FindName("ReportDatePicker")).SelectedDate);
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
