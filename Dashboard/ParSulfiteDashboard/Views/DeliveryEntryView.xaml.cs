using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Printing;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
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

    private enum SignatureRole { LabOfficer, WarehouseReceiver, ProductionDeliverer }

    private readonly AppDataStore _dataStore;
    private readonly ExcelReportService _excelReportService = new();
    private readonly PersianCalendar _persianCalendar = new();
    private Dictionary<SignatureRole, SignatureSlot> _signatureSlots = new();
    private ProductCategory? _selectedCategory;

    /// <summary>
    /// One category's report as it is being filled. روانساز, شوینده and متابی
    /// سولفیت are reported on forms of their own, so each keeps its own page —
    /// lines, suggestion and signatures — and switching category switches page.
    /// </summary>
    private sealed class ReportPage
    {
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
    private bool ShowingSuggestion => Page.SuggestionOffered && Page.Lines.Count == 0 && Page.SuggestedLines.Count > 0;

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
    private const double ZoomStep = 0.1;
    private const double MinZoom = 0.5;
    private const double MaxZoom = 3.0;

    public DeliveryEntryView(AppDataStore dataStore)
    {
        _dataStore = dataStore;

        InitializeComponent();

        InitializePersianDatePicker();
        InitializeSignatureSlots();

        BrandBox.ItemsSource = ProductCatalog.ShooyandeBrands;
        ActiveBox.ItemsSource = ProductCatalog.ActiveOptions;

        RavansazWeightBox.ItemsSource = WithCustom(ProductCatalog.RavansazWeights);
        RavansazWeightBox.SelectedIndex = 0;

        BuildProductRows();

        // Everything from here on works on controls the XAML has finished
        // building, so the change events they raise are safe to run.
        _isInitializing = false;

        CategoryBox.SelectedIndex = 0;

        UpdateReportNumber();
        foreach (var category in AppDataStore.Categories) LoadSuggestion(category);
        ApplyZoom();
        RefreshPage();
    }

    /// <summary>
    /// Takes the category's last report's lines as the suggestion for its page.
    /// Copies, so working on them never reaches back into what is already filed.
    /// </summary>
    private void LoadSuggestion(ProductCategory category)
    {
        var page = _pages[category];
        var latest = _dataStore.LatestReport(category);

        page.SuggestedLines = latest?.Lines.Select(line => new ReportLine
        {
            Category = ProductCatalog.Current(line.Category),
            ProductCode = line.ProductCode,
            Quantity = line.Quantity,
            Unit = line.Unit,
            LabNo = line.LabNo,
        }).ToList() ?? new List<ReportLine>();

        page.SuggestedFrom = latest?.ReportDate ?? default;
        page.SuggestionOffered = page.SuggestedLines.Count > 0;
    }

    /// <summary>
    /// Makes the suggestion this report's own lines — what writing in one of
    /// them, or filing the page as it stands, both mean.
    /// </summary>
    private void TakeUpSuggestion()
    {
        if (!ShowingSuggestion) return;

        Page.Lines.AddRange(Page.SuggestedLines);
        Page.SuggestionOffered = false;

        // Their Lab.No came from another day; this report's numbers stand.
        foreach (var line in Page.Lines)
            line.LabNo = _dataStore.GetLabNoForToday(line.Category, GetSelectedDate());
    }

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

    private void Field_Changed(object sender, RoutedEventArgs e) => RefreshPreview();

    // -------------------------------------------------------------- روانساز

    /// <summary>One product's row on the روانساز list.</summary>
    private sealed record ProductRow(
        string Code, Border Row, TextBlock Label, ComboBox Weight, TextBox Quantity, ComboBox Unit);

    private readonly List<ProductRow> _productRows = new();

    /// <summary>
    /// The روانساز table's columns, right to left: code, count, weight, unit.
    /// The count sits beside the code because it is the one thing usually
    /// typed; weight and unit mostly stay as they come.
    /// </summary>
    private static readonly double[] ProductColumns = { 64, 6, 58, 6, 76, 6, 0 };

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
    /// Lists every روانساز product with its own weight, count and unit, so a
    /// day's delivery is filled in on one list rather than a product at a time.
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

        foreach (var code in ProductCatalog.RavansazCodes)
        {
            var row = ProductGrid();

            var label = new TextBlock
            {
                Text = code,
                FontFamily = LatinFont,
                FlowDirection = FlowDirection.LeftToRight,
                FontSize = 12.5,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = (Brush)FindResource("TextPrimaryBrush"),
            };

            // Both pickers take a typed value as well as a listed one, so an
            // odd weight or a one-off unit needs no box of its own.
            var weight = new ComboBox
            {
                Style = (Style)FindResource("CellComboBox"),
                ItemsSource = ProductCatalog.RavansazWeights,
                IsEditable = true,
                FontFamily = LatinFont,
                FlowDirection = FlowDirection.LeftToRight,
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
                IsEditable = true,
                Text = ProductCatalog.RecommendedRavansazUnit(code, NormaliseWeight(weight.Text))
                    ?? ProductCatalog.RavansazUnits[0],
            };

            // A new weight brings the unit it usually goes out in; the unit can
            // still be changed by hand afterwards.
            weight.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent, new TextChangedEventHandler((_, _) =>
            {
                if (ProductCatalog.RecommendedRavansazUnit(code, NormaliseWeight(weight.Text)) is { } recommended)
                    unit.Text = recommended;
            }));

            weight.SelectionChanged += Field_Changed;
            unit.SelectionChanged += Field_Changed;
            weight.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent, new TextChangedEventHandler(Field_Changed));
            unit.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent, new TextChangedEventHandler(Field_Changed));

            Add(label, 0);
            Add(quantity, 2);
            Add(weight, 4);
            Add(unit, 6);

            var line = new Border { Style = (Style)FindResource("TableRow"), Child = row };

            RavansazRows.Children.Add(line);
            _productRows.Add(new ProductRow(code, line, label, weight, quantity, unit));

            void Add(UIElement element, int column)
            {
                Grid.SetColumn(element, column);
                row.Children.Add(element);
            }
        }

        UpdateProductRows();
    }

    /// <summary>
    /// Tints the rows that will become lines of the report, and says on the
    /// button how many there are — it has nothing to add until one has a count.
    /// </summary>
    private void UpdateProductRows()
    {
        var filled = 0;
        foreach (var row in _productRows)
        {
            var isFilled = TryParseCount(row.Quantity.Text, out _);
            if (isFilled) filled++;

            row.Row.Background = isFilled ? (Brush)FindResource("BrandLightBrush") : Brushes.Transparent;
            row.Label.Foreground = (Brush)FindResource(isFilled ? "BrandBrush" : "TextPrimaryBrush");
        }

        AddRavansazButton.IsEnabled = filled > 0;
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
    private IEnumerable<ReportLine> ProductRowLines()
    {
        foreach (var row in _productRows)
        {
            if (!TryParseCount(row.Quantity.Text, out var quantity)) continue;

            var weight = NormaliseWeight(row.Weight.Text);

            yield return new ReportLine
            {
                Category = ProductCategory.Ravansaz,
                ProductCode = (weight is null ? row.Code : $"{row.Code}-{weight}").ToUpperInvariant(),
                Quantity = quantity,
                Unit = row.Unit.Text.Trim(),
                LabNo = TryParseCount(LabNoBox.Text, out var labNo) ? labNo : 0,
            };
        }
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

        var lines = ProductRowLines().ToList();
        if (lines.Count == 0)
        {
            ShowValidationError("مقدار حداقل یک کالا را وارد کنید.");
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

        var row = _productRows.FirstOrDefault(r => r.Code.Equals(code, StringComparison.OrdinalIgnoreCase));
        if (row is null) return false;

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
        if (line.Category == ProductCategory.Ravansaz)
        {
            CategoryBox.SelectedItem = CategoryBox.Items.Cast<ComboBoxItem>()
                .FirstOrDefault(item => item.Tag as string == nameof(ProductCategory.Ravansaz));

            if (TryLoadIntoProductRows(line))
            {
                Page.Lines.RemoveAt(index);
                RefreshPage();
                return;
            }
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
        AddLineButton.Content = "افزودن ردیف";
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
                    BrandBox.SelectedItem = ProductCatalog.ShooyandeBrands
                        .FirstOrDefault(brand => brand.Code == match.Groups[1].Value);
                    FormulaBox.Text = match.Groups[2].Value;
                    ActiveBox.SelectedItem = match.Groups[3].Value;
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
                $"{Persian(line.Quantity)} × {line.Unit}   ·   Lab.No {Persian(line.LabNo)}",
                index == Page.EditingIndex ? Color.FromRgb(0xDB, 0xEA, 0xFE) : Colors.Transparent,
                ProductCatalog.DisplayName(line.Category),
                tagFill,
                tagInk);
        }).ToList();

        LinesTable.Visibility = Page.Lines.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        // The suggestion asks its question under the sheet, so the list still
        // says it is empty: the faint rows are not lines until taken up.
        LinesEmptyText.Visibility = Page.Lines.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        SuggestionPanel.Visibility = ShowingSuggestion ? Visibility.Visible : Visibility.Collapsed;

        // The suggestion floats over the foot of the preview; the sheet is
        // lifted clear of it so the form's own footer is not hidden underneath.
        var clearance = new Thickness(0, 0, 0, ShowingSuggestion ? SuggestionClearance : 0);
        if (PreviewScroller.Padding != clearance)
        {
            PreviewScroller.Padding = clearance;

            // Where the lifted sheet no longer fits, it starts from its head —
            // the date and number — rather than wherever the scroll was left.
            PreviewScroller.ScrollToTop();
        }
        if (ShowingSuggestion)
        {
            SuggestionTitle.Text = $"پیشنهاد از گزارش {PersianDate.Format(Page.SuggestedFrom)}";
            SuggestionText.Text =
                $"{Persian(Page.SuggestedLines.Count)} ردیف آن کم‌رنگ روی برگه آمده؛ با نوشتن روی برگه یا ثبت، همین‌ها ثبت می‌شود.";
        }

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

        // An empty page shows the last report's lines, faint, until they are
        // written in or dropped.
        var rows = ShowingSuggestion
            ? Page.SuggestedLines.Select(ToSuggestedRow).ToList()
            : Page.Lines.Select(line => ToRow(line, isPending: false)).ToList();

        // What the fields are holding shows where it would land — but not over
        // a suggestion, which is a different offer for the same rows.
        if (!ShowingSuggestion)
        {
            foreach (var pending in PendingLines())
            {
                if (Page.EditingIndex is int index && index < rows.Count) rows[index] = ToRow(pending, isPending: true);
                else if (rows.Count < DeliveryReport.MaxLines) rows.Add(ToRow(pending, isPending: true));
            }
        }

        PreviewVoucher.Apply(new DeliveryVoucherSpec
        {
            // The lines on the page — or the suggestion standing in for them —
            // and the empty row under them that starts the next one.
            EditableRows = Math.Min(rows.Count + 1, DeliveryReport.MaxLines),
            ReportDate = GetSelectedDate(),
            // A number still being typed, or not a number at all, shows as empty.
            Number = TryParseReportNumber(out var number) ? number : null,
            Rows = rows,
            LabOfficerSignature = IsSignatureApplied(SignatureRole.LabOfficer),
            WarehouseReceiverSignature = IsSignatureApplied(SignatureRole.WarehouseReceiver),
            ProductionDelivererSignature = IsSignatureApplied(SignatureRole.ProductionDeliverer),
        });

        VoucherNoticeText.Text = ShowingSuggestion
            ? $"پیشنهاد از گزارش قبلی — {Persian(Page.SuggestedLines.Count)} ردیف"
            : Page.Lines.Count == 0
                ? "برگه خالی"
                : $"{Persian(Page.Lines.Count)} ردیف از {Persian(DeliveryReport.MaxLines)}";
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

            case VoucherField.Date when TryParsePersianDate(e.Text, out var date):
                SelectDate(date);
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

        if (e.Row == Page.Lines.Count && e.Row < DeliveryReport.MaxLines) StartLineFromSheet(e);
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

        var line = new ReportLine
        {
            Category = _selectedCategory.Value,
            ProductCode = GetSelectedProductCode() ?? string.Empty,
            Unit = SelectedUnit() ?? string.Empty,
            Quantity = TryParseCount(QuantityBox.Text, out var quantity) ? quantity : 0,
            LabNo = TryParseCount(LabNoBox.Text, out var labNo) ? labNo : 0,
        };

        WriteField(line, e.Field, e.Text);

        // Nothing on the sheet and nothing in the fields: no line to start.
        if (line.ProductCode.Length == 0 && line.Unit.Length == 0 && line.Quantity <= 0) return;

        Page.Lines.Add(line);

        // Its quantity is on the sheet now, so the field must not put the same
        // line on the page a second time when the report is filed.
        QuantityBox.Clear();
    }

    /// <summary>What a line still wants before it can go out, or null when it is whole.</summary>
    private static string? MissingOn(ReportLine line) =>
        line.ProductCode.Length == 0 ? "کد کالا"
        : line.Unit.Length == 0 ? "واحد"
        : line.Quantity <= 0 ? "مقدار"
        : line.LabNo <= 0 ? "Lab.No"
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
        if (option is null) return;

        YearBox.SelectedItem = option;
        MonthBox.SelectedIndex = _persianCalendar.GetMonth(date) - 1;

        UpdateDayBoxItems();
        DayBox.SelectedItem = (DayBox.ItemsSource as List<NumberOption>)
            ?.FirstOrDefault(o => o.Value == _persianCalendar.GetDayOfMonth(date));

        UpdateDateDisplayText();
        UpdateLabNo();
        UpdateReportNumber();
    }

    /// <summary>
    /// The lines the fields are holding but that are not on the page yet:
    /// every filled row of the روانساز list, or the one line the other
    /// categories' fields make.
    /// </summary>
    private List<ReportLine> PendingLines()
    {
        if (_selectedCategory == ProductCategory.Ravansaz) return ProductRowLines().ToList();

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
        // Deliveries are typically reported the day after production, so default to yesterday.
        var defaultDate = DateTime.Today.AddDays(-1);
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
        UpdateLabNo();
        UpdateReportNumber();
        RefreshPreview();
    }

    private void Day_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;

        UpdateDateDisplayText();
        UpdateLabNo();
        UpdateReportNumber();
        RefreshPreview();
    }

    // ----------------------------------------------------------------- number

    /// <summary>
    /// Refills شماره for the selected date and says where it came from. Only
    /// the date moves it, so a hand-corrected number survives everything else
    /// done on the form.
    /// </summary>
    private void UpdateReportNumber()
    {
        var date = GetSelectedDate();
        var (number, basis) = _dataStore.SuggestReportNumber(date);

        ReportNumberBox.Text = number is int n ? PersianDigits.ToPersian(n.ToString()) : string.Empty;

        ReportNumberHint.Text = basis is null
            ? "اولین بار شماره فعلی را وارد کنید؛ از آن به بعد برای هر روز کاری خودکار یکی اضافه می‌شود."
            : basis.ReportDate.Date == date.Date
                ? "همان شماره گزارش ثبت‌شده همین روز."
                : $"یکی بیشتر از آخرین گزارش ({PersianDate.Format(basis.ReportDate)}، شماره {Persian(basis.Number ?? 0)}).";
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

        RavansazCard.Visibility = isRavansaz ? Visibility.Visible : Visibility.Collapsed;
        ProductCodeCard.Visibility = isRavansaz ? Visibility.Collapsed : Visibility.Visible;

        PlaceLabNo(isRavansaz);

        if (_selectedCategory == ProductCategory.Shooyande)
        {
            SimpleCodePanel.Visibility = Visibility.Collapsed;
            ShooyandePanel.Visibility = Visibility.Visible;
        }
        else
        {
            ShooyandePanel.Visibility = Visibility.Collapsed;
            SimpleCodeBox.ItemsSource = _selectedCategory == ProductCategory.Ravansaz
                ? ProductCatalog.RavansazCodes
                : ProductCatalog.MetabisulfiteCodes;
            SimpleCodeBox.SelectedIndex = SimpleCodeBox.Items.Count > 0 ? 0 : -1;

            // A list of one has nothing to pick: the chip by the title shows it.
            SimpleCodePanel.Visibility = SimpleCodeBox.Items.Count > 1 ? Visibility.Visible : Visibility.Collapsed;

            // Only روانساز carries a weight after its code.
            RavansazWeightPanel.Visibility = _selectedCategory == ProductCategory.Ravansaz
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        // مقدار opens the table when there is no code section above it, and
        // then the table's own border is edge enough.
        var codeShown = ShooyandePanel.Visibility == Visibility.Visible || SimpleCodePanel.Visibility == Visibility.Visible;
        QuantityHead.BorderThickness = new Thickness(0, codeShown ? 1 : 0, 0, 0);

        ApplyUnitOptions();
        UpdateComposedCodePreview();
        UpdateLabNo();
        RefreshPage();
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
        var (target, other) = onProductList
            ? (RavansazLabNoSlot, LineLabNoSlot)
            : (LineLabNoSlot, RavansazLabNoSlot);

        // Already where it belongs: moving it again would only take the caret
        // out of it while it is being typed in.
        if (ReferenceEquals(target.Content, LabNoBox)) return;

        // A control has one parent, so it leaves the old place before it takes the new.
        other.Content = null;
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
        var wanted = SelectedUnit();

        UnitBox.ItemsSource = _selectedCategory == ProductCategory.Ravansaz
            ? WithCustom(ProductCatalog.RavansazUnits)
            : ProductCatalog.Units;

        UnitBox.SelectedItem = UnitBox.Items.Cast<string>().FirstOrDefault(unit => unit == wanted);
        if (UnitBox.SelectedItem is null) UnitBox.SelectedIndex = 0;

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
        UpdateComposedCodePreview();
        RefreshPreview();
    }

    private void UpdateComposedCodePreview()
    {
        // روانساز reads its code back in its own box, under the weight.
        SimpleCodePreview.Text = _selectedCategory == ProductCategory.Ravansaz
            ? RavansazCode() ?? "—"
            : "—";

        var code = GetSelectedProductCode();
        CodeChip.Text = code ?? string.Empty;
        CodeChipBorder.Visibility = code is null ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>
    /// A شوینده code is made of its parts, e.g. SL-F02-A5-W17. Null while any
    /// part is still missing.
    /// </summary>
    private string? ShooyandeProductCode()
    {
        var brand = (BrandBox.SelectedItem as ShooyandeBrand)?.Code;
        var formula = FormulaBox.Text.Trim();
        var active = ActiveBox.SelectedItem as string;
        var weight = WeightBox.Text.Trim();

        if (string.IsNullOrEmpty(brand) || string.IsNullOrEmpty(formula) ||
            string.IsNullOrEmpty(active) || string.IsNullOrEmpty(weight))
            return null;

        return $"{brand}-F{formula.PadLeft(2, '0')}-{active}-W{weight}";
    }

    /// <summary>
    /// Refills Lab.No with the number worked out for the selected category and
    /// date. Any hand-typed value is replaced, because the number belongs to
    /// that category/date pairing — except while a row is being loaded back,
    /// which keeps the number it was added with.
    /// </summary>
    private void UpdateLabNo()
    {
        if (_isLoadingLine) return;

        if (_selectedCategory is null)
        {
            LabNoBox.Clear();
            return;
        }

        var labNo = _dataStore.GetLabNoForToday(_selectedCategory.Value, GetSelectedDate());
        LabNoBox.Text = PersianDigits.ToPersian(labNo.ToString());
    }

    private string? GetSelectedProductCode()
    {
        var code = _selectedCategory switch
        {
            ProductCategory.Shooyande => ShooyandeProductCode(),
            ProductCategory.Ravansaz => RavansazCode(),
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
        e.Handled = !e.Text.All(char.IsDigit);

    /// <summary>Quantity/Lab.No are displayed in Persian digits to match the source report; product codes stay Latin.</summary>
    private void PersianDigitsOnly_PreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        e.Handled = true;
        if (!e.Text.All(char.IsDigit)) return;

        var textBox = (TextBox)sender;
        var caret = textBox.SelectionStart;
        var persian = PersianDigits.ToPersian(e.Text);
        textBox.Text = textBox.Text.Remove(textBox.SelectionStart, textBox.SelectionLength).Insert(caret, persian);
        textBox.SelectionStart = caret + persian.Length;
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

        if (_selectedCategory is null)
        {
            error = "لطفا نوع محصول را انتخاب کنید.";
            return false;
        }

        var productCode = GetSelectedProductCode();
        if (string.IsNullOrWhiteSpace(productCode))
        {
            error = _selectedCategory == ProductCategory.Ravansaz && IsCustom(RavansazWeightBox.SelectedItem)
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

        // Filing the page files what is on it, suggestion and all.
        TakeUpSuggestion();

        var lines = new List<ReportLine>(Page.Lines);

        // Whatever the fields are still holding goes out with the page, so
        // filing straight after typing never loses it.
        foreach (var line in PendingLines())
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
            error = "هیچ ردیفی در برگه نیست. مشخصات کالا را وارد کنید و «افزودن ردیف» را بزنید.";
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

        _dataStore.RecordReport(report!);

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

        var dialog = new PrintDialog();

        try
        {
            dialog.PrintTicket = A5Landscape(dialog.PrintQueue);
        }
        catch (Exception)
        {
            // A driver that will not take the ticket still prints: the sheet is
            // fitted to whatever paper the dialog comes back with.
        }

        if (dialog.ShowDialog() != true) return;

        try
        {
            var page = PageFor(VoucherFor(report!), dialog.PrintableAreaWidth, dialog.PrintableAreaHeight);

            dialog.PrintVisual(page, $"گزارش تحویل {ProductCatalog.DisplayName(report!.Category)} {DateDisplayText.Text}");
            SetStatus($"برگه {ProductCatalog.DisplayName(report.Category)} برای چاپ فرستاده شد — {Persian(report.Lines.Count)} ردیف");
        }
        catch (Exception ex)
        {
            ShowError($"خطا در چاپ:\n{ex.Message}");
        }
    }

    /// <summary>
    /// The printer's ticket, asked for A5 on its side. Built on the queue's own
    /// ticket so everything else the printer is set to — its tray, its quality —
    /// is left as it stands.
    /// </summary>
    private static PrintTicket A5Landscape(PrintQueue? queue)
    {
        var ticket = queue?.UserPrintTicket ?? queue?.DefaultPrintTicket ?? new PrintTicket();

        ticket.PageMediaSize = new PageMediaSize(PageMediaSizeName.ISOA5);
        ticket.PageOrientation = PageOrientation.Landscape;

        return ticket;
    }

    /// <summary>A sheet of its own for the printer, drawn as plain print.</summary>
    private static DeliveryVoucherPage VoucherFor(DeliveryReport report)
    {
        var sheet = new DeliveryVoucherPage();

        sheet.Apply(new DeliveryVoucherSpec
        {
            // Nothing on paper is written on, so no row is editable and no row
            // is tinted or faint: the page prints as the pad does.
            EditableRows = 0,
            ReportDate = report.ReportDate,
            Number = report.Number,
            Rows = report.Lines.Select(line => ToRow(line, isPending: false)).ToList(),
            LabOfficerSignature = report.LabOfficerSignature,
            WarehouseReceiverSignature = report.WarehouseReceiverSignature,
            ProductionDelivererSignature = report.ProductionDelivererSignature,
        });

        return sheet;
    }

    /// <summary>
    /// Lays the sheet onto the paper the dialog came back with: scaled to fit
    /// and centred, and turned onto its side if the paper is standing up — a
    /// driver that would not take the landscape ticket then still prints the
    /// form the right way round rather than cropping it.
    /// </summary>
    private static Visual PageFor(DeliveryVoucherPage sheet, double pageWidth, double pageHeight)
    {
        var turn = pageHeight > pageWidth;
        var across = turn ? pageHeight : pageWidth;
        var down = turn ? pageWidth : pageHeight;

        var scale = Math.Min(across / sheet.Width, down / sheet.Height);

        var fit = new TransformGroup();
        fit.Children.Add(new ScaleTransform(scale, scale));
        if (turn) fit.Children.Add(new RotateTransform(90));
        sheet.LayoutTransform = fit;

        // The sheet keeps its own size, so the page centres it.
        var page = new Grid { Width = pageWidth, Height = pageHeight };
        page.Children.Add(sheet);

        // Off the visual tree, nothing lays the page out on its own.
        var paper = new Size(pageWidth, pageHeight);
        page.Measure(paper);
        page.Arrange(new Rect(paper));
        page.UpdateLayout();

        return page;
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
            SetStatus($"فایل اکسل ساخته شد: {Path.GetFileName(dialog.FileName)}");

            // Open the finished file so it can be checked and printed straight away.
            Process.Start(new ProcessStartInfo(dialog.FileName) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowError($"خطا در ساخت فایل اکسل:\n{ex.Message}");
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

        foreach (var slot in _signatureSlots.Values)
            SetSignatureApplied(slot, true);

        UpdateLabNo();

        // The report just filed now counts: another page for the same day
        // takes its number, the next day counts on from it, and it is what the
        // category's next page is suggested from.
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
