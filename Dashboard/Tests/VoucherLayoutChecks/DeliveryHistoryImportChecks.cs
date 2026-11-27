using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ParSulfiteDashboard.Controls;
using ParSulfiteDashboard.Models;
using ParSulfiteDashboard.Services;
using ParSulfiteDashboard.Utils;
using ParSulfiteDashboard.Views;

internal static class DeliveryHistoryImportChecks
{
    public static (FrameworkElement Preview, FrameworkElement Import) Run()
    {
        var today = DateTime.Today;
        var saved = new DeliveryReport
        {
            Category = ProductCategory.Shooyande,
            ReportDate = new PersianCalendar().ToDateTime(1405, 5, 13, 0, 0, 0, 0), Number = 137,
            WarehouseReceiverSignature = true, ProductionDelivererSignature = true,
            Lines = new()
            {
                new() { Category = ProductCategory.Shooyande, ProductCode = "KA-F08-A10-W20", Quantity = 78, LabNo = 80, Unit = "جامبو 20 کیسه" },
                new() { Category = ProductCategory.Shooyande, ProductCode = "BL-F02-A5-W17", Quantity = 12, LabNo = 81, Unit = "جامبو 45 کیسه" },
            },
        };
        var ravansaz = new DeliveryReport
        {
            Category = ProductCategory.Ravansaz, ReportDate = today.AddDays(-2), Number = 222,
            Lines = new() { new() { Category = ProductCategory.Ravansaz, ProductCode = "PSL-2-W500", Quantity = 34, Unit = "جامبو فله ای", LabNo = 155 } },
        };
        var archived = new DeliveryReport
        {
            Category = ProductCategory.Metabisulfite, ReportDate = new DateTime(2005, 3, 21), Number = null,
            Lines = new() { new() { Category = ProductCategory.Metabisulfite, ProductCode = "SMBS", Quantity = 5, Unit = "جامبو یک تنی", LabNo = 55 } },
        };
        var store = DeliveryTestData.Store(saved, ravansaz, archived);
        var before = JsonSerializer.Serialize(store.GetReports());
        var original = DeliveryReportImport.CreateDraft(saved, store, false, today);
        Require(original.ReportDate == saved.ReportDate && original.Number == 137
            && original.Lines.Select(line => line.LabNo).SequenceEqual(new[] { 80, 81 }),
            "Original mode must preserve the saved date, number and every row's Lab.No.");
        Require(original.Id != saved.Id && original.SubmittedAt == default && !ReferenceEquals(original.Lines[0], saved.Lines[0]),
            "Import must create a separate, unfiled copy rather than modify the history item.");
        var forToday = DeliveryReportImport.CreateDraft(saved, store, true, today);
        Require(forToday.ReportDate == today && forToday.Number == store.GetReportNumber(today)
            && forToday.Lines.All(line => line.LabNo == store.GetNextLabNo(ProductCategory.Shooyande)),
            "Today mode must recalculate all three metadata fields using today's category records.");
        Require(forToday.Lines.Select(line => (line.ProductCode, line.Quantity, line.Unit))
            .SequenceEqual(saved.Lines.Select(line => (line.ProductCode, line.Quantity, line.Unit))),
            "Changing metadata must preserve the delivery products, quantities and units.");

        var chooser = new DeliveryReportImportDialog(original, forToday, replacesRows: true);
        Require(chooser.SelectedDraft == original && chooser.Draft is null,
            "The chooser must default to original metadata without applying an import.");
        ((RadioButton)chooser.FindName("TodayMetadataOption")).IsChecked = true;
        Require(chooser.SelectedDraft == forToday && chooser.Draft is null,
            "Selecting today must select the recalculated draft without submitting it.");
        Require(((FrameworkElement)chooser.FindName("ImportReplaceText")).Visibility == Visibility.Visible,
            "Replacing unfinished target rows must be clear before confirmation.");
        ((RadioButton)chooser.FindName("OriginalMetadataOption")).IsChecked = true;

        // Preserve a different category's unfinished quantity, date and manual number.
        var entry = new DeliveryEntryView(store);
        var sourceDate = EntryDate(entry);
        ((TextBox)entry.FindName("ReportNumberBox")).Text = "۷۷۷";
        var firstRow = (Grid)((StackPanel)entry.FindName("RavansazRows")).Children.OfType<Border>().Skip(1).First().Child;
        var pendingQuantity = firstRow.Children.OfType<TextBox>().Single();
        pendingQuantity.Text = "۹";
        Apply(entry, original);
        var built = Build(entry);
        Require(built.Lines.Count == 2 && built.ReportDate == saved.ReportDate && built.Number == 137
            && built.Lines.Select(line => line.LabNo).SequenceEqual(new[] { 80, 81 }),
            "Imported rows must fill the editable report exactly once with their original metadata.");
        Require(string.IsNullOrEmpty(((TextBox)entry.FindName("QuantityBox")).Text),
            "Imported report rows must not also remain as duplicate pending entry fields.");
        ((TextBox)entry.FindName("QuantityBox")).Text = "۵";
        ((TextBox)entry.FindName("FormulaBox")).Text = "KA-F09-A10";
        ((Button)entry.FindName("AddShooyandeRowButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var extraRow = (Grid)((Border)((StackPanel)entry.FindName("ShooyandeExtraRows")).Children[0]).Child;
        var extraFormula = extraRow.Children.OfType<TextBox>().Single(box => Grid.GetColumn(box) == 0);
        var extraWeight = extraRow.Children.OfType<TextBox>().Single(box => Grid.GetColumn(box) == 2);
        var extraQuantity = extraRow.Children.OfType<TextBox>().Single(box => Grid.GetColumn(box) == 4);
        extraFormula.Text = "BL-F02-A5";
        extraWeight.Text = "17";
        extraQuantity.Text = "۶";
        var categories = (ComboBox)entry.FindName("CategoryBox");
        categories.SelectedIndex = 0;
        Require(pendingQuantity.Text == "۹" && EntryDate(entry) == sourceDate
            && ((TextBox)entry.FindName("ReportNumberBox")).Text == "۷۷۷",
            "Importing another category must preserve the original category's unfinished quantity, date and number.");
        Apply(entry, DeliveryReportImport.CreateDraft(ravansaz, store, true, today));
        built = Build(entry);
        Require(built.Lines.Count == 1 && built.ReportDate == today && built.Number == store.GetReportNumber(today)
            && built.Lines[0].LabNo == store.GetNextLabNo(ProductCategory.Ravansaz),
            "Today import must replace target pending rows and use today's metadata without duplicates.");
        categories.SelectedIndex = 1;
        Require(((TextBox)entry.FindName("QuantityBox")).Text == "۵" && ((TextBox)entry.FindName("FormulaBox")).Text == "KA-F09-A10"
            && ((TextBox)entry.FindName("ReportNumberBox")).Text == "۱۳۷"
            && EntryDate(entry) == PersianDate.Format(saved.ReportDate) && extraQuantity.Text == "۶",
            "Switching back must restore the other category's imported header and partially edited input fields.");

        Apply(entry, original);
        built = Build(entry);
        Require(built.Lines.Count == 2 && extraQuantity.Text.Length == 0
            && ((TextBox)entry.FindName("QuantityBox")).Text.Length == 0
            && built.Lines.Select(line => line.LabNo).SequenceEqual(new[] { 80, 81 }),
            "Replacing detergent history must clear all pending input quantities and keep the imported rows and Lab.No values exactly once.");

        // Imported history outside the normal year picker must still load exactly.
        Apply(entry, DeliveryReportImport.CreateDraft(archived, store, false, today));
        built = Build(entry);
        Require(built.ReportDate == archived.ReportDate && built.Number is null && built.Lines[0].LabNo == 55,
            "Older imported dates and unnumbered reports must remain unchanged.");
        typeof(DeliveryEntryView).GetMethod("Voucher_CellEdited", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(entry, new object[] { new object(), new VoucherEditEventArgs { Field = VoucherField.Quantity, Row = 0, Text = "۶" } });
        Require(Build(entry).Lines[0].Quantity == 6 && archived.Lines[0].Quantity == 5,
            "Imported rows must be editable independently of saved history.");

        var full = new DeliveryReport
        {
            Category = ProductCategory.Ravansaz, ReportDate = today, Number = 223,
            Lines = Enumerable.Range(1, 7).Select(index => new ReportLine
            {
                Category = ProductCategory.Ravansaz, ProductCode = $"PSL-{index}-W25", Quantity = index, Unit = "جامبو 45 کیسه", LabNo = 500 + index,
            }).ToList(),
        };
        Apply(entry, DeliveryReportImport.CreateDraft(full, store, false, today));
        built = Build(entry);
        Require(built.Lines.Count == 7 && built.Lines.Select(line => line.LabNo).SequenceEqual(Enumerable.Range(501, 7)),
            "A full seven-row import must preserve every row and its Lab.No without adding an eighth.");
        Require(JsonSerializer.Serialize(store.GetReports()) == before, "Preview and imports must not change or duplicate filed history.");

        var history = new DeliveryHistoryView(store, ProductCategory.Shooyande);
        DeliveryReport? requested = null;
        history.ImportRequested += (_, request) => requested = request.Report;
        ((Button)history.FindName("HistoryImportButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(requested?.Id == saved.Id, "The import button must request the selected history item.");

        var historyList = (ListBox)history.FindName("HistoryList");
        typeof(DeliveryHistoryView).GetMethod("HistoryRow_Click", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(history, new object[] { new Button { Tag = historyList.SelectedItem }, new RoutedEventArgs(Button.ClickEvent) });
        history.Width = 1050;
        history.Height = 740;
        history.Measure(new Size(history.Width, history.Height));
        history.Arrange(new Rect(0, 0, history.Width, history.Height));
        history.UpdateLayout();
        var importButton = (Button)history.FindName("HistoryImportButton");
        var title = (FrameworkElement)history.FindName("HistorySelectedTitle");
        var metadata = (FrameworkElement)history.FindName("HistorySelectedDetail");
        var importBounds = importButton.TransformToAncestor(history).TransformBounds(new Rect(importButton.RenderSize));
        var titleBounds = title.TransformToAncestor(history).TransformBounds(new Rect(title.RenderSize));
        var metadataBounds = metadata.TransformToAncestor(history).TransformBounds(new Rect(metadata.RenderSize));
        Require(importBounds.Right <= titleBounds.Left + 0.5 && importBounds.Bottom <= metadataBounds.Top + 0.5,
            "Import must sit at the physical top-left beside the report heading, above its metadata.");
        Require(((Button)history.FindName("HistoryLargePreviewButton")).Content is System.Windows.Shapes.Path,
            "Preview expansion must be an icon rather than a footer text button.");
        var windowsBefore = Application.Current.Windows.Count;
        ((Button)history.FindName("HistoryLargePreviewButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var largeVoucher = (DeliveryVoucherPage)history.FindName("LargeHistoryVoucher");
        Require(!largeVoucher.IsHitTestVisible && KeyboardNavigation.GetTabNavigation(largeVoucher) == KeyboardNavigationMode.None
            && ((FrameworkElement)history.FindName("HistoryLargePreviewOverlay")).Visibility == Visibility.Visible
            && Application.Current.Windows.Count == windowsBefore,
            "The icon must expand the read-only voucher inside the page without creating a window.");
        var wholeHistoryClosed = false;
        history.CloseRequested += (_, _) => wholeHistoryClosed = true;
        ((Button)history.FindName("CloseLargePreviewButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(((FrameworkElement)history.FindName("HistoryLargePreviewOverlay")).Visibility == Visibility.Collapsed
            && ((FrameworkElement)history.FindName("HistoryDetailsPanel")).Visibility == Visibility.Visible
            && !wholeHistoryClosed && ((DeliveryHistoryItem)historyList.SelectedItem).Report.Id == saved.Id,
            "Closing the expanded preview must preserve the selected history item and compact preview.");
        ((Button)history.FindName("HistoryLargePreviewButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var importContent = (FrameworkElement)chooser.Content;
        chooser.Content = null;
        return (history, WindowSurface(importContent));
    }

    private static FrameworkElement WindowSurface(FrameworkElement content)
    {
        var surface = new Grid
        {
            FlowDirection = FlowDirection.RightToLeft,
            Background = (Brush)Application.Current.FindResource("PageBackgroundBrush"),
        };
        surface.Children.Add(content);
        return surface;
    }

    private static string EntryDate(DeliveryEntryView entry) =>
        PersianDate.Format(((PersianDatePicker)entry.FindName("ReportDatePicker")).SelectedDate);

    private static void Apply(DeliveryEntryView view, DeliveryReport draft) => typeof(DeliveryEntryView)
        .GetMethod("ApplyHistoryImport", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(view, new object[] { draft });
    private static DeliveryReport Build(DeliveryEntryView view)
    {
        object?[] args = { null, null, false };
        var success = (bool)typeof(DeliveryEntryView).GetMethod("TryBuildReport", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(view, args)!;
        Require(success, $"Imported form failed validation: {args[1]}");
        return (DeliveryReport)args[0]!;
    }
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
