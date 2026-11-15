using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ParSulfiteDashboard.Controls;
using ParSulfiteDashboard.Models;
using ParSulfiteDashboard.Services;
using ParSulfiteDashboard.Utils;

namespace ParSulfiteDashboard.Views;

/// <summary>
/// The daily delivery form. A report is one voucher page of up to seven
/// product lines: each line is entered in the fields and added to the page,
/// then ثبت اطلاعات files the whole page at once and starts a fresh one. The
/// preview beside the fields is the page the export writes.
/// </summary>
public partial class DeliveryEntryView : UserControl
{
    private static readonly string[] PersianMonthNames =
    {
        "فروردین", "اردیبهشت", "خرداد", "تیر", "مرداد", "شهریور",
        "مهر", "آبان", "آذر", "دی", "بهمن", "اسفند",
    };

    /// <summary>
    /// ToString is what the ComboBox renders; without this override the
    /// record's auto-generated form ("NumberOption { Value = 1405, ... }")
    /// shows up in the year/day dropdowns.
    /// </summary>
    private record NumberOption(int Value, string Display)
    {
        public override string ToString() => Display;
    }

    /// <summary>One row of the page's line list, as the list shows it.</summary>
    private record LineItem(
        int Index, string Number, string Code, string Detail, Color Fill,
        string CategoryName, Color TagFill, Color TagInk);

    /// <summary>
    /// Each category's colour on the line list — a pale fill and the ink on
    /// it — so a page of mixed products can be read at a glance.
    /// </summary>
    private static (Color Fill, Color Ink) CategoryColors(ProductCategory category) =>
        ProductCatalog.Current(category) switch
        {
            ProductCategory.Ravansaz => (Color.FromRgb(0xDB, 0xEA, 0xFE), Color.FromRgb(0x1E, 0x40, 0xAF)),
            ProductCategory.Shooyande => (Color.FromRgb(0xD1, 0xFA, 0xE5), Color.FromRgb(0x04, 0x78, 0x57)),
            _ => (Color.FromRgb(0xFE, 0xF3, 0xC7), Color.FromRgb(0xB4, 0x53, 0x09)),
        };

    /// <summary>Latest Persian year offered in the year dropdown.</summary>
    private const int LastSelectableYear = 1420;

    /// <summary>A شوینده code as <see cref="ShooyandeProductCode"/> makes it, e.g. SL-F02-A5-W17.</summary>
    private static readonly Regex ShooyandeCode = new(@"^([A-Z]+)-F(\d{2})-(A\d+)-W(\d+)$");
    private static readonly Regex ShooyandeFormula = new(@"^([A-Z]+)-F(\d{1,2})-A(\d{1,2})$");

    private enum SignatureRole { LabOfficer, WarehouseReceiver, ProductionDeliverer }

    private readonly AppDataStore _dataStore;
    private readonly ExcelReportService _excelReportService = new();
    private readonly PersianCalendar _persianCalendar = new();
    private Dictionary<SignatureRole, SignatureSlot> _signatureSlots = new();
    private ProductCategory? _selectedCategory;

    private sealed record HistoryHeader(DateTime Date, string Number);
    private sealed record HistoryFields(string Formula, string Weight,
        object? Code, object? RavansazWeight, string CustomWeight, object? Unit, string CustomUnit,
        string Quantity, string LabNo, int? EditingIndex);
    private bool _rememberHistoryDrafts;

    /// <summary>
    /// One category's report as it is being filled. روانساز, شوینده and متابی
    /// سولفیت are reported on forms of their own, so each keeps its own page —
    /// lines, suggestion and signatures — and switching category switches page.
    /// </summary>
    private sealed class ReportPage
    {
        public HistoryHeader? Header { get; set; }
        public HistoryFields? Fields { get; set; }
        /// <summary>The lines added so far, in row order.</summary>
        public List<ReportLine> Lines { get; } = new();

        /// <summary>The row being changed, while one is loaded back into the fields.</summary>
        public int? EditingIndex { get; set; }

        /// <summary>
        /// The category's last report's lines, offered on an empty page as a
        /// starting point — most days deliver much the same products. They are
        /// not lines of this report until they are written in or filed.
        /// </summary>
        public List<ReportLine> SuggestedLines { get; set; } = new();

        /// <summary>The date the suggestion was carried from, for the notice.</summary>
        public DateTime SuggestedFrom { get; set; }

        /// <summary>Whether the suggestion is still on offer, or has been dropped.</summary>
        public bool SuggestionOffered { get; set; }

        /// <summary>Which signatures are on the page; each starts on.</summary>
        public Dictionary<SignatureRole, bool> Signatures { get; } = new();
    }

    private readonly Dictionary<ProductCategory, ReportPage> _pages =
        AppDataStore.Categories.ToDictionary(category => category, _ => new ReportPage());

    /// <summary>The page of the category selected — the one on show and being filled.</summary>
    private ReportPage Page => _pages[_selectedCategory ?? ProductCategory.Ravansaz];

    /// <summary>Room kept under the sheet for the suggestion floating over the preview's foot.</summary>
    /// <remarks>
    /// The box and its margin, less the margin the sheet already keeps below
    /// itself, plus a small gap.
    /// </remarks>
    private const double SuggestionClearance = 52;

    /// <summary>The suggestion shows only while the page has nothing of its own.</summary>
    private bool ShowSuggestion(int pendingCount) =>
        pendingCount == 0 && Page.SuggestionOffered && Page.Lines.Count == 0 && Page.SuggestedLines.Count > 0;

    private int CurrentLabNo => _selectedCategory != ProductCategory.Metabisulfite
        && TryParseCount(LabNoBox.Text, out var labNo) ? labNo : 0;

    /// <summary>
    /// True until the constructor finishes. Property values set in XAML raise
    /// their change events part-way through InitializeComponent, when the
    /// controls declared below them do not exist yet and a preview refresh
    /// would throw.
    /// </summary>
    private bool _isInitializing = true;

    /// <summary>Set while a line is being written back into the fields.</summary>
    private bool _isLoadingLine;

    private double _zoomLevel = 1.0;
    private bool _isSettingZoomBox;
    private DateTime _systemDay = DateTime.Today;
    private int _automaticReportNumber;
    private const double ZoomStep = 0.1;
    private const double MinZoom = 0.5;
    private const double MaxZoom = 3.0;

    public DeliveryEntryView(AppDataStore dataStore)
    {
        _dataStore = dataStore;

        InitializeComponent();

        InitializePersianDatePicker();
        InitializeSignatureSlots();

        RavansazWeightBox.ItemsSource = WithCustom(ProductCatalog.RavansazWeights);
        RavansazWeightBox.SelectedIndex = 0;

        BuildProductRows();
        BuildShooyandeRows();
        BuildMetabisulfiteRows();

        // Everything from here on works on controls the XAML has finished
        // building, so the change events they raise are safe to run.
        _isInitializing = false;

        CategoryBox.SelectedIndex = 0;

        UpdateReportNumber();
        foreach (var category in AppDataStore.Categories) LoadSuggestion(category);
        ApplyZoom();
        RefreshPage();

        var dayTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        dayTimer.Tick += (_, _) => RefreshSystemDay(DateTime.Today);
        Loaded += (_, _) =>
        {
            RefreshSystemDay(DateTime.Today);
            dayTimer.Start();
        };
        Unloaded += (_, _) => dayTimer.Stop();
    }

    /// <summary>
    /// Takes the category's last report's lines as the suggestion for its page.
    /// Copies, so working on them never reaches back into what is already filed.
    /// </summary>
    private void LoadSuggestion(ProductCategory category)
    {
        var page = _pages[category];
        var latest = _dataStore.LatestReport(category);

        page.SuggestedLines = latest?.Lines.Select(line => CopyLine(line)).ToList() ?? new List<ReportLine>();

        page.SuggestedFrom = latest?.ReportDate ?? default;
        page.SuggestionOffered = page.SuggestedLines.Count > 0;
    }

    /// <summary>
    /// Makes the suggestion this report's own lines when the operator accepts or edits it.
    /// </summary>
    private void TakeUpSuggestion()
    {
        if (!ShowSuggestion(PendingLines().Count)) return;

        Page.Lines.AddRange(SuggestedReportLines());
        Page.SuggestionOffered = false;
    }

    private IEnumerable<ReportLine> SuggestedReportLines()
    {
        var labNo = CurrentLabNo;
        return Page.SuggestedLines.Select(line => CopyLine(line, labNo));
    }

    private static ReportLine CopyLine(ReportLine line, int? labNo = null) => new()
    {
        Category = ProductCatalog.Current(line.Category),
        ProductCode = line.ProductCode,
        Quantity = line.Quantity,
        Unit = line.Category == ProductCategory.Metabisulfite && line.Unit == "جامبو فله ای"
            ? ProductCatalog.MetabisulfiteJumboUnit : line.Unit,
        LabNo = labNo ?? line.LabNo,
    };

    private void DismissSuggestion_Click(object sender, RoutedEventArgs e)
    {
        Page.SuggestionOffered = false;
        RefreshPage();
    }

    private void UseSuggestion_Click(object sender, RoutedEventArgs e)
    {
        TakeUpSuggestion();
        RefreshPage();
    }

    private void Field_Changed(object sender, RoutedEventArgs e)
    {
        if (_selectedCategory == ProductCategory.Shooyande) UpdateShooyandeRows();
        RefreshPreview();
    }

    // -------------------------------------------------------------- روانساز

    /// <summary>One product's row on the روانساز list.</summary>
    private sealed record ProductRow(
        ComboBox Code, Border Row, ComboBox Weight, TextBox Quantity, ComboBox Unit, Button Remove);

    private readonly List<ProductRow> _productRows = new();

    /// <summary>
    /// The روانساز table's columns, right to left: code, count, weight, unit.
    /// The count sits beside the code because it is the one thing usually
    /// typed; weight and unit mostly stay as they come.
    /// </summary>
    private static readonly double[] ProductColumns = { 96, 4, 50, 4, 78, 4, 0, 4, 24 };

    private static readonly FontFamily LatinFont = new("Segoe UI,Tahoma,Arial");

    /// <summary>A row of the روانساز table, header or product, on the shared columns.</summary>
    private static Grid ProductGrid()
    {
        var grid = new Grid();
        foreach (var width in ProductColumns)
            grid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = width > 0 ? new GridLength(width) : new GridLength(1, GridUnitType.Star),
            });
        return grid;
    }

    /// <summary>
    /// Starts the روانساز table with one product picker and its quantity,
    /// weight and unit. More editable rows are added as needed.
    /// </summary>
    private void BuildProductRows()
    {
        var header = ProductGrid();
        foreach (var (text, column) in new[] { ("کد کالا", 0), ("مقدار", 2), ("وزن", 4), ("واحد", 6) })
        {
            var cell = new TextBlock
            {
                Text = text,
                Style = (Style)FindResource("TableHeading"),
                // The count's heading sits over the middle of its box, as the digits do.
                HorizontalAlignment = column == 2 ? HorizontalAlignment.Center : HorizontalAlignment.Stretch,
            };
            Grid.SetColumn(cell, column);
            header.Children.Add(cell);
        }

        RavansazRows.Children.Add(new Border { Style = (Style)FindResource("TableHead"), Child = header });

        AddProductRow();
    }

    private ProductRow? AddProductRow(string? selectedCode = null)
    {
        if (_productRows.Count >= DeliveryReport.MaxLines) return null;

        selectedCode ??= ProductCatalog.RavansazCodes.FirstOrDefault(code =>
            !_productRows.Any(row => row.Code.SelectedItem as string == code)) ?? ProductCatalog.RavansazCodes[0];

        var row = ProductGrid();
        var codePicker = new ComboBox
        {
            Style = (Style)FindResource("CellComboBox"),
            ItemsSource = ProductCatalog.RavansazCodes.Append(selectedCode).Distinct().ToArray(),
            ItemTemplate = (DataTemplate)FindResource("ProductCodeItem"),
            FontFamily = LatinFont,
            FlowDirection = FlowDirection.LeftToRight,
            Padding = new Thickness(2, 0, 2, 0),
            SelectedItem = selectedCode,
        };

        // Weight and unit can still be typed for a one-off delivery.
        var weight = new ComboBox
        {
            Style = (Style)FindResource("CellComboBox"),
            ItemsSource = ProductCatalog.RavansazWeights,
            IsEditable = true,
            FontFamily = LatinFont,
            FlowDirection = FlowDirection.LeftToRight,
            FontSize = 15,
            Padding = new Thickness(2, 0, 2, 0),
            Text = ProductCatalog.RavansazWeights[0],
        };

        var quantity = new TextBox { Style = (Style)FindResource("CellTextBox"), MaxLength = 6 };
        quantity.PreviewTextInput += PersianDigitsOnly_PreviewTextInput;
        quantity.PreviewKeyDown += ProductQuantity_PreviewKeyDown;
        quantity.TextChanged += Field_Changed;
        quantity.TextChanged += (_, _) => UpdateProductRows();

        var unit = new ComboBox
        {
            Style = (Style)FindResource("CellComboBox"),
            ItemsSource = ProductCatalog.RavansazUnits,
            ItemTemplate = (DataTemplate)FindResource("CompactUnitItem"),
            IsEditable = true,
            FontSize = (double)FindResource("CompactUnitFontSize"),
            Padding = new Thickness(4, 0, 4, 0),
            Text = ProductCatalog.RecommendedRavansazUnit(selectedCode, NormaliseWeight(weight.Text))
                ?? ProductCatalog.RavansazUnits[0],
        };

        void RecommendUnit()
        {
            if (codePicker.SelectedItem is string code &&
                ProductCatalog.RecommendedRavansazUnit(code, NormaliseWeight(weight.Text)) is { } recommended)
                unit.Text = recommended;
        }

        codePicker.SelectionChanged += (_, _) =>
        {
            RecommendUnit();
            RefreshPreview();
        };
        weight.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent,
            new TextChangedEventHandler((_, _) => RecommendUnit()));
        weight.SelectionChanged += (_, _) =>
        {
            RecommendUnit();
            RefreshPreview();
        };
        unit.SelectionChanged += Field_Changed;
        weight.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent, new TextChangedEventHandler(Field_Changed));
        unit.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent, new TextChangedEventHandler(Field_Changed));

        var remove = new Button
        {
            Style = (Style)FindResource("RowDeleteButton"),
            Width = 24,
            Height = 28,
            Margin = new Thickness(0),
            ToolTip = "حذف ردیف",
        };
        Add(codePicker, 0);
        Add(quantity, 2);
        Add(weight, 4);
        Add(unit, 6);
        Add(remove, 8);

        var line = new Border { Style = (Style)FindResource("TableRow"), Child = row };
        var productRow = new ProductRow(codePicker, line, weight, quantity, unit, remove);
        RavansazRows.Children.Add(line);
        _productRows.Add(productRow);
        remove.Click += (_, _) =>
        {
            if (_productRows.Count <= 1) return;
            _productRows.Remove(productRow);
            RavansazRows.Children.Remove(line);
            UpdateProductRows();
            RefreshPreview();
        };

        UpdateProductRows();
        return productRow;

        void Add(UIElement element, int column)
        {
            Grid.SetColumn(element, column);
            row.Children.Add(element);
        }
    }

    private void AddProductRow_Click(object sender, RoutedEventArgs e)
    {
        var row = AddProductRow();
        if (row is null) return;
        row.Code.Focus();
        row.Code.IsDropDownOpen = true;
    }

    /// <summary>
    /// Tints the rows that will become lines of the report, and says on the
    /// button how many there are — it has nothing to add until one has a count.
    /// </summary>
    private void UpdateProductRows()
    {
        var filled = 0;
        for (var index = 0; index < _productRows.Count; index++)
        {
            var row = _productRows[index];
            var isFilled = !string.IsNullOrWhiteSpace(row.Quantity.Text);
            if (isFilled) filled++;

            row.Row.Background = isFilled ? (Brush)FindResource("BrandLightBrush") : Brushes.Transparent;
            row.Code.Foreground = (Brush)FindResource(isFilled ? "BrandBrush" : "TextPrimaryBrush");
            row.Remove.IsEnabled = _productRows.Count > 1;
            System.Windows.Automation.AutomationProperties.SetName(row.Code, $"کد کالا ردیف {Persian(index + 1)}");
            System.Windows.Automation.AutomationProperties.SetName(row.Quantity, $"مقدار ردیف {Persian(index + 1)}");
            System.Windows.Automation.AutomationProperties.SetName(row.Remove, $"حذف ردیف {Persian(index + 1)}");
        }

        AddProductRowButton.IsEnabled = _productRows.Count < DeliveryReport.MaxLines;
        AddRavansazButton.IsEnabled = filled > 0 && Page.Lines.Count < DeliveryReport.MaxLines;
        AddRavansazButton.Content = filled > 1 ? $"افزودن {Persian(filled)} ردیف به برگه" : "افزودن به برگه";
    }

    /// <summary>
    /// ↑ and ↓ step between the counts, and Enter goes on to the next one — or,
    /// from the last, to the button. Enter would otherwise reach ثبت اطلاعات,
    /// the page's default button, and file the report half filled in.
    /// </summary>
    private void ProductQuantity_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var index = _productRows.FindIndex(row => row.Quantity == sender);
        if (index < 0) return;

        var step = e.Key switch
        {
            Key.Down or Key.Enter => 1,
            Key.Up => -1,
            _ => 0,
        };
        if (step == 0) return;

        e.Handled = true;
        var next = index + step;

        if (next >= 0 && next < _productRows.Count)
        {
            _productRows[next].Quantity.Focus();
            _productRows[next].Quantity.SelectAll();
        }
        else if (next == _productRows.Count && AddRavansazButton.IsEnabled)
        {
            AddRavansazButton.Focus();
        }
    }

    /// <summary>
    /// The lines the روانساز list is holding: one for every row with a count
    /// on it, in the order the products are listed.
    /// </summary>
    private List<ReportLine> ProductRowLines() => _productRows
        .Where(row => !string.IsNullOrWhiteSpace(row.Quantity.Text))
        .Select(BuildRavansazLine)
        .ToList();

    private ReportLine BuildRavansazLine(ProductRow row)
    {
        var code = row.Code.SelectedItem as string;
        var weight = NormaliseWeight(row.Weight.Text);
        return new ReportLine
        {
            Category = ProductCategory.Ravansaz,
            ProductCode = code is null ? string.Empty : (weight is null ? code : $"{code}-{weight}").ToUpperInvariant(),
            Quantity = TryParseCount(row.Quantity.Text, out var quantity) ? quantity : 0,
            Unit = row.Unit.Text.Trim(),
            LabNo = CurrentLabNo,
        };
    }

    /// <summary>A weight as the code carries it: «۷۵۰» and «w750» both read W750.</summary>
    private static string? NormaliseWeight(string text)
    {
        var weight = PersianDigits.ToLatin(text.Trim());
        if (weight.Length == 0) return null;

        return weight.StartsWith("W", StringComparison.OrdinalIgnoreCase)
            ? "W" + weight[1..]
            : "W" + weight;
    }

    /// <summary>Puts every filled row of the روانساز list onto the page.</summary>
    private void AddRavansaz_Click(object sender, RoutedEventArgs e)
    {
        ValidationMessage.Visibility = Visibility.Collapsed;

        var lines = ProductRowLines();
        if (lines.Count == 0)
        {
            ShowValidationError("مقدار حداقل یک کالا را وارد کنید.");
            return;
        }

        for (var index = 0; index < lines.Count; index++)
        {
            if (MissingOn(lines[index]) is not { } missing) continue;
            ShowValidationError($"ردیف {Persian(index + 1)}: {missing} را کامل کنید.");
            return;
        }

        if (Page.Lines.Count + lines.Count > DeliveryReport.MaxLines)
        {
            ShowValidationError(
                $"برگه {Persian(DeliveryReport.MaxLines)} ردیف جا دارد و این {Persian(lines.Count)} ردیف جا نمی‌شود.");
            return;
        }

        // Entered by hand, so the last report's suggestion steps aside.
        Page.SuggestionOffered = false;
        Page.Lines.AddRange(lines);

        foreach (var row in _productRows) row.Quantity.Clear();

        RefreshPage();
        _productRows[0].Quantity.Focus();
    }

    /// <summary>Takes a line back off the page and onto the روانساز list, to be changed there.</summary>
    private bool TryLoadIntoProductRows(ReportLine line)
    {
        var split = line.ProductCode.LastIndexOf("-W", StringComparison.OrdinalIgnoreCase);
        var code = split < 0 ? line.ProductCode : line.ProductCode[..split];

        // Reuse only an empty row, so loading a second delivery of the same
        // product never overwrites a quantity that is still being entered.
        var row = _productRows.FirstOrDefault(r => r.Quantity.Text.Trim().Length == 0 &&
            string.Equals(r.Code.SelectedItem as string, code, StringComparison.OrdinalIgnoreCase))
            ?? _productRows.FirstOrDefault(r => r.Quantity.Text.Trim().Length == 0)
            ?? AddProductRow(code);
        if (row is null) return false;

        if (!row.Code.Items.Contains(code))
            row.Code.ItemsSource = row.Code.Items.Cast<string>().Append(code).ToArray();
        row.Code.SelectedItem = code;
        row.Weight.Text = split < 0 ? string.Empty : line.ProductCode[(split + 1)..];
        row.Unit.Text = line.Unit;
        row.Quantity.Text = PersianDigits.ToPersian(line.Quantity.ToString());
        return true;
    }

    // ------------------------------------------------------------------ lines

    /// <summary>
    /// Adds the line in the fields to the next free row — or, while a row is
    /// being edited, puts it back in that row.
    /// </summary>
    private void AddLine_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedCategory == ProductCategory.Metabisulfite)
        {
            AddMetabisulfiteToSheet_Click(sender, e);
            return;
        }
        if (_selectedCategory == ProductCategory.Shooyande)
        {
            AddShooyandeToSheet();
            return;
        }
        ValidationMessage.Visibility = Visibility.Collapsed;

        if (!TryBuildLine(out var line, out var error))
        {
            ShowValidationError(error!);
            return;
        }

        // A line entered by hand is this report's own, so the suggestion steps
        // aside rather than being added underneath it.
        Page.SuggestionOffered = false;

        if (Page.EditingIndex is int index)
        {
            Page.Lines[index] = line!;
            StopEditing();
        }
        else if (Page.Lines.Count >= DeliveryReport.MaxLines)
        {
            ShowValidationError(
                $"این برگه {Persian(DeliveryReport.MaxLines)} ردیف دارد و پر است. آن را ثبت کنید تا برگه تازه‌ای شروع شود.");
            return;
        }
        else
        {
            Page.Lines.Add(line!);
        }

        // The next line is usually the same product in another quantity, so
        // only the quantity is cleared.
        QuantityBox.Clear();
        RefreshPage();
        QuantityBox.Focus();
    }

    /// <summary>Loads a row back into the fields so it can be changed.</summary>
    private void EditLine_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: int index } || index >= Page.Lines.Count) return;

        ValidationMessage.Visibility = Visibility.Collapsed;
        var line = Page.Lines[index];

        // A روانساز line goes back onto its own row of the list, which is
        // where it was filled in; taking it off the page is what makes that
        // row the live one again.
        if (line.Category is ProductCategory.Ravansaz or ProductCategory.Shooyande or ProductCategory.Metabisulfite)
        {
            CategoryBox.SelectedItem = CategoryBox.Items.Cast<ComboBoxItem>()
                .FirstOrDefault(item => item.Tag as string == line.Category.ToString());

            var loaded = line.Category switch
            {
                ProductCategory.Ravansaz => TryLoadIntoProductRows(line),
                ProductCategory.Shooyande => TryLoadIntoShooyandeRows(line),
                _ => TryLoadIntoMetabisulfiteRows(line),
            };
            if (loaded)
            {
                Page.Lines.RemoveAt(index);
                RefreshPage();
                return;
            }

            ShowValidationError("همه ردیف‌های ورود کالا پر هستند؛ ابتدا آن‌ها را به برگه اضافه کنید یا یک ردیف را خالی کنید.");
            return;
        }

        Page.EditingIndex = index;
        LoadLine(line);

        AddLineButton.Content = $"ذخیره ردیف {Persian(index + 1)}";
        CancelEditButton.Visibility = Visibility.Visible;

        RefreshPage();
        QuantityBox.Focus();
        QuantityBox.SelectAll();
    }

    private void CancelEdit_Click(object sender, RoutedEventArgs e)
    {
        StopEditing();
        QuantityBox.Clear();
        RefreshPage();
    }

    private void RemoveLine_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: int index } || index >= Page.Lines.Count) return;

        Page.Lines.RemoveAt(index);

        // The row being edited is gone, or has moved up one.
        if (Page.EditingIndex == index) StopEditing();
        else if (Page.EditingIndex > index) Page.EditingIndex--;

        RefreshPage();
    }

    private void StopEditing()
    {
        Page.EditingIndex = null;
        AddLineButton.Content = _selectedCategory == ProductCategory.Shooyande ? "افزودن به برگه" : "افزودن ردیف";
        CancelEditButton.Visibility = Visibility.Collapsed;
    }

    /// <summary>Writes a line into the fields: its category, code, quantity, unit and Lab.No.</summary>
    private void LoadLine(ReportLine line)
    {
        _isLoadingLine = true;
        try
        {
            CategoryBox.SelectedItem = CategoryBox.Items.Cast<ComboBoxItem>()
                .FirstOrDefault(item => item.Tag as string == line.Category.ToString());

            if (line.Category == ProductCategory.Shooyande)
            {
                var match = ShooyandeCode.Match(line.ProductCode);
                if (match.Success)
                {
                    FormulaBox.Text = $"{match.Groups[1].Value}-F{match.Groups[2].Value}-{match.Groups[3].Value}";
                    WeightBox.Text = match.Groups[4].Value;
                }
            }
            else if (line.Category == ProductCategory.Ravansaz)
            {
                LoadRavansazCode(line.ProductCode);
            }
            else
            {
                SimpleCodeBox.SelectedItem = line.ProductCode;
            }

            LoadUnit(line.Unit);
            QuantityBox.Text = PersianDigits.ToPersian(line.Quantity.ToString());

            // After the category, whose change refills Lab.No with the worked-out
            // number: the row keeps the one it was added with.
            LabNoBox.Text = PersianDigits.ToPersian(line.LabNo.ToString());
        }
        finally
        {
            _isLoadingLine = false;
        }

        CustomWeightBox.Visibility = IsCustom(RavansazWeightBox.SelectedItem) ? Visibility.Visible : Visibility.Collapsed;
        ApplyCustomUnitVisibility();
        UpdateComposedCodePreview();
    }

    /// <summary>
    /// Splits a روانساز code back into the code and the weight it ends in, so
    /// both land on the control they came from. A weight that is not one of the
    /// offered ones goes into the box as a typed one.
    /// </summary>
    private void LoadRavansazCode(string productCode)
    {
        var split = productCode.LastIndexOf("-W", StringComparison.OrdinalIgnoreCase);
        var code = split < 0 ? productCode : productCode[..split];
        var weight = split < 0 ? null : productCode[(split + 1)..];

        SimpleCodeBox.SelectedItem = ProductCatalog.RavansazCodes
            .FirstOrDefault(option => option.Equals(code, StringComparison.OrdinalIgnoreCase)) ?? code;

        var offered = weight is null
            ? null
            : ProductCatalog.RavansazWeights.FirstOrDefault(w => w.Equals(weight, StringComparison.OrdinalIgnoreCase));

        if (offered is not null)
        {
            RavansazWeightBox.SelectedItem = offered;
            CustomWeightBox.Clear();
        }
        else
        {
            RavansazWeightBox.SelectedItem = ProductCatalog.CustomOption;
            // The stored weight carries its W; the box holds only the number.
            CustomWeightBox.Text = weight?.TrimStart('W', 'w') ?? string.Empty;
        }
    }

    /// <summary>
    /// Puts a unit back on the picker, or in the box beside it when it is not
    /// one the category offers.
    /// </summary>
    private void LoadUnit(string unit)
    {
        var offered = UnitBox.Items.Cast<string>()
            .FirstOrDefault(option => option == unit && !IsCustom(option));

        if (offered is not null)
        {
            UnitBox.SelectedItem = offered;
            CustomUnitBox.Clear();
        }
        else if (UnitBox.Items.Cast<string>().Any(IsCustom))
        {
            UnitBox.SelectedItem = ProductCatalog.CustomOption;
            CustomUnitBox.Text = unit;
        }
    }

    /// <summary>Redraws everything that follows the page: the line list and the preview.</summary>
    private void RefreshPage()
    {
        if (_isInitializing) return;

        LinesList.ItemsSource = Page.Lines.Select((line, index) =>
        {
            var (tagFill, tagInk) = CategoryColors(line.Category);
            return new LineItem(
                index,
                Persian(index + 1),
                line.ProductCode,
                $"{Persian(line.Quantity)} × {line.Unit}" + (line.LabNo > 0 ? $"   ·   Lab.No {Persian(line.LabNo)}" : string.Empty),
                index == Page.EditingIndex ? Color.FromRgb(0xDB, 0xEA, 0xFE) : Colors.Transparent,
                ProductCatalog.DisplayName(line.Category),
                tagFill,
                tagInk);
        }).ToList();

        LinesTable.Visibility = Page.Lines.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        // The suggestion asks its question under the sheet, so the list still
        // says it is empty: the faint rows are not lines until taken up.
        LinesEmptyText.Visibility = Page.Lines.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        // Each tab over the preview says how many lines its page holds, so a
        // page started and left is not forgotten.
        ShowTabCount(RavansazTabCount, ProductCategory.Ravansaz);
        ShowTabCount(ShooyandeTabCount, ProductCategory.Shooyande);
        ShowTabCount(MetabisulfiteTabCount, ProductCategory.Metabisulfite);

        // A full page turns the count amber: the next line needs a new page.
        var isFull = Page.Lines.Count >= DeliveryReport.MaxLines;
        LineCountText.Text = $"{Persian(Page.Lines.Count)} از {Persian(DeliveryReport.MaxLines)}";
        LineCountPill.Background = new SolidColorBrush(isFull ? Color.FromRgb(0xFE, 0xF3, 0xC7) : Color.FromRgb(0xDB, 0xEA, 0xFE));
        LineCountText.Foreground = new SolidColorBrush(isFull ? Color.FromRgb(0xB4, 0x53, 0x09) : Color.FromRgb(0x1E, 0x40, 0xAF));

        // A full page takes no more rows; editing one of them still works.
        AddLineButton.IsEnabled = Page.EditingIndex is not null || Page.Lines.Count < DeliveryReport.MaxLines;
        if (_selectedCategory == ProductCategory.Ravansaz) UpdateProductRows();
        if (_selectedCategory == ProductCategory.Shooyande) UpdateShooyandeRows();

        if (_selectedCategory == ProductCategory.Metabisulfite) UpdateMetabisulfiteRows();

        RefreshPreview();
    }

    private void ShowTabCount(TextBlock count, ProductCategory category)
    {
        var lines = _pages[category].Lines.Count;

        count.Text = Persian(lines);
        ((FrameworkElement)count.Parent).Visibility = lines > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // ---------------------------------------------------------------- preview

    /// <summary>
    /// Redraws the voucher: the rows added so far, plus the line still in the
    /// fields, tinted, where it would go — in its own row while that row is
    /// being edited, otherwise in the next free one.
    /// </summary>
    private void RefreshPreview()
    {
        if (_isInitializing || _isLoadingLine) return;

        var pendingLines = PendingLines();
        var showingSuggestion = ShowSuggestion(pendingLines.Count);
        SuggestionPanel.Visibility = showingSuggestion ? Visibility.Visible : Visibility.Collapsed;
        var clearance = new Thickness(0, 0, 0, showingSuggestion ? SuggestionClearance : 0);
        if (PreviewScroller.Padding != clearance)
        {
            PreviewScroller.Padding = clearance;
            PreviewScroller.ScrollToTop();
        }
        if (showingSuggestion)
        {
            SuggestionTitle.Text = $"پیشنهاد از گزارش {PersianDate.Format(Page.SuggestedFrom)}";
            SuggestionText.Text =
                $"{Persian(Page.SuggestedLines.Count)} ردیف آن کم‌رنگ روی برگه آمده؛ با نوشتن روی برگه یا ثبت، همین‌ها ثبت می‌شود.";
        }

        var rows = showingSuggestion
            ? SuggestedReportLines().Select(ToSuggestedRow).ToList()
            : Page.Lines.Select(line => ToRow(line, isPending: false)).ToList();

        var editableRows = Math.Min(rows.Count + (pendingLines.Count == 0 ? 1 : 0), DeliveryReport.MaxLines);
        foreach (var pending in pendingLines)
        {
            if (Page.EditingIndex is int index && index < rows.Count) rows[index] = ToRow(pending, isPending: true);
            else if (rows.Count < DeliveryReport.MaxLines) rows.Add(ToRow(pending, isPending: true));
        }

        PreviewVoucher.Apply(new DeliveryVoucherSpec
        {
            // The lines on the page — or the suggestion standing in for them —
            // and the empty row under them that starts the next one.
            EditableRows = editableRows,
            ReportDate = GetSelectedDate(),
            // A number still being typed, or not a number at all, shows as empty.
            Number = TryParseReportNumber(out var number) ? number : null,
            Category = _selectedCategory ?? ProductCategory.Ravansaz,
            Rows = rows,
            LabOfficerSignature = IsSignatureApplied(SignatureRole.LabOfficer),
            WarehouseReceiverSignature = IsSignatureApplied(SignatureRole.WarehouseReceiver),
            ProductionDelivererSignature = IsSignatureApplied(SignatureRole.ProductionDeliverer),
        });

        VoucherNoticeText.Text = showingSuggestion
            ? $"پیشنهاد از گزارش قبلی — {Persian(Page.SuggestedLines.Count)} ردیف"
            : rows.Count == 0
                ? "برگه خالی"
                : $"{Persian(rows.Count)} ردیف از {Persian(DeliveryReport.MaxLines)}";
    }

    /// <summary>
    /// Takes up something written straight onto the voucher. The sheet only
    /// reports what was typed; what it means for the report is decided here,
    /// and anything that does not read as a value is dropped — the redraw at
    /// the end puts the cell back to what the report actually says.
    /// </summary>
    private void Voucher_CellEdited(object sender, VoucherEditEventArgs e)
    {
        ValidationMessage.Visibility = Visibility.Collapsed;

        switch (e.Field)
        {
            // Written in whichever digits came to hand; the form reads its
            // numbers in Persian ones, as the sheet prints them.
            case VoucherField.Number:
                ReportNumberBox.Text = PersianDigits.ToPersian(PersianDigits.ToLatin(e.Text));
                break;

            case VoucherField.Date:
                if (TryParsePersianDate(e.Text, out var date)) SelectDate(date);
                break;

            default:
                ApplyLineEdit(e);
                break;
        }

        RefreshPage();
    }

    /// <summary>
    /// Writes an edited cell back into the line it belongs to, or starts a
    /// line where the sheet had an empty row.
    /// </summary>
    private void ApplyLineEdit(VoucherEditEventArgs e)
    {
        if (e.Row < 0 || (_selectedCategory == ProductCategory.Metabisulfite && e.Field == VoucherField.LabNo)) return;
        if (e.Field is VoucherField.LabNo or VoucherField.Quantity
            ? !TryParseCount(e.Text, out _) : string.IsNullOrWhiteSpace(e.Text))
            return;
        // Writing in a suggested row is how the suggestion is taken up.
        TakeUpSuggestion();

        if (e.Row < Page.Lines.Count)
        {
            var line = Page.Lines[e.Row];
            WriteField(line, e.Field, e.Text);

            // The line being edited in the fields is the one on screen, so the
            // fields follow what was written on the sheet.
            if (Page.EditingIndex == e.Row) LoadLine(line);
            return;
        }

        if (e.Row == Page.Lines.Count && e.Row < DeliveryReport.MaxLines && PendingLines().Count == 0)
            StartLineFromSheet(e);
    }

    private static void WriteField(ReportLine line, VoucherField field, string text)
    {
        text = text.Trim();

        switch (field)
        {
            case VoucherField.LabNo when TryParseCount(text, out var labNo):
                line.LabNo = labNo;
                break;

            case VoucherField.Quantity when TryParseCount(text, out var quantity):
                line.Quantity = quantity;
                break;

            case VoucherField.Unit when text.Length > 0:
                line.Unit = text;
                break;

            // Written as it is wanted on the form: the pickers compose a code,
            // but a line on the page can be corrected by hand.
            case VoucherField.ProductCode when text.Length > 0:
                line.ProductCode = text.ToUpperInvariant();
                break;
        }
    }

    /// <summary>
    /// Starts a line where the sheet's first empty row was written in. The rest
    /// of the line comes from the fields, which always hold a product and a
    /// Lab.No, so writing a quantity on the sheet is enough to make a line —
    /// and the cells left over can be written in after, in any order.
    /// </summary>
    private void StartLineFromSheet(VoucherEditEventArgs e)
    {
        if (_selectedCategory is null)
        {
            ShowValidationError("لطفا نوع محصول را انتخاب کنید.");
            return;
        }

        var line = _selectedCategory.Value switch
        {
            ProductCategory.Ravansaz => BuildRavansazLine(_productRows[0]),
            ProductCategory.Shooyande => BuildShooyandeLine(_shooyandeRows[0]),
            ProductCategory.Metabisulfite => BuildMetabisulfiteLine(_metabisulfiteRows[0]),
            _ => throw new InvalidOperationException("Unexpected delivery category."),
        };

        WriteField(line, e.Field, e.Text);

        // Nothing on the sheet and nothing in the fields: no line to start.
        if (line.ProductCode.Length == 0 && line.Unit.Length == 0 && line.Quantity <= 0) return;

        Page.Lines.Add(line);
    }

    /// <summary>What a line still wants before it can go out, or null when it is whole.</summary>
    private static string? MissingOn(ReportLine line) =>
        line.ProductCode.Length == 0 ? "کد کالا"
        : line.Unit.Length == 0 ? "واحد"
        : line.Quantity <= 0 ? "مقدار"
        : line.LabNo <= 0 && line.Category != ProductCategory.Metabisulfite ? "Lab.No"
        : null;

    private static bool TryParseCount(string text, out int value) =>
        int.TryParse(PersianDigits.ToLatin(text), out value) && value > 0;

    /// <summary>A Jalali date as the sheet prints it, e.g. ۱۴۰۵/۰۶/۲۹.</summary>
    private bool TryParsePersianDate(string text, out DateTime date)
    {
        date = default;

        var parts = PersianDigits.ToLatin(text.Trim()).Split('/');
        if (parts.Length != 3) return false;

        if (!int.TryParse(parts[0], out var year) ||
            !int.TryParse(parts[1], out var month) ||
            !int.TryParse(parts[2], out var day))
            return false;

        if (month is < 1 or > 12) return false;

        try
        {
            if (day < 1 || day > _persianCalendar.GetDaysInMonth(year, month)) return false;

            date = _persianCalendar.ToDateTime(year, month, day, 0, 0, 0, 0);
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            // A year outside the calendar's range.
            return false;
        }
    }

    /// <summary>Moves the date pickers onto a date, as picking it by hand would.</summary>
    private void SelectDate(DateTime date)
    {
        var year = _persianCalendar.GetYear(date);

        var option = (YearBox.ItemsSource as IEnumerable<NumberOption>)
            ?.FirstOrDefault(o => o.Value == year);
        if (option is null)
        {
            // Archived reports can predate the normal five-year picker range.
            option = new NumberOption(year, PersianDigits.ToPersian(year.ToString()));
            YearBox.ItemsSource = ((YearBox.ItemsSource as IEnumerable<NumberOption>) ?? Enumerable.Empty<NumberOption>())
                .Append(option).OrderBy(value => value.Value).ToList();
        }

        YearBox.SelectedItem = option;
        MonthBox.SelectedIndex = _persianCalendar.GetMonth(date) - 1;

        UpdateDayBoxItems();
        DayBox.SelectedItem = (DayBox.ItemsSource as List<NumberOption>)
            ?.FirstOrDefault(o => o.Value == _persianCalendar.GetDayOfMonth(date));

        UpdateDateDisplayText();
    }

    /// <summary>
    /// The lines the fields are holding but that are not on the page yet:
    /// every filled row of the روانساز list, or the one line the other
    /// categories' fields make.
    /// </summary>
    private List<ReportLine> PendingLines()
    {
        if (_selectedCategory == ProductCategory.Ravansaz) return ProductRowLines();
        if (_selectedCategory == ProductCategory.Shooyande) return ShooyandeRowLines();
        if (_selectedCategory == ProductCategory.Metabisulfite) return MetabisulfiteRowLines();

        return TryBuildLine(out var line, out _) ? new List<ReportLine> { line! } : new List<ReportLine>();
    }

    private static DeliveryVoucherRow ToSuggestedRow(ReportLine line) => new()
    {
        LabNo = line.LabNo,
        Unit = line.Unit,
        Quantity = line.Quantity,
        ProductCode = line.ProductCode,
        IsSuggested = true,
    };

    private static DeliveryVoucherRow ToRow(ReportLine line, bool isPending) => new()
    {
        LabNo = line.LabNo,
        Unit = line.Unit,
        Quantity = line.Quantity,
        ProductCode = line.ProductCode,
        IsPending = isPending,
    };

    // ------------------------------------------------------------------- zoom

    private void ZoomIn_Click(object sender, RoutedEventArgs e) => SetZoom(_zoomLevel + ZoomStep);

    private void ZoomOut_Click(object sender, RoutedEventArgs e) => SetZoom(_zoomLevel - ZoomStep);

    /// <summary>Live zoom-as-you-type: applies on every keystroke, but only
    /// while the box holds a value the user could plausibly still be typing
    /// (an out-of-range or incomplete number is left alone until it commits).</summary>
    private void ZoomLevelBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isInitializing || _isSettingZoomBox) return;
        if (!int.TryParse(PersianDigits.ToLatin(ZoomLevelBox.Text.Trim()), out var percent)) return;

        _zoomLevel = Math.Clamp(percent / 100.0, MinZoom, MaxZoom);
        PreviewScale.ScaleX = _zoomLevel;
        PreviewScale.ScaleY = _zoomLevel;
    }

    /// <summary>Once the user is done editing, normalise the box back to the
    /// clamped, rounded value actually applied (e.g. "9000" becomes "300").</summary>
    private void ZoomLevelBox_LostFocus(object sender, RoutedEventArgs e) => ApplyZoom();

    private void SetZoom(double level)
    {
        _zoomLevel = Math.Clamp(level, MinZoom, MaxZoom);
        ApplyZoom();
    }

    private void ApplyZoom()
    {
        PreviewScale.ScaleX = _zoomLevel;
        PreviewScale.ScaleY = _zoomLevel;

        _isSettingZoomBox = true;
        ZoomLevelBox.Text = ((int)Math.Round(_zoomLevel * 100)).ToString();
        _isSettingZoomBox = false;
    }

    // ------------------------------------------------------------------- date

    private void InitializePersianDatePicker()
    {
        var defaultDate = _systemDay;
        var year = _persianCalendar.GetYear(defaultDate);
        var month = _persianCalendar.GetMonth(defaultDate);
        var day = _persianCalendar.GetDayOfMonth(defaultDate);

        // A few years back for late entries, forward through 1420. Math.Max keeps
        // the current year selectable even if the app is still in use past then.
        var firstYear = Math.Min(year - 5, LastSelectableYear);
        var lastYear = Math.Max(LastSelectableYear, year);

        var yearOptions = Enumerable.Range(firstYear, lastYear - firstYear + 1)
            .Select(y => new NumberOption(y, PersianDigits.ToPersian(y.ToString())))
            .ToList();
        YearBox.ItemsSource = yearOptions;
        YearBox.SelectedItem = yearOptions.First(o => o.Value == year);

        MonthBox.ItemsSource = PersianMonthNames;
        MonthBox.SelectedIndex = month - 1;

        UpdateDayBoxItems();
        DayBox.SelectedItem = (DayBox.ItemsSource as List<NumberOption>)
            ?.FirstOrDefault(o => o.Value == day);

        UpdateDateDisplayText();
    }

    private void UpdateDateDisplayText()
    {
        if (YearBox.SelectedItem is NumberOption year && MonthBox.SelectedIndex >= 0 &&
            DayBox.SelectedItem is NumberOption day)
        {
            var month = MonthBox.SelectedIndex + 1;
            DateDisplayText.Text =
                $"{PersianDigits.ToPersian(year.Value.ToString())}/{PersianDigits.ToPersian(month.ToString("00"))}/{PersianDigits.ToPersian(day.Value.ToString("00"))}";
        }
    }

    private void EditDateButton_Click(object sender, RoutedEventArgs e)
    {
        var isEditing = DateEditPanel.Visibility == Visibility.Visible;
        if (isEditing) UpdateDateDisplayText();

        DateEditPanel.Visibility = isEditing ? Visibility.Collapsed : Visibility.Visible;
        DateDisplayBorder.Visibility = isEditing ? Visibility.Visible : Visibility.Collapsed;
        EditDateButton.Content = isEditing ? "✏" : "✔";
    }

    private void UpdateDayBoxItems()
    {
        if (YearBox.SelectedItem is not NumberOption year || MonthBox.SelectedIndex < 0) return;

        var month = MonthBox.SelectedIndex + 1;
        var daysInMonth = _persianCalendar.GetDaysInMonth(year.Value, month);
        var previousDay = (DayBox.SelectedItem as NumberOption)?.Value ?? 1;

        DayBox.ItemsSource = Enumerable.Range(1, daysInMonth)
            .Select(d => new NumberOption(d, PersianDigits.ToPersian(d.ToString())))
            .ToList();
        DayBox.SelectedIndex = Math.Min(previousDay, daysInMonth) - 1;
    }

    private DateTime GetSelectedDate()
    {
        if (YearBox.SelectedItem is NumberOption year && MonthBox.SelectedIndex >= 0 &&
            DayBox.SelectedItem is NumberOption day)
        {
            var month = MonthBox.SelectedIndex + 1;
            var maxDay = _persianCalendar.GetDaysInMonth(year.Value, month);
            return _persianCalendar.ToDateTime(year.Value, month, Math.Min(day.Value, maxDay), 0, 0, 0, 0);
        }

        return DateTime.Today;
    }

    private void YearOrMonth_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;

        UpdateDayBoxItems();
        UpdateDateDisplayText();
        RefreshPreview();
    }

    private void Day_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;

        UpdateDateDisplayText();
        RefreshPreview();
    }

    // ----------------------------------------------------------------- number

    private void UpdateReportNumber()
    {
        _automaticReportNumber = _dataStore.GetDailyReportNumber(_systemDay);
        ReportNumberBox.Text = Persian(_automaticReportNumber);
    }

    private void RefreshSystemDay(DateTime today)
    {
        if (today == _systemDay) return;

        var previousDay = _systemDay;
        var previousNumber = Persian(_automaticReportNumber);
        _systemDay = today;
        _automaticReportNumber = _dataStore.GetDailyReportNumber(today);
        var newNumber = Persian(_automaticReportNumber);

        // Advance automatic values while keeping manually edited headers.
        foreach (var page in _pages.Values)
        {
            if (page.Header is { } header)
                page.Header = new HistoryHeader(
                    header.Date == previousDay ? today : header.Date,
                    header.Number == previousNumber ? newNumber : header.Number);
        }

        if (GetSelectedDate() == previousDay) SelectDate(today);
        if (ReportNumberBox.Text == previousNumber) ReportNumberBox.Text = newNumber;
        RefreshPreview();
    }

    /// <summary>
    /// شماره as typed: null when left empty, which prints a blank box for the
    /// pen. False only when something is typed that is not a whole number.
    /// </summary>
    private bool TryParseReportNumber(out int? number)
    {
        number = null;

        var text = PersianDigits.ToLatin(ReportNumberBox.Text.Trim());
        if (text.Length == 0) return true;

        if (!int.TryParse(text, out var value) || value <= 0) return false;

        number = value;
        return true;
    }

    // --------------------------------------------------------------- category

    private void CategoryBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // Leaving a page: a row half-edited there is let go, what the fields
        // still hold does not follow to the next page, and the signatures stay
        // with the page for when it is back.
        if (_selectedCategory is not null)
        {
            if (_selectedCategory == ProductCategory.Shooyande)
                _shooyandeFirstDraft = ReadShooyandeRow(_shooyandeRows[0]);
            if (_rememberHistoryDrafts) CaptureHistoryDraft();
            if (Page.EditingIndex is not null) StopEditing();
            QuantityBox.Clear();

            foreach (var (role, slot) in _signatureSlots) Page.Signatures[role] = slot.IsApplied;
        }

        var tag = (CategoryBox.SelectedItem as ComboBoxItem)?.Tag as string;
        _selectedCategory = tag switch
        {
            "Ravansaz" => ProductCategory.Ravansaz,
            "Shooyande" => ProductCategory.Shooyande,
            "Metabisulfite" => ProductCategory.Metabisulfite,
            _ => null,
        };

        foreach (var (role, slot) in _signatureSlots)
            SetSignatureApplied(slot, Page.Signatures.GetValueOrDefault(role, true));

        SelectTab(tag);

        // روانساز is filled in on its own list, which carries the code, the
        // weight, the count and the unit together; the others share a card.
        var isRavansaz = _selectedCategory == ProductCategory.Ravansaz;
        var isMetabisulfite = _selectedCategory == ProductCategory.Metabisulfite;

        RavansazCard.Visibility = isRavansaz ? Visibility.Visible : Visibility.Collapsed;
        ProductCodeCard.Visibility = _selectedCategory == ProductCategory.Shooyande ? Visibility.Visible : Visibility.Collapsed;
        MetabisulfiteCard.Visibility = isMetabisulfite ? Visibility.Visible : Visibility.Collapsed;
        LabNoBox.IsEnabled = !isMetabisulfite;

        PlaceLabNo(isRavansaz);

        var isShooyande = _selectedCategory == ProductCategory.Shooyande;
        var formulaVisibility = isShooyande ? Visibility.Visible : Visibility.Collapsed;
        FormulaHeading.Visibility = WeightHeading.Visibility = FormulaInputCell.Visibility = WeightBox.Visibility = formulaVisibility;
        FirstShooyandeRemoveButton.Visibility = ShooyandeExtraRows.Visibility = AddShooyandeRowButton.Visibility = formulaVisibility;
        FormulaColumn.Width = isShooyande ? new GridLength(2.7, GridUnitType.Star) : new GridLength(0);
        WeightColumn.Width = isShooyande ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        FormulaGap.Width = WeightGap.Width = new GridLength(isShooyande ? 4 : 0);
        QuantityGap.Width = new GridLength(isShooyande ? 4 : 6);
        ProductEntryGrid.Margin = new Thickness(isShooyande ? 4 : 10, 0, isShooyande ? 4 : 10, 0);
        QuantityHead.Margin = EntryRowDivider.Margin = new Thickness(isShooyande ? -4 : -10, 0, isShooyande ? -4 : -10, 0);
        QuantityColumn.Width = new GridLength(isShooyande ? 1 : 2, GridUnitType.Star);
        UnitColumn.Width = new GridLength(isShooyande ? 2 : 3, GridUnitType.Star);
        ShooyandeRemoveGap.Width = new GridLength(isShooyande ? 4 : 0);
        ShooyandeRemoveColumn.Width = new GridLength(isShooyande ? 24 : 0);
        if (!isShooyande) ProductEntryGrid.Background = Brushes.Transparent;

        if (isShooyande)
        {
            SimpleCodePanel.Visibility = Visibility.Collapsed;
        }
        else
        {
            SimpleCodeBox.ItemsSource = _selectedCategory == ProductCategory.Ravansaz
                ? ProductCatalog.RavansazCodes
                : ProductCatalog.MetabisulfiteCodes;
            SimpleCodeBox.SelectedIndex = SimpleCodeBox.Items.Count > 0 ? 0 : -1;

            // A list of one has nothing to pick.
            SimpleCodePanel.Visibility = SimpleCodeBox.Items.Count > 1 ? Visibility.Visible : Visibility.Collapsed;

            // Only روانساز carries a weight after its code.
            RavansazWeightPanel.Visibility = _selectedCategory == ProductCategory.Ravansaz
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        // مقدار opens the table when there is no code section above it, and
        // then the table's own border is edge enough.
        var codeShown = SimpleCodePanel.Visibility == Visibility.Visible;
        QuantityHead.BorderThickness = new Thickness(0, codeShown ? 1 : 0, 0, 0);

        ApplyUnitOptions();
        if (isShooyande && _shooyandeFirstDraft is { } firstDraft)
            WriteShooyandeRow(_shooyandeRows[0], firstDraft);
        UpdateComposedCodePreview();
        UpdateLabNo();
        if (_rememberHistoryDrafts) RestoreHistoryDraft();
        if (isMetabisulfite) LabNoBox.Clear();
        RefreshPage();
    }

    private void CaptureHistoryDraft()
    {
        Page.Header = new HistoryHeader(GetSelectedDate(), ReportNumberBox.Text);
        Page.Fields = new HistoryFields(FormulaBox.Text, WeightBox.Text,
            SimpleCodeBox.SelectedItem, RavansazWeightBox.SelectedItem, CustomWeightBox.Text, UnitBox.SelectedItem,
            CustomUnitBox.Text, QuantityBox.Text, LabNoBox.Text, Page.EditingIndex);
    }

    private void RestoreHistoryDraft()
    {
        if (Page.Header is not { } header) return;
        var wasLoading = _isLoadingLine;
        _isLoadingLine = true;
        try
        {
            SelectDate(header.Date);
            ReportNumberBox.Text = header.Number;
            if (Page.Fields is { } fields)
            {
                FormulaBox.Text = fields.Formula;
                WeightBox.Text = fields.Weight;
                if (fields.Code is string code && !SimpleCodeBox.Items.Contains(code))
                    SimpleCodeBox.ItemsSource = SimpleCodeBox.Items.Cast<string>().Append(code).ToArray();
                SimpleCodeBox.SelectedItem = fields.Code;
                RavansazWeightBox.SelectedItem = fields.RavansazWeight;
                CustomWeightBox.Text = fields.CustomWeight;
                UnitBox.SelectedItem = fields.Unit;
                CustomUnitBox.Text = fields.CustomUnit;
                QuantityBox.Text = fields.Quantity;
                LabNoBox.Text = _selectedCategory == ProductCategory.Metabisulfite ? string.Empty : fields.LabNo;
                Page.EditingIndex = fields.EditingIndex is int index && index < Page.Lines.Count ? index : null;
                AddLineButton.Content = Page.EditingIndex is int editing ? $"ذخیره ردیف {Persian(editing + 1)}" : "افزودن ردیف";
                CancelEditButton.Visibility = Page.EditingIndex is null ? Visibility.Collapsed : Visibility.Visible;
            }
            else if (_selectedCategory is { } category && category != ProductCategory.Metabisulfite)
                LabNoBox.Text = Persian(_dataStore.GetNextLabNo(category));
            ApplyCustomUnitVisibility();
            UpdateComposedCodePreview();
        }
        finally { _isLoadingLine = wasLoading; }
    }

    /// <summary>Checks the preview's tab for the category, without it switching anything back.</summary>
    private void SelectTab(string? tag)
    {
        foreach (var tab in new[] { RavansazTab, ShooyandeTab, MetabisulfiteTab })
            tab.IsChecked = tab.Tag as string == tag;
    }

    /// <summary>A tab over the preview picks the category, as نوع محصول does.</summary>
    private void CategoryTab_Checked(object sender, RoutedEventArgs e)
    {
        if (_isInitializing || sender is not FrameworkElement { Tag: string tag }) return;

        var item = CategoryBox.Items.Cast<ComboBoxItem>().FirstOrDefault(i => i.Tag as string == tag);
        if (item is not null && !ReferenceEquals(CategoryBox.SelectedItem, item))
            CategoryBox.SelectedItem = item;
    }

    /// <summary>
    /// Puts the Lab.No box by the add button of the card the category is filled
    /// in on — the last thing a line needs before it goes onto the page. It is
    /// moved rather than copied: one box, so nothing has to be kept in step
    /// between two of them.
    /// </summary>
    private void PlaceLabNo(bool onProductList)
    {
        var target = _selectedCategory == ProductCategory.Metabisulfite ? MetabisulfiteLabNoSlot
            : onProductList ? RavansazLabNoSlot : LineLabNoSlot;

        // Already where it belongs: moving it again would only take the caret
        // out of it while it is being typed in.
        if (ReferenceEquals(target.Content, LabNoBox)) return;

        // A control has one parent, so it leaves the old place before it takes the new.
        foreach (var slot in new[] { RavansazLabNoSlot, LineLabNoSlot, MetabisulfiteLabNoSlot })
            if (!ReferenceEquals(slot, target)) slot.Content = null;
        target.Content = LabNoBox;
    }

    /// <summary>
    /// Enter in a part of the شوینده code goes on to the next part, rather than
    /// reaching ثبت اطلاعات, the page's default button.
    /// </summary>
    private void EnterMovesOn_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;

        e.Handled = true;
        ((UIElement)sender).MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
    }

    /// <summary>Enter on the count adds the line — the one thing it is typed for.</summary>
    private void QuantityBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_selectedCategory == ProductCategory.Shooyande)
        {
            ShooyandeQuantity_PreviewKeyDown(sender, e);
            return;
        }
        if (e.Key != Key.Enter) return;

        e.Handled = true;
        AddLine_Click(sender, e);
    }

    /// <summary>
    /// Enter on Lab.No adds what the card holds, as the button beside it
    /// would — never the whole report, half filled in.
    /// </summary>
    private void LabNoBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;

        e.Handled = true;
        if (_selectedCategory == ProductCategory.Ravansaz)
        {
            if (AddRavansazButton.IsEnabled) AddRavansaz_Click(sender, e);
        }
        else
        {
            AddLine_Click(sender, e);
        }
    }

    /// <summary>
    /// Offers the units the category is delivered in. روانساز has its own
    /// three and can have one typed; the others keep the standing list.
    /// A unit that is still on offer survives the swap.
    /// </summary>
    private void ApplyUnitOptions()
    {
        var wanted = _selectedCategory == ProductCategory.Shooyande ? _shooyandeFirstDraft?.Unit : SelectedUnit();

        UnitBox.ItemsSource = _selectedCategory == ProductCategory.Ravansaz
            ? WithCustom(ProductCatalog.RavansazUnits)
            : ProductCatalog.ShooyandeUnits;

        UnitBox.SelectedItem = UnitBox.Items.Cast<string>().FirstOrDefault(unit => unit == wanted);
        if (UnitBox.SelectedItem is null)
        {
            if (_selectedCategory == ProductCategory.Shooyande) UnitBox.SelectedItem = ProductCatalog.ShooyandeDefaultUnit;
            else UnitBox.SelectedIndex = 0;
        }

        ApplyCustomUnitVisibility();
    }

    /// <summary>A picker's options, with the entry that opens a box to type one.</summary>
    private static string[] WithCustom(string[] options) =>
        options.Append(ProductCatalog.CustomOption).ToArray();

    private static bool IsCustom(object? item) => item as string == ProductCatalog.CustomOption;

    private void UnitBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ApplyCustomUnitVisibility();
        RefreshPreview();
    }

    private void ApplyCustomUnitVisibility() =>
        CustomUnitBox.Visibility = IsCustom(UnitBox.SelectedItem) ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>The unit for the line: the one picked, or the one typed.</summary>
    private string? SelectedUnit()
    {
        if (_selectedCategory == ProductCategory.Metabisulfite)
            return _metabisulfiteRows.FirstOrDefault()?.Unit.SelectedItem as string;
        if (!IsCustom(UnitBox.SelectedItem)) return UnitBox.SelectedItem as string;

        var typed = CustomUnitBox.Text.Trim();
        return typed.Length > 0 ? typed : null;
    }

    private void SimpleCodeField_Changed(object sender, RoutedEventArgs e)
    {
        CustomWeightBox.Visibility = IsCustom(RavansazWeightBox.SelectedItem) ? Visibility.Visible : Visibility.Collapsed;

        UpdateComposedCodePreview();
        RefreshPreview();
    }

    /// <summary>
    /// The weight روانساز's code ends in — one of the offered ones, or «W»
    /// and the number typed. Null while a typed one is still empty.
    /// </summary>
    private string? SelectedWeight()
    {
        if (!IsCustom(RavansazWeightBox.SelectedItem)) return RavansazWeightBox.SelectedItem as string;

        var typed = PersianDigits.ToLatin(CustomWeightBox.Text.Trim());
        return int.TryParse(typed, out var weight) && weight > 0 ? $"W{weight}" : null;
    }

    private void ShooyandeField_Changed(object sender, RoutedEventArgs e)
    {
        if (_selectedCategory == ProductCategory.Shooyande)
        {
            ApplyShooyandeUnitRecommendation(sender);
            UpdateShooyandeRows();
        }
        UpdateComposedCodePreview();
        RefreshPreview();
    }

    private void UpdateComposedCodePreview()
    {
        // روانساز reads its code back in its own box, under the weight.
        SimpleCodePreview.Text = _selectedCategory == ProductCategory.Ravansaz
            ? RavansazCode() ?? "—"
            : "—";
    }

    /// <summary>
    /// The combined formula and separate weight make the printed product code.
    /// Accept Persian digits and normalize the formula number to two digits.
    /// </summary>
    private string? ShooyandeProductCode()
    {
        return ComposeShooyandeCode(FormulaBox.Text, WeightBox.Text);
    }

    private static string? ComposeShooyandeCode(string formulaText, string weightText)
    {
        if (!TryParseShooyandeWeight(weightText, out var weight)) return null;
        var normalized = NormalizeShooyandeFormula(formulaText);
        if (ProductCatalog.IsShooyandePs234(normalized)) return $"{normalized}-W{weight}";

        var match = ShooyandeFormula.Match(normalized);
        if (!match.Success ||
            !ProductCatalog.ShooyandeBrands.Any(brand => brand.Code == match.Groups[1].Value) ||
            !int.TryParse(match.Groups[2].Value, out var formula) || formula is < 1 or > 99 ||
            !int.TryParse(match.Groups[3].Value, out var active) || active is < 1 or > 17)
            return null;

        return $"{match.Groups[1].Value}-F{formula:00}-A{active}-W{weight}";
    }

    private static string NormalizeShooyandeFormula(string text) => PersianDigits.ToLatin(text.Trim()).ToUpperInvariant();

    private static bool TryParseShooyandeWeight(string text, out int weight)
    {
        weight = 0;
        return NormaliseWeight(text) is { } normalized
            && int.TryParse(normalized.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out weight)
            && weight > 0;
    }

    /// <summary>
    /// Refills Lab.No for the selected category's next report, one above its
    /// last submitted value. Loading a row keeps the number it was added with.
    /// </summary>
    private void UpdateLabNo()
    {
        if (_isLoadingLine) return;

        if (_selectedCategory is null or ProductCategory.Metabisulfite)
        {
            LabNoBox.Clear();
            return;
        }

        var labNo = _dataStore.GetNextLabNo(_selectedCategory.Value);
        LabNoBox.Text = PersianDigits.ToPersian(labNo.ToString());
    }

    private string? GetSelectedProductCode()
    {
        var code = _selectedCategory switch
        {
            ProductCategory.Shooyande => ShooyandeProductCode(),
            ProductCategory.Ravansaz => RavansazCode(),
            ProductCategory.Metabisulfite => _metabisulfiteRows.FirstOrDefault()?.Code.SelectedItem as string,
            _ => SimpleCodeBox.SelectedItem as string,
        };

        // Codes always go on the form in capitals.
        return code?.ToUpperInvariant();
    }

    /// <summary>
    /// A روانساز code is the one picked with its weight after it, e.g.
    /// «PSL-1» and «W25» make PSL-1-W25. Null while the weight is incomplete.
    /// </summary>
    private string? RavansazCode()
    {
        if (SimpleCodeBox.SelectedItem is not string code) return null;

        return SelectedWeight() is { } weight ? $"{code}-{weight}" : null;
    }

    private void DigitsOnly_PreviewTextInput(object sender, TextCompositionEventArgs e) =>
        e.Handled = !PersianDigits.ToLatin(e.Text).All(c => c is >= '0' and <= '9');

    /// <summary>Quantity/Lab.No are displayed in Persian digits to match the source report; product codes stay Latin.</summary>
    private void PersianDigitsOnly_PreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        e.Handled = true;
        var digits = PersianDigits.ToLatin(e.Text);
        if (!digits.All(c => c is >= '0' and <= '9')) return;

        var textBox = (TextBox)sender;
        if (textBox.MaxLength > 0 && textBox.Text.Length - textBox.SelectionLength + digits.Length > textBox.MaxLength)
            return;

        var end = textBox.SelectionStart + digits.Length;
        textBox.SelectedText = PersianDigits.ToPersian(digits);
        textBox.Select(end, 0);
    }

    // ------------------------------------------------------------- signatures

    /// <summary>
    /// A fixed signature image that can be taken off the form and put back.
    /// </summary>
    private sealed class SignatureSlot
    {
        public required Image Image { get; init; }
        public required TextBlock EmptyLabel { get; init; }
        public required Button ToggleButton { get; init; }
        public BitmapImage? Source { get; init; }
        public bool IsApplied { get; set; }
    }

    private void InitializeSignatureSlots()
    {
        _signatureSlots = new()
        {
            [SignatureRole.LabOfficer] = new SignatureSlot
            {
                Image = LabOfficerSignatureImage,
                EmptyLabel = LabOfficerSignatureEmpty,
                ToggleButton = LabOfficerSignatureToggle,
                Source = TryLoadSignatureAsset("signature-lab-officer.png"),
            },
            [SignatureRole.WarehouseReceiver] = new SignatureSlot
            {
                Image = WarehouseReceiverSignatureImage,
                EmptyLabel = WarehouseReceiverSignatureEmpty,
                ToggleButton = WarehouseReceiverSignatureToggle,
                Source = TryLoadSignatureAsset("signature-warehouse-receiver.png"),
            },
            [SignatureRole.ProductionDeliverer] = new SignatureSlot
            {
                Image = ProductionDelivererSignatureImage,
                EmptyLabel = ProductionDelivererSignatureEmpty,
                ToggleButton = ProductionDelivererSignatureToggle,
                Source = TryLoadSignatureAsset("signature-production-deliverer.png"),
            },
        };

        foreach (var slot in _signatureSlots.Values)
        {
            slot.Image.Source = slot.Source;
            // A slot with no artwork on disk starts (and stays) empty.
            SetSignatureApplied(slot, slot.Source is not null);
        }
    }

    private static void SetSignatureApplied(SignatureSlot slot, bool isApplied)
    {
        slot.IsApplied = isApplied && slot.Source is not null;

        slot.Image.Visibility = slot.IsApplied ? Visibility.Visible : Visibility.Collapsed;
        slot.EmptyLabel.Visibility = slot.IsApplied ? Visibility.Collapsed : Visibility.Visible;

        slot.ToggleButton.Content = slot.IsApplied ? "حذف امضا" : "افزودن امضا";
        // Nothing to restore when the image file is missing.
        slot.ToggleButton.IsEnabled = slot.Source is not null;
    }

    private bool IsSignatureApplied(SignatureRole role) =>
        _signatureSlots.TryGetValue(role, out var slot) && slot.IsApplied;

    private void ToggleSignature(SignatureRole role)
    {
        if (_signatureSlots.TryGetValue(role, out var slot))
            SetSignatureApplied(slot, !slot.IsApplied);

        RefreshPreview();
    }

    private void ToggleLabOfficerSignature_Click(object sender, RoutedEventArgs e) =>
        ToggleSignature(SignatureRole.LabOfficer);

    private void ToggleWarehouseReceiverSignature_Click(object sender, RoutedEventArgs e) =>
        ToggleSignature(SignatureRole.WarehouseReceiver);

    private void ToggleProductionDelivererSignature_Click(object sender, RoutedEventArgs e) =>
        ToggleSignature(SignatureRole.ProductionDeliverer);

    /// <summary>Returns null when the asset has not been added to Assets/ yet.</summary>
    private static BitmapImage? TryLoadSignatureAsset(string fileName)
    {
        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.UriSource = new Uri($"pack://application:,,,/Assets/{fileName}", UriKind.Absolute);
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception)
        {
            return null;
        }
    }

    // ------------------------------------------------------- submit / export

    /// <summary>Builds a line from whatever is in the fields right now.</summary>
    private bool TryBuildLine(out ReportLine? line, out string? error)
    {
        line = null;
        error = null;
        if (_selectedCategory == ProductCategory.Metabisulfite)
        {
            line = MetabisulfiteRowLines().FirstOrDefault();
            error = line is null ? "مقدار کالا را وارد کنید." : MissingOn(line);
            return line is not null && error is null;
        }

        if (_selectedCategory is null)
        {
            error = "لطفا نوع محصول را انتخاب کنید.";
            return false;
        }

        var productCode = GetSelectedProductCode();
        if (string.IsNullOrWhiteSpace(productCode))
        {
            error = _selectedCategory == ProductCategory.Shooyande
                ? "فرمول را مانند KA-F08-A10 و وزن را به صورت عدد مثبت وارد کنید."
                : _selectedCategory == ProductCategory.Ravansaz && IsCustom(RavansazWeightBox.SelectedItem)
                ? "وزن سفارشی را وارد کنید."
                : "لطفا کد کالا را کامل مشخص کنید.";
            return false;
        }

        var unit = SelectedUnit();
        if (string.IsNullOrWhiteSpace(unit))
        {
            error = "واحد سفارشی را وارد کنید.";
            return false;
        }

        var quantityLatin = PersianDigits.ToLatin(QuantityBox.Text.Trim());
        if (!int.TryParse(quantityLatin, out var quantity) || quantity <= 0)
        {
            error = "مقدار باید یک عدد صحیح معتبر باشد.";
            return false;
        }

        var labNoLatin = PersianDigits.ToLatin(LabNoBox.Text.Trim());
        if (!int.TryParse(labNoLatin, out var labNo) || labNo <= 0)
        {
            error = "Lab.No باید یک عدد صحیح معتبر باشد.";
            return false;
        }

        line = new ReportLine
        {
            Category = _selectedCategory.Value,
            ProductCode = productCode,
            Quantity = quantity,
            Unit = unit,
            LabNo = labNo,
        };

        return true;
    }

    /// <summary>
    /// The page as it stands, ready to file or export. A line typed into the
    /// fields but never added is taken along — or put back into its row, if one
    /// was being edited — so pressing ثبت or خروجی straight after typing does
    /// not lose it.
    /// </summary>
    private bool TryBuildReport(out DeliveryReport? report, out string? error)
    {
        RefreshSystemDay(DateTime.Today);
        report = null;
        error = null;

        // A report is of one category: the page on show.
        if (_selectedCategory is not { } category)
        {
            error = "لطفا نوع محصول را انتخاب کنید.";
            return false;
        }

        if (!TryParseReportNumber(out var number))
        {
            error = "شماره باید یک عدد صحیح معتبر باشد.";
            return false;
        }

        var pendingLines = PendingLines();
        var lines = ShowSuggestion(pendingLines.Count)
            ? SuggestedReportLines().ToList()
            : Page.Lines.Select(line => CopyLine(line)).ToList();

        // Whatever the fields are still holding goes out with the page, so
        // filing straight after typing never loses it.
        foreach (var line in pendingLines)
        {
            if (Page.EditingIndex is int index && index < lines.Count) lines[index] = line;
            else if (lines.Count < DeliveryReport.MaxLines) lines.Add(line);
            else
            {
                error = $"برگه {Persian(DeliveryReport.MaxLines)} ردیف دارد و ردیف تازه جا نمی‌شود. مقدار را پاک کنید یا یک ردیف را حذف کنید.";
                return false;
            }
        }

        if (lines.Count == 0)
        {
            error = "هیچ ردیفی در برگه نیست. مشخصات کالا را وارد کنید و «افزودن به برگه» را بزنید.";
            return false;
        }

        // A line written straight onto the sheet can be left half-filled while
        // the rest of it is being written; none may go out that way.
        for (var row = 0; row < lines.Count; row++)
        {
            var missing = MissingOn(lines[row]);
            if (missing is null) continue;

            error = $"ردیف {Persian(row + 1)}: {missing} را کامل کنید.";
            return false;
        }

        report = new DeliveryReport
        {
            Category = category,
            ReportDate = GetSelectedDate(),
            Number = number,
            Lines = lines,
            LabOfficerSignature = IsSignatureApplied(SignatureRole.LabOfficer),
            WarehouseReceiverSignature = IsSignatureApplied(SignatureRole.WarehouseReceiver),
            ProductionDelivererSignature = IsSignatureApplied(SignatureRole.ProductionDeliverer),
        };

        return true;
    }

    /// <summary>Files the page as one report, then starts a fresh one.</summary>
    private void Submit_Click(object sender, RoutedEventArgs e)
    {
        ValidationMessage.Visibility = Visibility.Collapsed;

        if (!TryBuildReport(out var report, out var error))
        {
            ShowValidationError(error!);
            return;
        }

        try { _dataStore.RecordReport(report!); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowValidationError($"خطا در ثبت گزارش:\n{ex.Message}");
            return;
        }

        SetStatus($"گزارش {ProductCatalog.DisplayName(report!.Category)} {PersianDate.Format(report.ReportDate)} با {Persian(report.Lines.Count)} ردیف ثبت شد — {DateTime.Now:HH:mm:ss}");

        StartNewReport();
    }

    /// <summary>
    /// Sends the page as it stands to a printer, on A5 landscape — the size the
    /// pad is. The sheet drawn here is the one the preview draws, so what comes
    /// out of the printer is the page on screen; it is laid out fresh rather
    /// than printed off the preview, which carries the tints, the faint
    /// suggestions and the zoom, none of which belong on paper.
    /// </summary>
    private void Print_Click(object sender, RoutedEventArgs e)
    {
        ValidationMessage.Visibility = Visibility.Collapsed;

        if (!TryBuildReport(out var report, out var error))
        {
            ShowValidationError(error!);
            return;
        }

        try
        {
            if (DeliveryReportOutput.Print(report!))
                SetStatus($"برگه {ProductCatalog.DisplayName(report!.Category)} برای چاپ فرستاده شد — {Persian(report.Lines.Count)} ردیف");
        }
        catch (Exception ex)
        {
            ShowError($"خطا در چاپ:\n{ex.Message}");
        }
    }

    private void DeliveryHistory_Click(object sender, RoutedEventArgs e)
    {
        if (DeliveryHistoryContent.Content is DeliveryHistoryView current)
        {
            current.Close();
            return;
        }
        var history = new DeliveryHistoryView(_dataStore, _selectedCategory);
        history.ImportRequested += (_, request) => ImportHistoryReport(history, request.Report);
        history.ReportsChanged += (_, _) =>
        {
            foreach (var category in AppDataStore.Categories)
                if (_pages[category].SuggestionOffered) LoadSuggestion(category);
            RefreshPage();
        };
        history.CloseRequested += (_, _) =>
        {
            if (!ReferenceEquals(DeliveryHistoryContent.Content, history)) return;
            DeliveryHistoryOverlay.Visibility = Visibility.Collapsed;
            DeliveryHistoryContent.Content = null;
            EntryContent.IsHitTestVisible = true;
            KeyboardNavigation.SetTabNavigation(EntryContent, KeyboardNavigationMode.Continue);
            SubmitReportButton.IsDefault = true;
            DeliveryHistoryButton.Focus();
        };
        DeliveryHistoryContent.Content = history;
        EntryContent.IsHitTestVisible = false;
        KeyboardNavigation.SetTabNavigation(EntryContent, KeyboardNavigationMode.None);
        // Enter in the flyout's search must never submit the unfinished form.
        SubmitReportButton.IsDefault = false;
        DeliveryHistoryOverlay.Visibility = Visibility.Visible;
    }

    private bool HasHistoryDraft(ProductCategory category)
    {
        var page = _pages[category];
        if (page.Lines.Count > 0 || page.EditingIndex is not null) return true;
        if (category == ProductCategory.Ravansaz)
            return _productRows.Any(row => !string.IsNullOrWhiteSpace(row.Quantity.Text));
        if (category == ProductCategory.Shooyande)
            return _shooyandeRows.Skip(1).Any(row => !string.IsNullOrWhiteSpace(row.Quantity.Text))
                || !string.IsNullOrWhiteSpace(category == _selectedCategory ? QuantityBox.Text : _shooyandeFirstDraft?.Quantity);
        if (category == ProductCategory.Metabisulfite)
            return _metabisulfiteRows.Any(row => !string.IsNullOrWhiteSpace(row.Quantity.Text));
        var quantity = category == _selectedCategory ? QuantityBox.Text : page.Fields?.Quantity;
        return !string.IsNullOrWhiteSpace(quantity);
    }

    private void ImportHistoryReport(DeliveryHistoryView history, DeliveryReport saved)
    {
        try
        {
            var original = DeliveryReportImport.CreateDraft(saved, _dataStore, useToday: false, DateTime.Today);
            var today = DeliveryReportImport.CreateDraft(saved, _dataStore, useToday: true, DateTime.Today);
            var dialog = new DeliveryReportImportDialog(original, today, HasHistoryDraft(original.Category))
            {
                Owner = Window.GetWindow(this),
            };
            if (dialog.ShowDialog() != true || dialog.Draft is null) return;
            ApplyHistoryImport(dialog.Draft);
            history.Close();
        }
        catch (Exception ex)
        {
            ShowError($"خطا در ورود گزارش به فرم:\n{ex.Message}");
        }
    }

    private void ApplyHistoryImport(DeliveryReport draft)
    {
        if (draft.Lines.Count is < 1 or > DeliveryReport.MaxLines)
            throw new InvalidOperationException("گزارش باید بین یک تا هفت ردیف داشته باشد.");

        // Once history introduces a different date/number, each category keeps
        // its own header and unfinished fields when the operator switches tabs.
        if (!_rememberHistoryDrafts)
        {
            var header = new HistoryHeader(GetSelectedDate(), ReportNumberBox.Text);
            foreach (var page in _pages.Values) page.Header = header;
            _rememberHistoryDrafts = true;
        }
        CaptureHistoryDraft();

        var wasLoading = _isLoadingLine;
        _isLoadingLine = true;
        try
        {
            CategoryBox.SelectedItem = CategoryBox.Items.Cast<ComboBoxItem>()
                .First(item => item.Tag as string == draft.Category.ToString());
            StopEditing();
            Page.SuggestionOffered = false;
            Page.Lines.Clear();
            Page.Lines.AddRange(draft.Lines.Select(line => CopyLine(line)));
            SelectDate(draft.ReportDate);
            ReportNumberBox.Text = draft.Number is { } number ? Persian(number) : string.Empty;
            if (draft.Category == ProductCategory.Ravansaz)
            {
                foreach (var row in _productRows) row.Quantity.Clear();
                TryLoadIntoProductRows(draft.Lines[0]);
                foreach (var row in _productRows) row.Quantity.Clear();
            }
            else if (draft.Category == ProductCategory.Shooyande)
            {
                foreach (var row in _shooyandeRows) row.Quantity.Clear();
                TryLoadIntoShooyandeRows(draft.Lines[0]);
                foreach (var row in _shooyandeRows) row.Quantity.Clear();
            }
            else if (draft.Category == ProductCategory.Metabisulfite)
            {
                foreach (var row in _metabisulfiteRows) row.Quantity.Clear();
                TryLoadIntoMetabisulfiteRows(Page.Lines[0]);
                foreach (var row in _metabisulfiteRows) row.Quantity.Clear();
            }
            else
            {
                LoadLine(draft.Lines[0]);
                _isLoadingLine = true;
            }
            QuantityBox.Clear();
            LabNoBox.Text = draft.Category == ProductCategory.Metabisulfite ? string.Empty : Persian(draft.Lines[0].LabNo);
            foreach (var (role, slot) in _signatureSlots)
            {
                var applied = role switch
                {
                    SignatureRole.LabOfficer => draft.LabOfficerSignature,
                    SignatureRole.WarehouseReceiver => draft.WarehouseReceiverSignature,
                    _ => draft.ProductionDelivererSignature,
                };
                SetSignatureApplied(slot, applied);
                Page.Signatures[role] = slot.IsApplied;
            }
            CaptureHistoryDraft();
        }
        finally { _isLoadingLine = wasLoading; }
        ValidationMessage.Visibility = Visibility.Collapsed;
        RefreshPage();
        SetStatus($"{Persian(draft.Lines.Count)} ردیف از تاریخچه وارد فرم شد؛ برای ویرایش، روی ردیف دلخواه کلیک کنید.");
    }

    /// <summary>Writes the page as it stands to a workbook.</summary>
    private void ExportExcel_Click(object sender, RoutedEventArgs e)
    {
        ValidationMessage.Visibility = Visibility.Collapsed;

        if (!TryBuildReport(out var report, out var error))
        {
            ShowValidationError(error!);
            return;
        }

        // Each category is kept in a workbook of its own, so its name says which.
        var suggestedName = $"گزارش تحویل {ProductCatalog.DisplayName(report!.Category)} {DateDisplayText.Text.Replace('/', '-')}.xlsx";
        var dialog = new SaveFileDialog
        {
            Filter = "Excel Workbook (*.xlsx)|*.xlsx",
            FileName = suggestedName,
            AddExtension = true,
            DefaultExt = ".xlsx",
        };

        if (dialog.ShowDialog() != true) return;

        try
        {
            _excelReportService.Export(report!, dialog.FileName);
        }
        catch (Exception ex)
        {
            ShowError($"خطا در ساخت فایل اکسل:\n{ex.Message}");
            return;
        }

        SetStatus($"فایل اکسل ساخته شد: {Path.GetFileName(dialog.FileName)}");
        try { Process.Start(new ProcessStartInfo(dialog.FileName) { UseShellExecute = true }); }
        catch (Exception ex)
        {
            ShowError($"فایل اکسل ذخیره شد، اما باز نشد:\n{ex.Message}");
        }
    }

    /// <summary>
    /// Clears the category's page back to an empty first row. The other
    /// categories' pages are left as they are. The date, category and code
    /// stay as they were — the next report is usually the next day's run of
    /// the same products — and the signatures go back on.
    /// </summary>
    private void StartNewReport()
    {
        Page.Lines.Clear();
        StopEditing();
        QuantityBox.Clear();

        if (_selectedCategory == ProductCategory.Ravansaz)
            foreach (var row in _productRows) row.Quantity.Clear();
        if (_selectedCategory == ProductCategory.Shooyande)
            foreach (var row in _shooyandeRows) row.Quantity.Clear();
        if (_selectedCategory == ProductCategory.Metabisulfite)
            foreach (var row in _metabisulfiteRows) row.Quantity.Clear();

        foreach (var slot in _signatureSlots.Values)
            SetSignatureApplied(slot, true);

        UpdateLabNo();

        // The report just filed supplies the number and the next suggested rows.
        UpdateReportNumber();
        if (_selectedCategory is { } category) LoadSuggestion(category);
        RefreshPage();

        QuantityBox.Focus();
    }

    private void ShowValidationError(string message)
    {
        ValidationMessage.Text = message;
        ValidationMessage.Visibility = Visibility.Visible;
    }

    /// <summary>
    /// Owned by the shell window where there is one, so the dialog is modal to
    /// the app rather than a loose box the window can be brought up over. As a
    /// page rather than a window of its own, this control has no owner until it
    /// is in the tree.
    /// </summary>
    private void ShowError(string message)
    {
        var owner = Window.GetWindow(this);

        if (owner is null)
            MessageBox.Show(message, "خطا", MessageBoxButton.OK, MessageBoxImage.Error);
        else
            MessageBox.Show(owner, message, "خطا", MessageBoxButton.OK, MessageBoxImage.Error);
    }

    // ----------------------------------------------------------------- status

    /// <summary>How long the island stays up at full opacity before it leaves.</summary>
    private static readonly TimeSpan StatusHold = TimeSpan.FromSeconds(4);

    private static readonly TimeSpan StatusRise = TimeSpan.FromSeconds(0.22);
    private static readonly TimeSpan StatusLeave = TimeSpan.FromSeconds(0.5);

    /// <summary>Kept so a second message can cut the first one's run short.</summary>
    private Storyboard? _statusRun;

    /// <summary>
    /// Floats a message over the foot of the preview for a few seconds and then
    /// takes it away again. It is only ever an acknowledgement — that the report
    /// was filed, that the workbook was written — so it says its piece and
    /// leaves rather than holding a line of the window for the rest of the day.
    /// Anything that must be read and answered is a dialog, not this.
    /// </summary>
    private void SetStatus(string text)
    {
        StatusText.Text = text;
        StatusToast.Visibility = Visibility.Visible;

        // A message arriving while one is still up replaces it and gets its own
        // full run, rather than inheriting whatever was left of the first.
        _statusRun?.Stop(this);
        _statusRun = BuildStatusRun();
        _statusRun.Begin(this, true);
    }

    /// <summary>
    /// Rises into place, holds, then fades back down — one storyboard so the two
    /// halves of the movement can never come apart.
    /// </summary>
    private Storyboard BuildStatusRun()
    {
        var gone = StatusHold + StatusLeave;

        var fade = new DoubleAnimationUsingKeyFrames();
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(StatusRise)));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(StatusHold)));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(gone)));
        Storyboard.SetTarget(fade, StatusToast);
        Storyboard.SetTargetProperty(fade, new PropertyPath(OpacityProperty));

        var slide = new DoubleAnimationUsingKeyFrames();
        slide.KeyFrames.Add(new LinearDoubleKeyFrame(14, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        slide.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(StatusRise))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        });
        slide.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(StatusHold)));
        slide.KeyFrames.Add(new LinearDoubleKeyFrame(10, KeyTime.FromTimeSpan(gone)));
        Storyboard.SetTarget(slide, StatusToastSlide);
        Storyboard.SetTargetProperty(slide, new PropertyPath(TranslateTransform.YProperty));

        var run = new Storyboard();
        run.Children.Add(fade);
        run.Children.Add(slide);

        // Collapsed rather than left at zero opacity, so a spent message is out
        // of the tree entirely and not an invisible pane over the sheet.
        run.Completed += (_, _) => StatusToast.Visibility = Visibility.Collapsed;

        return run;
    }

    private static string Persian(int value) => PersianDigits.ToPersian(value.ToString());
}
