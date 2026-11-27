using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using ParSulfiteDashboard.Controls;
using ParSulfiteDashboard.Models;
using ParSulfiteDashboard.Services;
using ParSulfiteDashboard.Views;

internal static class DeliveryEntryChecks
{
    public static DeliveryEntryView Run()
    {
        CheckSuggestionAndDirectEntry();
        var view = NewView();
        var add = (Button)view.FindName("AddProductRowButton");
        var apply = (Button)view.FindName("AddRavansazButton");
        var lines = (ItemsControl)view.FindName("LinesList");
        var first = Rows(view).Single();
        Require(first.Code.Items.Cast<string>().SequenceEqual(ProductCatalog.RavansazCodes), "The code dropdown must offer all products.");
        Require(!apply.IsEnabled, "An empty entry row must not add a report line.");

        first.Code.SelectedItem = "PSL-1";
        Require(first.Unit.Text == "جامبو 45 کیسه", "Changing the product must update its recommended unit.");
        first.Code.SelectedItem = "PS234-1";
        Require(first.Unit.Text == "جامبو 50 کیسه", "PS234-1 must retain its 50-bag recommendation.");
        first.Code.SelectedItem = "PSL-1";
        first.Unit.SelectedItem = "جامبو 25 کیسه";
        first.Quantity.Text = "۱۲";
        Click(add);
        var second = Rows(view)[1];
        second.Code.SelectedItem = "PSL-1";
        second.Weight.Text = "W500";
        second.Quantity.Text = "۳۴";
        Require(second.Unit.Text == "جامبو فله ای", "A loose weight must update the unit.");
        Click(apply);
        Require(Codes(lines).SequenceEqual(new[] { "PSL-1-W25", "PSL-1-W500" }), "Repeated products at different weights must become separate report lines in entry order.");
        Require(TryReport(view, out var report, sheetOnly: true) && report!.Lines[0].Unit == "جامبو 25 کیسه"
            && PreviewCodeCell(view).Opacity == 1,
            "Transferring a row must make it printable and draw it at full opacity.");
        Require(Rows(view).All(row => row.Quantity.Text.Length == 0), "Adding entries must clear quantities without losing the product pickers.");

        // Editing a matching product must preserve another unfinished entry.
        first.Quantity.Text = "۹";
        Edit(view, 1);
        Require(first.Quantity.Text == "۹" && second.Quantity.Text == "۳۴", "Editing a product must not overwrite an unfinished quantity of the same code.");
        Require(second.Weight.Text == "W500" && lines.Items.Count == 1, "Editing must restore the original weight and remove only that report line.");
        var categories = (ComboBox)view.FindName("CategoryBox");
        categories.SelectedIndex = 1;
        categories.SelectedIndex = 0;
        Require(first.Quantity.Text == "۹" && second.Quantity.Text == "۳۴", "Switching categories must preserve unfinished product rows.");

        while (Rows(view).Count < DeliveryReport.MaxLines) Click(add);
        Require(!add.IsEnabled, "Editable rows must respect the seven-line sheet capacity.");
        foreach (var row in Rows(view))
            if (row.Quantity.Text.Length == 0) row.Quantity.Text = "۱";
        var quantities = Rows(view).Select(row => row.Quantity.Text).ToArray();
        Edit(view, 0);
        Require(lines.Items.Count == 1 && Rows(view).Select(row => row.Quantity.Text).SequenceEqual(quantities), "When all entry rows are occupied, editing must preserve both the report and unfinished quantities.");
        Click(Rows(view)[^1].Remove);
        Require(add.IsEnabled && Rows(view).Count == DeliveryReport.MaxLines - 1, "Removing an entry row must allow another to be added.");
        Edit(view, 0);
        Require(lines.Items.Count == 0 && Rows(view).Count == DeliveryReport.MaxLines, "Editing must create a new entry row when every existing one is occupied.");
        Click(apply);
        Require(lines.Items.Count == DeliveryReport.MaxLines, "All seven selected entry rows must reach the report.");

        // Render a clean example without reading or writing the user's data.
        var example = NewView();
        Rows(example)[0].Quantity.Text = "۱۲";
        Click((Button)example.FindName("AddProductRowButton"));
        Rows(example)[1].Code.IsDropDownOpen = false;
        Rows(example)[1].Code.SelectedItem = "PSL-1";
        Rows(example)[1].Weight.Text = "W500";
        Rows(example)[1].Quantity.Text = "۳۴";
        return example;
    }

    private static void CheckSuggestionAndDirectEntry()
    {
        var previous = new DeliveryReport
        {
            Category = ProductCategory.Ravansaz,
            ReportDate = DateTime.Today.AddDays(-1),
            Number = 10,
            Lines = new() { new ReportLine
            {
                Category = ProductCategory.Ravansaz, ProductCode = "PSL-1-W25",
                Quantity = 12, Unit = "جامبو 45 کیسه", LabNo = 80,
            } },
        };
        var view = new DeliveryEntryView(DeliveryTestData.Store(previous));
        var suggestion = (FrameworkElement)view.FindName("SuggestionPanel");
        var lines = (ItemsControl)view.FindName("LinesList");
        ((TextBox)view.FindName("LabNoBox")).Text = "٨٥";
        var codeCell = PreviewCodeCell(view);
        var suggestedOpacity = codeCell.Opacity;
        Require(suggestedOpacity < 1 && !TryReport(view, out _, sheetOnly: true),
            "History suggestions must appear faint and require acceptance before printing.");
        Require(TryReport(view, out var suggested) && suggested!.Lines.Single().LabNo == 85
            && lines.Items.Count == 0 && suggestion.Visibility == Visibility.Visible
            && previous.Lines.Single().LabNo == 80,
            "Preparing output from a suggestion must use the visible Lab.No and leave the draft and history intact.");

        var first = Rows(view).Single();
        first.Code.SelectedItem = "PSL-1";
        first.Weight.Text = "W500";
        first.Quantity.Text = "٩";
        Require(codeCell.Text == "PSL-1-W500" && codeCell.Opacity == suggestedOpacity && codeCell.IsReadOnly
            && !TryReport(view, out _, sheetOnly: true),
            "Pending rows must appear in the same gray as suggestions and require transfer before printing.");
        Require(TryReport(view, out var pending) && pending!.Lines.Single().ProductCode == "PSL-1-W500"
            && pending.Lines.Single().Quantity == 9 && suggestion.Visibility == Visibility.Collapsed,
            "New quantities must take precedence over the last report in both the preview and output.");
        Click((Button)view.FindName("AddProductRowButton"));
        Rows(view)[1].Quantity.Text = "۰";
        Require(!TryReport(view, out _), "An invalid entered quantity must block output instead of dropping that row.");
        Click((Button)view.FindName("AddRavansazButton"));
        Require(lines.Items.Count == 0 && first.Quantity.Text == "٩",
            "A failed add-to-sheet must preserve all pending entries.");

        first.Quantity.Clear();
        Rows(view)[1].Quantity.Clear();
        EditVoucherCell(view, VoucherField.Date, -1, "not a date");
        Require(suggestion.Visibility == Visibility.Visible && lines.Items.Count == 0,
            "An invalid date must not accept the suggested rows.");

        var fresh = NewView();
        var freshRow = Rows(fresh).Single();
        freshRow.Code.SelectedItem = "PSL-1";
        freshRow.Weight.Text = "W500";
        EditVoucherCell(fresh, VoucherField.Quantity, 0, "۷");
        Require(TryReport(fresh, out var direct, sheetOnly: true) && direct!.Lines.Single().ProductCode == "PSL-1-W500"
            && direct.Lines.Single().Unit == "جامبو فله ای" && direct.Lines.Single().Quantity == 7,
            "Writing a quantity on the empty voucher must use the visible first product row.");
    }

    private static void EditVoucherCell(DeliveryEntryView view, VoucherField field, int row, string text) =>
        typeof(DeliveryEntryView).GetMethod("Voucher_CellEdited", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(view, new object[] { view, new VoucherEditEventArgs { Field = field, Row = row, Text = text } });

    private static DeliveryEntryView NewView() => new(DeliveryTestData.Store());

    public static DeliverySupplementPrintView RunSupplementPrint()
    {
        var view = NewView();
        Rows(view)[0].Quantity.Text = "۱۲";
        Click((Button)view.FindName("AddRavansazButton"));
        Rows(view)[0].Quantity.Text = "۵۶";
        Click((Button)view.FindName("SupplementPrintButton"));
        var host = (ContentControl)view.FindName("SupplementPrintContent");
        var panel = (DeliverySupplementPrintView)host.Content;
        var count = (ComboBox)panel.FindName("RecordCountPicker");
        var voucher = (DeliveryVoucherPage)panel.FindName("SupplementVoucher");
        var destinations = ((StackPanel)panel.FindName("DestinationRows")).Children.Cast<DockPanel>().ToArray();
        var firstDestination = (ComboBox)destinations[0].Children[0];
        var secondDestination = (ComboBox)destinations[1].Children[0];
        Require(count.Items.Count == 6 && count.SelectedIndex == 0
            && ((FrameworkElement)((FrameworkElement)voucher.FindName("FormRules")).Parent).Opacity < 1
            && ((TextBox)voucher.FindName("DateText")).IsReadOnly
            && Cell(0, 4).IsReadOnly && Cell(0, 4).Opacity < 1 && Cell(0, 4).Text.Length > 0
            && !Cell(1, 4).IsReadOnly && Cell(1, 4).Text == string.Empty,
            "The pencil must open a separate preview with a gray guide and a blank editable destination.");

        count.SelectedIndex = 1;
        Require(firstDestination.Items.Count == 6 && secondDestination.Items.Count == 6,
            "Each record's picker must offer its current row and the unassigned rows.");
        var editorPicker = (ComboBox)panel.FindName("RecordEditorPicker");
        var product = (ComboBox)panel.FindName("ProductPicker");
        var weight = (ComboBox)panel.FindName("WeightPicker");
        var unit = (ComboBox)panel.FindName("UnitPicker");
        var quantity = (TextBox)panel.FindName("QuantityInput");
        var lab = (TextBox)panel.FindName("LabNumberInput");
        product.SelectedItem = "PSL-1";
        quantity.Text = "۳۴";
        lab.Text = "۱۰۱";
        Require(Cell(1, 4).Text == "PSL-1-W25" && Cell(1, 3).Text == "۳۴"
            && Cell(1, 0).Text == "۱۰۱" && unit.Text == "جامبو 45 کیسه",
            "The input fields must compose the product code and update the assigned row and recommended unit.");
        unit.SelectedItem = "جامبو 25 کیسه";
        weight.SelectedItem = "W500";
        Require(Cell(1, 4).Text == "PSL-1-W500" && unit.Text == "جامبو 25 کیسه",
            "Changing the weight must update the preview and preserve a manually selected unit.");
        weight.SelectedItem = "W25";
        var build = typeof(DeliverySupplementPrintView).GetMethod("TryBuildSupplement", BindingFlags.Instance | BindingFlags.NonPublic)!;
        Require(!(bool)build.Invoke(panel, new object?[] { null, null })!, "Blank additions must stop printing.");
        firstDestination.SelectedIndex = firstDestination.Items.Count - 1;
        Require(Cell(1, 4).IsReadOnly && Cell(1, 4).Text == string.Empty
            && !Cell(6, 4).IsReadOnly && Cell(6, 4).Text == "PSL-1-W25",
            "Changing a destination must move the edited record to the chosen row.");
        secondDestination.SelectedIndex = secondDestination.Items.Count - 1;
        Require(quantity.Text == string.Empty, "Choosing another destination must open its record's inputs.");
        Edit(5, 4, VoucherField.ProductCode, "psl-2-w25");
        Edit(5, 3, VoucherField.Quantity, "۵۶");
        Edit(5, 2, VoucherField.Unit, "جامبو 25 کیسه");
        Edit(5, 0, VoucherField.LabNo, "۱۰۲");
        Require(product.Text == "PSL-2" && weight.Text == "W25" && quantity.Text == "۵۶" && lab.Text == "۱۰۲"
            && unit.Text == "جامبو 25 کیسه", "Editing the preview must update the selected record's inputs.");
        editorPicker.SelectedIndex = 0;
        Require(product.Text == "PSL-1" && quantity.Text == "۳۴" && lab.Text == "۱۰۱",
            $"Switching records must restore that record's inputs. Got '{product.Text}', '{quantity.Text}', '{lab.Text}' at index {editorPicker.SelectedIndex}.");
        count.SelectedIndex = 5;
        Require(destinations.All(destination => destination.Visibility == Visibility.Visible),
            "The panel must allow up to six independently assigned records.");
        count.SelectedIndex = 1;
        object?[] args = { null, null };
        Require((bool)build.Invoke(panel, args)! && args[0] is IReadOnlyDictionary<int, DeliveryVoucherRow> rows
            && rows.Keys.Order().SequenceEqual(new[] { 5, 6 }) && rows[5].Quantity == 56 && rows[6].Quantity == 34,
            "Printing must use the edited values at their chosen destinations, including non-default rows.");

        Click((Button)panel.FindName("CloseButton"));
        Require(host.Content is null && ((FrameworkElement)view.FindName("EntryContent")).IsEnabled
            && Rows(view)[0].Quantity.Text == "۵۶"
            && TryReport(view, out var report, sheetOnly: true) && report!.Lines.Single().Quantity == 12,
            "Closing the supplemental panel must preserve the main report and its unfinished inputs.");
        CheckCategoryEditors();
        return panel;

        TextBox Cell(int row, int column) => VoucherCell(voucher, row, column);
        void Edit(int row, int column, VoucherField field, string text)
        {
            var cell = Cell(row, column);
            cell.Text = text;
            typeof(DeliveryVoucherPage).GetMethod("Commit", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(voucher, new object[] { cell, field, row });
        }
    }

    private static void CheckCategoryEditors()
    {
        var detergent = new DeliverySupplementPrintView(new DeliveryVoucherSpec { Category = ProductCategory.Shooyande });
        ((TextBox)detergent.FindName("FormulaBox")).Text = "ka-f۸-a۱۰";
        ((TextBox)detergent.FindName("WeightBox")).Text = "۲۵";
        ((TextBox)detergent.FindName("QuantityInput")).Text = "۱۲";
        ((TextBox)detergent.FindName("LabNumberInput")).Text = "۸۰";
        var detergentVoucher = (DeliveryVoucherPage)detergent.FindName("SupplementVoucher");
        Require(VoucherCell(detergentVoucher, 0, 4).Text == "KA-F08-A10-W25"
            && VoucherCell(detergentVoucher, 0, 2).Text == "جامبو 25 کیسه",
            "Detergent inputs must compose the formula and use the delivery form's unit recommendation.");

        var metabisulfite = new DeliverySupplementPrintView(new DeliveryVoucherSpec { Category = ProductCategory.Metabisulfite });
        ((ComboBox)metabisulfite.FindName("ProductPicker")).SelectedItem = "بی سولفیت مایع";
        ((TextBox)metabisulfite.FindName("QuantityInput")).Text = "۵";
        var metabisulfiteVoucher = (DeliveryVoucherPage)metabisulfite.FindName("SupplementVoucher");
        Require(((FrameworkElement)metabisulfite.FindName("LabInput")).Visibility == Visibility.Collapsed
            && ((FrameworkElement)metabisulfite.FindName("WeightInput")).Visibility == Visibility.Collapsed
            && VoucherCell(metabisulfiteVoucher, 0, 4).Text == "بی سولفیت مایع"
            && VoucherCell(metabisulfiteVoucher, 0, 2).Text == "بشکه 200 کیلویی",
            "Metabisulfite inputs must use the product's unit and omit the weight and Lab.No controls.");

        var unit = (ComboBox)metabisulfite.FindName("UnitPicker");
        unit.ApplyTemplate();
        var editableUnit = (TextBox)unit.Template.FindName("PART_EditableTextBox", unit);
        editableUnit.Text = "واحد آزمایشی";
        Require(VoucherCell(metabisulfiteVoucher, 0, 2).Text == "واحد آزمایشی",
            "Typing in an editable picker must update the preview as well as selecting a value.");
    }

    public static DeliveryEntryView RunShooyande()
    {
        var view = NewView();
        var categories = (ComboBox)view.FindName("CategoryBox");
        categories.SelectedIndex = 1;
        var formula = (TextBox)view.FindName("FormulaBox");
        var weight = (TextBox)view.FindName("WeightBox");
        var quantity = (TextBox)view.FindName("QuantityBox");
        var unit = (ComboBox)view.FindName("UnitBox");
        var lines = (ItemsControl)view.FindName("LinesList");

        Require(unit.SelectedItem as string == "جامبو 20 کیسه", "A new detergent row must use the default jumbo unit.");
        formula.Text = "ka-f۸-a۱۰";
        foreach (var (entered, expected) in new[]
        {
            ("W3", "کیسه ای"), ("۵", "کیسه ای"), ("W10", "جامبو 50 کیسه"),
            ("۲۰", "جامبو 25 کیسه"), ("W25", "جامبو 25 کیسه"), ("W100", "جامبو 20 کیسه"),
            ("101", "جامبو فله ای"), ("W500", "جامبو فله ای"), ("W1000", "جامبو فله ای"),
        })
        {
            weight.Text = entered;
            Require(unit.SelectedItem as string == expected, $"Detergent weight {entered} must recommend {expected}.");
        }
        formula.Text = "PS234-1";
        Require(unit.SelectedItem as string == "جامبو فله ای", "The bulk rule must also apply to PS234 above 100.");
        weight.Text = "W25";
        quantity.Text = "۲";
        Require(TryLine(view, out var ps234) && ps234!.ProductCode == "PS234-1-W25" && ps234.Unit == "جامبو 30 کیسه",
            "PS234 must be accepted on detergent rows and recommend the 30-bag jumbo at ordinary weights.");
        formula.Text = "ka-f۸-a۱۰";
        weight.Text = "۲۰";
        quantity.Text = "۷۸";
        ((TextBox)view.FindName("LabNoBox")).Text = "۸۰";
        Require(TryLine(view, out var line) && line!.ProductCode == "KA-F08-A10-W20"
            && line.Quantity == 78 && line.LabNo == 80 && line.Unit == "جامبو 25 کیسه",
            "A combined detergent formula must normalize case/Persian digits and append the separate weight.");
        Click((Button)view.FindName("AddLineButton"));
        Require(Codes(lines).Single() == "KA-F08-A10-W20", "The compact detergent row must add the complete code to the report.");
        Edit(view, 0);
        Require(formula.Text == "KA-F08-A10" && weight.Text == "20" && quantity.Text == "۷۸",
            "Editing an existing detergent report line must restore its combined formula, separate weight and quantity.");
        formula.Text = "BL-F02-A5";
        weight.Text = "17";
        Click((Button)view.FindName("AddLineButton"));
        Require(lines.Items.Count == 1 && Codes(lines).Single() == "BL-F02-A5-W17",
            "Saving a detergent edit must update that row without adding a duplicate.");

        quantity.Text = "۱۲";
        weight.Text = "0";
        Require(!TryLine(view, out _), "A zero detergent weight must not produce a report line.");
        weight.Text = "20";
        formula.Text = "KA-F08";
        Require(!TryLine(view, out _), "An incomplete combined formula must not produce a report line.");
        formula.Text = "KA-F08-A10";
        categories.SelectedIndex = 2;
        var metaRow = (Grid)((StackPanel)view.FindName("MetabisulfiteRows")).Children.OfType<Border>().Skip(1).First().Child;
        metaRow.Children.OfType<TextBox>().Single().Text = "۱۲";
        Require(((FrameworkElement)view.FindName("FormulaInputCell")).Visibility == Visibility.Collapsed
            && weight.Visibility == Visibility.Collapsed && TryLine(view, out line) && line!.ProductCode == ProductCatalog.MetabisulfiteCodes[0]
            && line.LabNo == 0 && ((FrameworkElement)view.FindName("MetabisulfiteCard")).Visibility == Visibility.Visible,
            "Metabisulfite must keep its own quantity/unit entry without detergent inputs.");
        categories.SelectedIndex = 1;
        quantity.Text = "۱۲";

        // Verify the actual RTL arrangement, not only grid column declarations.
        view.Width = 1167;
        view.Height = 900;
        view.Measure(new Size(1167, 900));
        view.Arrange(new Rect(0, 0, 1167, 900));
        view.UpdateLayout();
        var fields = new FrameworkElement[] { formula, weight, quantity, unit };
        var origins = fields.Select(field => field.TranslatePoint(new Point(), view)).ToArray();
        Require(origins.All(point => Math.Abs(point.Y - origins[0].Y) < 0.1)
            && origins.Zip(origins.Skip(1), (right, left) => right.X > left.X).All(ordered => ordered)
            && fields.All(field => field.ActualWidth >= 45)
            && formula.ActualWidth >= 120 && unit.ActualWidth >= 90,
            "Detergent formula, weight, quantity and unit must fit one line in the requested RTL order.");
        CheckShooyandeRows();
        Click((Button)view.FindName("AddShooyandeRowButton"));
        var exampleSecond = DetergentRows(view)[1];
        exampleSecond.Formula.Text = "BL-F02-A5";
        exampleSecond.Weight.Text = "17";
        exampleSecond.Quantity.Text = "۲۴";
        view.UpdateLayout();
        return view;
    }

    private static void CheckShooyandeRows()
    {
        var view = NewView();
        var categories = (ComboBox)view.FindName("CategoryBox");
        categories.SelectedIndex = 1;
        var add = (Button)view.FindName("AddShooyandeRowButton");
        var apply = (Button)view.FindName("AddLineButton");
        var lines = (ItemsControl)view.FindName("LinesList");
        Require(!apply.IsEnabled && apply.Content as string == "افزودن به برگه", "An empty detergent list must have a separate disabled add-to-sheet action.");
        Click(add);
        Require(DetergentRows(view).Count == 2 && lines.Items.Count == 0,
            "Add row must create an editable detergent row without adding a sheet line.");
        var first = DetergentRows(view)[0];
        var second = DetergentRows(view)[1];
        Fill(first, "KA-F08-A10", "20", "۷۸");
        Fill(second, "KA-F08-A10", "17", "۱۲");
        second.Weight.Text = "W1000";
        Require(second.Unit.SelectedItem as string == "جامبو فله ای" && first.Unit.SelectedItem as string == "جامبو 25 کیسه",
            "A recommendation on an added row must affect that row alone.");
        second.Weight.Text = "17";
        second.Unit.SelectedItem = "جامبو 50 کیسه";
        categories.SelectedIndex = 2;
        ((TextBox)view.FindName("QuantityBox")).Text = "۹۹";
        categories.SelectedIndex = 0;
        categories.SelectedIndex = 1;
        Require(first.Quantity.Text == "۷۸" && second.Quantity.Text == "۱۲" && first.Formula.Text == "KA-F08-A10"
            && second.Weight.Text == "17" && second.Unit.SelectedItem as string == "جامبو 50 کیسه",
            "Switching categories must preserve all detergent inputs without sharing the metabisulfite quantity.");
        Click(apply);
        Require(Codes(lines).SequenceEqual(new[] { "KA-F08-A10-W20", "KA-F08-A10-W17" })
            && first.Quantity.Text.Length == 0 && second.Quantity.Text.Length == 0
            && second.Weight.Text == "17" && second.Unit.SelectedItem as string == "جامبو 50 کیسه",
            "Add to sheet must transfer every filled detergent row in order, then clear only quantities.");
        first.Quantity.Text = "۹";
        Edit(view, 1);
        Require(lines.Items.Count == 1 && first.Quantity.Text == "۹" && second.Quantity.Text == "۱۲" && second.Weight.Text == "17"
            && second.Unit.SelectedItem as string == "جامبو 50 کیسه",
            "Editing a detergent sheet row must restore it into an empty input row without overwriting pending quantities.");
        second.Formula.Clear();
        Click(apply);
        Require(lines.Items.Count == 1 && first.Quantity.Text == "۹" && second.Quantity.Text == "۱۲"
            && ((FrameworkElement)view.FindName("ValidationMessage")).Visibility == Visibility.Visible
            && !TryReport(view, out _),
            "An incomplete filled row must stop transfer/export without discarding any of the other inputs.");
        Require(TryReport(view, out var printable, sheetOnly: true)
            && printable!.Lines.Single().Quantity == 78 && first.Quantity.Text == "۹" && second.Quantity.Text == "۱۲",
            "Printing must use only the transferred row and preserve both pending rows.");
        second.Formula.Text = "BL-F02-A5";
        Require(TryReport(view, out var pending) && pending!.Lines.Count == 3,
            "Export before transfer must include every pending detergent row exactly once.");

        var full = NewView();
        ((ComboBox)full.FindName("CategoryBox")).SelectedIndex = 1;
        var fullAdd = (Button)full.FindName("AddShooyandeRowButton");
        var fullApply = (Button)full.FindName("AddLineButton");
        var fullLines = (ItemsControl)full.FindName("LinesList");
        while (DetergentRows(full).Count < DeliveryReport.MaxLines) Click(fullAdd);
        foreach (var row in DetergentRows(full)) Fill(row, "KA-F08-A10", "20", "۱");
        Require(!fullAdd.IsEnabled, "Detergent inputs must respect the seven-row capacity.");
        Click(fullApply);
        Require(fullLines.Items.Count == 7 && DetergentRows(full).All(row => row.Quantity.Text.Length == 0),
            "All seven detergent inputs must transfer to the fixed-size sheet.");
        foreach (var row in DetergentRows(full)) row.Quantity.Text = "۲";
        var quantities = DetergentRows(full).Select(row => row.Quantity.Text).ToArray();
        Click(fullApply);
        Edit(full, 0);
        Require(fullLines.Items.Count == 7 && DetergentRows(full).Select(row => row.Quantity.Text).SequenceEqual(quantities),
            "A full sheet or full input list must not lose sheet rows or unfinished quantities.");
        DetergentRows(full)[^1].Quantity.Clear();
        Edit(full, 0);
        Require(fullLines.Items.Count == 6 && DetergentRows(full)[^1].Quantity.Text == "۱",
            "Editing must use an available input row and take only that line off the sheet.");
        DetergentRows(full)[1].Formula.Text = "BL-F02-A5";
        Click(DetergentRows(full)[0].Remove);
        Require(DetergentRows(full).Count == 6 && fullAdd.IsEnabled && DetergentRows(full)[0].Formula.Text == "BL-F02-A5"
            && fullLines.Items.Count == 6,
            "Removing the first input must preserve the following rows and leave sheet lines unchanged.");
        Click(DetergentRows(full)[^1].Remove);
        Require(DetergentRows(full).Count == 5, "Extra detergent rows must have working remove buttons.");

        static void Fill(DetergentRow row, string formula, string weight, string quantity)
        { row.Formula.Text = formula; row.Weight.Text = weight; row.Quantity.Text = quantity; }
    }

    private static TextBox PreviewCodeCell(DeliveryEntryView view) =>
        VoucherCell((DeliveryVoucherPage)view.FindName("PreviewVoucher"), 0, 4);

    private static TextBox VoucherCell(DeliveryVoucherPage voucher, int row, int column)
    {
        var rows = (Grid)voucher.FindName("DataRows");
        return (TextBox)rows.Children.OfType<Border>().Single(cell =>
            cell.Child is TextBox && Grid.GetRow(cell) == row && Grid.GetColumn(cell) == column).Child;
    }

    private static bool TryReport(DeliveryEntryView view, out DeliveryReport? report, bool sheetOnly = false)
    {
        object?[] args = { null, null, sheetOnly };
        var valid = (bool)typeof(DeliveryEntryView).GetMethod("TryBuildReport", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(view, args)!;
        report = args[0] as DeliveryReport;
        return valid;
    }

    private sealed record DetergentRow(TextBox Formula, TextBox Weight, TextBox Quantity, ComboBox Unit, Button Remove);
    private static List<DetergentRow> DetergentRows(DeliveryEntryView view)
    {
        var rows = new List<DetergentRow> { new((TextBox)view.FindName("FormulaBox"), (TextBox)view.FindName("WeightBox"),
            (TextBox)view.FindName("QuantityBox"), (ComboBox)view.FindName("UnitBox"), (Button)view.FindName("FirstShooyandeRemoveButton")) };
        rows.AddRange(((StackPanel)view.FindName("ShooyandeExtraRows")).Children.OfType<Border>().Select(border =>
        {
            var grid = (Grid)border.Child;
            T Cell<T>(int column) where T : UIElement => grid.Children.OfType<T>().Single(child => Grid.GetColumn(child) == column);
            return new DetergentRow(Cell<TextBox>(0), Cell<TextBox>(2), Cell<TextBox>(4), Cell<ComboBox>(6), Cell<Button>(8));
        }));
        return rows;
    }

    private static bool TryLine(DeliveryEntryView view, out ReportLine? line)
    {
        object?[] args = { null, null };
        var valid = (bool)typeof(DeliveryEntryView).GetMethod("TryBuildLine", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(view, args)!;
        line = args[0] as ReportLine;
        return valid;
    }

    private sealed record EntryRow(ComboBox Code, TextBox Quantity, ComboBox Weight, ComboBox Unit, Button Remove);

    private static List<EntryRow> Rows(DeliveryEntryView view) => ((StackPanel)view.FindName("RavansazRows"))
        .Children.OfType<Border>().Skip(1).Select(border =>
        {
            var grid = (Grid)border.Child;
            T Cell<T>(int column) where T : UIElement => grid.Children.OfType<T>().Single(child => Grid.GetColumn(child) == column);
            return new EntryRow(Cell<ComboBox>(0), Cell<TextBox>(2), Cell<ComboBox>(4), Cell<ComboBox>(6), Cell<Button>(8));
        }).ToList();

    private static IEnumerable<string> Codes(ItemsControl lines) => lines.Items.Cast<object>()
        .Select(item => (string)item.GetType().GetProperty("Code")!.GetValue(item)!);

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void Edit(DeliveryEntryView view, int index) => typeof(DeliveryEntryView)
        .GetMethod("EditLine_Click", BindingFlags.Instance | BindingFlags.NonPublic)!
        .Invoke(view, new object[] { new Button { Tag = index }, new RoutedEventArgs(Button.ClickEvent) });

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
