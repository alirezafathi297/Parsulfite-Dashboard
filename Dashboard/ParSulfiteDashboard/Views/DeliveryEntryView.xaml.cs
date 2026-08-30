using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ParSulfiteDashboard.Models;
using ParSulfiteDashboard.Services;
using ParSulfiteDashboard.Utils;

namespace ParSulfiteDashboard.Views;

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

    /// <summary>Latest Persian year offered in the year dropdown.</summary>
    private const int LastSelectableYear = 1420;

    private enum LayoutMode { Narrow, Medium, Wide }

    private const double MediumBreakpoint = 760;
    private const double WideBreakpoint = 1100;

    private enum SignatureRole { LabOfficer, WarehouseReceiver, ProductionDeliverer }

    private readonly AppDataStore _dataStore;
    private readonly ExcelReportService _excelReportService = new();
    private readonly PersianCalendar _persianCalendar = new();
    private Dictionary<SignatureRole, SignatureSlot> _signatureSlots = new();
    private ProductCategory? _selectedCategory;
    private LayoutMode? _layoutMode;

    public DeliveryEntryView(AppDataStore dataStore)
    {
        _dataStore = dataStore;

        InitializeComponent();

        InitializePersianDatePicker();
        InitializeSignatureSlots();

        BrandBox.ItemsSource = ProductCatalog.ShooyandeBrands;
        ActiveBox.ItemsSource = ProductCatalog.ActiveOptions;
        UnitBox.ItemsSource = ProductCatalog.Units;
        UnitBox.SelectedIndex = 0;

        CategoryBox.SelectedIndex = 0;

        // ActualWidth is still 0 in the constructor, so wait until the view is
        // measured before choosing a layout mode.
        Loaded += (_, _) => ApplyResponsiveLayout();
    }

    /// <summary>Only re-flows when crossing a breakpoint, not on every resize pixel.</summary>
    private void Root_SizeChanged(object sender, SizeChangedEventArgs e) => ApplyResponsiveLayout();

    private void ApplyResponsiveLayout()
    {
        var mode = ActualWidth >= WideBreakpoint ? LayoutMode.Wide
            : ActualWidth >= MediumBreakpoint ? LayoutMode.Medium
            : LayoutMode.Narrow;

        if (_layoutMode == mode) return;
        _layoutMode = mode;

        var columnCount = mode switch { LayoutMode.Wide => 3, LayoutMode.Medium => 2, _ => 1 };

        // Rebuild the exact number of columns needed instead of collapsing unused
        // ones to zero width — removes any ambiguity about star-sizing leftovers.
        TopCardsGrid.ColumnDefinitions.Clear();
        for (var i = 0; i < columnCount; i++)
            TopCardsGrid.ColumnDefinitions.Add(new ColumnDefinition());

        var cards = new[] { DateCategoryCard, ProductCodeCard, QuantityLabNoCard };
        var rowCount = (int)Math.Ceiling(cards.Length / (double)columnCount);

        TopCardsGrid.RowDefinitions.Clear();
        for (var i = 0; i < rowCount; i++)
            TopCardsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        for (var i = 0; i < cards.Length; i++)
        {
            var row = i / columnCount;
            // Column 0 renders rightmost: the content panel is RightToLeft.
            var column = i % columnCount;
            var itemsInThisRow = Math.Min(columnCount, cards.Length - row * columnCount);
            var spansFullRow = itemsInThisRow == 1 && columnCount > 1;

            Grid.SetRow(cards[i], row);
            Grid.SetColumn(cards[i], column);
            Grid.SetColumnSpan(cards[i], spansFullRow ? columnCount : 1);

            cards[i].Margin = spansFullRow
                ? new Thickness(0, 0, 0, 14)
                : new Thickness(column == 0 ? 0 : 8, 0, column == columnCount - 1 ? 0 : 8, 14);
        }
    }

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

    private void CategoryBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var tag = (CategoryBox.SelectedItem as ComboBoxItem)?.Tag as string;
        _selectedCategory = tag switch
        {
            "Ravansaz" => ProductCategory.Ravansaz,
            "Shooyande" => ProductCategory.Shooyande,
            "Builder" => ProductCategory.Builder,
            _ => null,
        };

        if (_selectedCategory == ProductCategory.Shooyande)
        {
            SimpleCodePanel.Visibility = Visibility.Collapsed;
            ShooyandePanel.Visibility = Visibility.Visible;
        }
        else
        {
            ShooyandePanel.Visibility = Visibility.Collapsed;
            SimpleCodePanel.Visibility = Visibility.Visible;
            SimpleCodeBox.ItemsSource = _selectedCategory == ProductCategory.Ravansaz
                ? ProductCatalog.RavansazCodes
                : ProductCatalog.BuilderCodes;
            SimpleCodeBox.SelectedIndex = SimpleCodeBox.Items.Count > 0 ? 0 : -1;
        }

        UpdateComposedCodePreview();
        UpdateLabNo();
    }

    private void ShooyandeField_Changed(object sender, RoutedEventArgs e) => UpdateComposedCodePreview();

    private void YearOrMonth_Changed(object sender, SelectionChangedEventArgs e)
    {
        UpdateDayBoxItems();
        UpdateDateDisplayText();
        UpdateLabNo();
    }

    private void Day_Changed(object sender, SelectionChangedEventArgs e)
    {
        UpdateDateDisplayText();
        UpdateLabNo();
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

    private void UpdateComposedCodePreview()
    {
        if (_selectedCategory != ProductCategory.Shooyande)
        {
            ComposedCodePreview.Text = "—";
            return;
        }

        var brand = (BrandBox.SelectedItem as ShooyandeBrand)?.Code;
        var formula = FormulaBox.Text.Trim();
        var active = ActiveBox.SelectedItem as string;
        var weight = WeightBox.Text.Trim();

        if (string.IsNullOrEmpty(brand) || string.IsNullOrEmpty(formula) ||
            string.IsNullOrEmpty(active) || string.IsNullOrEmpty(weight))
        {
            ComposedCodePreview.Text = "—";
            return;
        }

        ComposedCodePreview.Text = $"{brand}-F{formula.PadLeft(2, '0')}-{active}-W{weight}";
    }

    /// <summary>
    /// Refills Lab.No with the number worked out for the selected category and
    /// date. Any hand-typed value is replaced, because the number belongs to
    /// that category/date pairing.
    /// </summary>
    private void UpdateLabNo()
    {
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
        string? code;

        if (_selectedCategory == ProductCategory.Shooyande)
        {
            code = ComposedCodePreview.Text;
            if (code == "—") return null;
        }
        else
        {
            code = SimpleCodeBox.SelectedItem as string;
        }

        // Codes always go on the form in capitals.
        return code?.ToUpperInvariant();
    }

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

    private void ToggleSignature(SignatureRole role)
    {
        if (_signatureSlots.TryGetValue(role, out var slot))
            SetSignatureApplied(slot, !slot.IsApplied);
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

    /// <summary>PNG bytes for a slot, or null when its signature is removed.</summary>
    private byte[]? GetSignaturePng(SignatureRole role)
    {
        if (!_signatureSlots.TryGetValue(role, out var slot) || !slot.IsApplied || slot.Source is null)
            return null;

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(slot.Source));

        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    /// <summary>
    /// Builds a record from whatever is on the form right now. Shared by ثبت
    /// اطلاعات and خروجی اکسل, so a sheet can be produced without registering
    /// the entry first.
    /// </summary>
    private bool TryBuildRecord(out SubmissionRecord? record, out string? error)
    {
        record = null;
        error = null;

        if (_selectedCategory is null)
        {
            error = "لطفا نوع محصول را انتخاب کنید.";
            return false;
        }

        var productCode = GetSelectedProductCode();
        if (string.IsNullOrWhiteSpace(productCode))
        {
            error = "لطفا کد کالا را کامل مشخص کنید.";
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

        var entryDate = GetSelectedDate();

        record = new SubmissionRecord
        {
            EntryDate = entryDate,
            Category = _selectedCategory.Value,
            ProductCode = productCode,
            Quantity = quantity,
            Unit = UnitBox.SelectedItem as string ?? string.Empty,
            LabNo = labNo,
            LabOfficerSignaturePng = GetSignaturePng(SignatureRole.LabOfficer),
            WarehouseReceiverSignaturePng = GetSignaturePng(SignatureRole.WarehouseReceiver),
            ProductionDelivererSignaturePng = GetSignaturePng(SignatureRole.ProductionDeliverer),
        };

        return true;
    }

    private void Submit_Click(object sender, RoutedEventArgs e)
    {
        ValidationMessage.Visibility = Visibility.Collapsed;

        if (!TryBuildRecord(out var record, out var error))
        {
            ShowValidationError(error!);
            return;
        }

        // Carry a hand-corrected Lab.No forward, so the next day counts on from
        // the number actually used rather than the one this app worked out.
        _dataStore.SetLabNo(record!.Category, record.EntryDate, record.LabNo);
        _dataStore.RecordSubmission(record);

        StatusText.Text =
            $"ثبت شد: {ProductCatalog.DisplayName(record.Category)} / {record.ProductCode} — {DateTime.Now:HH:mm:ss}";

        ResetFormForNextEntry();
    }

    private void ExportExcel_Click(object sender, RoutedEventArgs e)
    {
        ValidationMessage.Visibility = Visibility.Collapsed;

        var reportDate = GetSelectedDate();
        var records = _dataStore.GetSubmissions(reportDate);

        // Include the row currently on the form so the sheet can be produced
        // before pressing ثبت اطلاعات. After a submit the quantity is cleared,
        // so a just-registered row is never counted twice.
        var hasPending = TryBuildRecord(out var pending, out var formError);
        if (hasPending) records.Add(pending!);

        if (records.Count == 0)
        {
            ShowValidationError(formError ?? "برای این تاریخ هیچ رکوردی ثبت نشده است.");
            return;
        }

        var vouchers = records.GroupBy(r => r.Category).ToList();

        var suggestedName = $"گزارش تحویل روزانه {DateDisplayText.Text.Replace('/', '-')}.xlsx";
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
            _excelReportService.Export(vouchers, reportDate, dialog.FileName);
            StatusText.Text = $"فایل اکسل ساخته شد: {Path.GetFileName(dialog.FileName)}";

            // Open the finished file so it can be checked and printed straight away.
            Process.Start(new ProcessStartInfo(dialog.FileName) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"خطا در ساخت فایل اکسل:\n{ex.Message}",
                "خطا",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void ShowValidationError(string message)
    {
        ValidationMessage.Text = message;
        ValidationMessage.Visibility = Visibility.Visible;
    }

    private void ResetFormForNextEntry()
    {
        QuantityBox.Clear();

        // Signatures are fixed images, so restore them for the next entry
        // rather than clearing them like the old drawn ones.
        foreach (var slot in _signatureSlots.Values)
            SetSignatureApplied(slot, true);

        QuantityBox.Focus();
    }

}
