using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using ParSulfiteDashboard.Controls;
using ParSulfiteDashboard.Models;
using ParSulfiteDashboard.Services;
using ParSulfiteDashboard.Utils;

namespace ParSulfiteDashboard.Views;

public partial class DeliverySupplementPrintView : UserControl
{
    private sealed record RowChoice(int Index, string Label);
    private sealed record EditorChoice(SupplementRecord Record, string Label);

    private sealed class SupplementRecord(int number, DockPanel panel, ComboBox destination, ProductCategory category)
    {
        public int Number { get; } = number;
        public DockPanel Panel { get; } = panel;
        public ComboBox Destination { get; } = destination;
        public ProductCategory Category { get; } = category;
        public int TargetRow { get; set; } = -1;
        public string Product { get; set; } = string.Empty;
        public string Weight { get; set; } = string.Empty;
        public string Unit { get; set; } = string.Empty;
        public string Quantity { get; set; } = string.Empty;
        public string LabNo { get; set; } = string.Empty;
        public string? PreviewCode { get; set; }
        public bool RecommendUnit { get; set; } = true;
    }

    private const int MaxAdditions = 6;
    private static readonly RowChoice[] RowChoices = Enumerable.Range(0, DeliveryVoucherSpec.RowsPerVoucher)
        .Select(row => new RowChoice(row, Persian(row + 1))).ToArray();

    private readonly DeliveryVoucherSpec _guide;
    private readonly AppDataStore? _dataStore;
    private readonly DeliveryReport? _saveTarget;
    private readonly SupplementRecord[] _records;
    private bool _updatingDestinations;
    private bool _loadingEditor;

    public event EventHandler? CloseRequested;
    public event EventHandler? ReportSaved;

    public DeliverySupplementPrintView(DeliveryVoucherSpec guide, AppDataStore? dataStore = null)
    {
        _dataStore = dataStore;
        _saveTarget = guide.Category is { } category ? dataStore?.GetReports(category)
            .OrderBy(report => report.SubmittedAt).ThenBy(report => report.ReportDate).LastOrDefault() : null;
        _guide = _saveTarget is null ? guide : DeliveryReportOutput.VoucherSpec(_saveTarget);
        InitializeComponent();
        SaveChangesButton.IsEnabled = _saveTarget is not null;
        SaveTargetText.Text = _saveTarget is null ? "برای این گروه هنوز گزارشی ثبت نشده است."
            : $"آخرین ثبت {ProductCatalog.DisplayName(_saveTarget.Category)} · "
                + (_saveTarget.Number is { } number ? $"شماره {Persian(number)} · " : string.Empty)
                + $"{PersianDate.Format(_saveTarget.ReportDate)}\nردیف‌های انتخاب‌شده در همین گزارش ذخیره می‌شوند.";
        ConfigureEditor(_guide.Category ?? ProductCategory.Ravansaz);
        _records = Enumerable.Range(1, MaxAdditions).Select(AddDestinationPicker).ToArray();
        RecordCountPicker.ItemsSource = RowChoices.Take(MaxAdditions).ToArray();
        RecordCountPicker.SelectedIndex = 0;
        Loaded += (_, _) => RecordCountPicker.Focus();
    }

    private IEnumerable<SupplementRecord> ActiveRecords => _records.Take(RecordCountPicker.SelectedIndex + 1);
    private SupplementRecord? EditedRecord => (RecordEditorPicker.SelectedItem as EditorChoice)?.Record;

    private void ConfigureEditor(ProductCategory category)
    {
        var detergent = category == ProductCategory.Shooyande;
        var metabisulfite = category == ProductCategory.Metabisulfite;
        ProductLabel.Text = detergent ? "فرمول" : "کد کالا";
        ProductPicker.Visibility = detergent ? Visibility.Collapsed : Visibility.Visible;
        FormulaBox.Visibility = WeightBox.Visibility = detergent ? Visibility.Visible : Visibility.Collapsed;
        WeightPicker.Visibility = !detergent && !metabisulfite ? Visibility.Visible : Visibility.Collapsed;
        WeightInput.Visibility = LabInput.Visibility = metabisulfite ? Visibility.Collapsed : Visibility.Visible;
        ProductPicker.ItemsSource = metabisulfite ? ProductCatalog.MetabisulfiteCodes : ProductCatalog.RavansazCodes;
        if (!metabisulfite)
        {
            ProductPicker.FontFamily = new FontFamily("Segoe UI");
            ProductPicker.FlowDirection = FlowDirection.LeftToRight;
        }
        WeightPicker.ItemsSource = ProductCatalog.RavansazWeights;
        UnitPicker.ItemsSource = category switch
        {
            ProductCategory.Shooyande => ProductCatalog.ShooyandeUnits,
            ProductCategory.Metabisulfite => ProductCatalog.MetabisulfiteUnits,
            _ => ProductCatalog.RavansazUnits,
        };

        foreach (var picker in new[] { ProductPicker, WeightPicker, UnitPicker })
        {
            picker.SelectionChanged += EditorPicker_Changed;
            picker.AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler(EditorPickerText_Changed), true);
        }
    }

    private SupplementRecord AddDestinationPicker(int number)
    {
        var label = $"رکورد {Persian(number)}";
        var destination = new ComboBox { DisplayMemberPath = nameof(RowChoice.Label), Width = 80, Margin = new Thickness(0) };
        AutomationProperties.SetName(destination, $"ردیف چاپ {label}");
        destination.SelectionChanged += Destination_Changed;
        DockPanel.SetDock(destination, Dock.Right);
        var panel = new DockPanel { Margin = new Thickness(0, 0, 0, 5), Visibility = Visibility.Collapsed };
        panel.Children.Add(destination);
        panel.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
        DestinationRows.Children.Add(panel);
        var category = _guide.Category ?? ProductCategory.Ravansaz;
        return new SupplementRecord(number, panel, destination, category)
        {
            Weight = category == ProductCategory.Ravansaz ? ProductCatalog.RavansazWeights[0] : string.Empty,
        };
    }

    private void RecordCount_Changed(object sender, SelectionChangedEventArgs e)
    {
        var assigned = new HashSet<int>();
        foreach (var record in ActiveRecords)
        {
            if (record.TargetRow >= 0 && assigned.Add(record.TargetRow)) continue;
            // Prefer a row with no existing content in the guide.
            record.TargetRow = RowChoices.OrderBy(row => row.Index < _guide.Rows.Count
                    && !string.IsNullOrWhiteSpace(_guide.Rows[row.Index].ProductCode))
                .First(row => !assigned.Contains(row.Index)).Index;
            assigned.Add(record.TargetRow);
        }
        UpdateDestinations();
    }

    private void Destination_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingDestinations || sender is not ComboBox { SelectedItem: RowChoice row } destination) return;
        var record = ActiveRecords.FirstOrDefault(record => record.Destination == destination);
        if (record is null) return;
        record.TargetRow = row.Index;
        UpdateDestinations(record);
    }

    private void UpdateDestinations(SupplementRecord? selectedRecord = null)
    {
        var active = ActiveRecords.ToArray();
        selectedRecord ??= EditedRecord;
        var occupied = active.Select(record => record.TargetRow).ToHashSet();
        _updatingDestinations = true;
        try
        {
            for (var index = 0; index < _records.Length; index++)
                _records[index].Panel.Visibility = index < active.Length ? Visibility.Visible : Visibility.Collapsed;
            foreach (var record in active)
            {
                record.Destination.ItemsSource = RowChoices.Where(row => row.Index == record.TargetRow || !occupied.Contains(row.Index)).ToArray();
                record.Destination.SelectedItem = RowChoices[record.TargetRow];
            }
        }
        finally
        {
            _updatingDestinations = false;
        }
        var choices = active.Select(record => new EditorChoice(record,
            $"رکورد {Persian(record.Number)} · ردیف {Persian(record.TargetRow + 1)}")).ToArray();
        RecordEditorPicker.ItemsSource = choices;
        RecordEditorPicker.SelectedItem = choices.FirstOrDefault(choice => ReferenceEquals(choice.Record, selectedRecord))
            ?? choices.FirstOrDefault();
        RecordEditorPicker.Visibility = choices.Length > 1 ? Visibility.Visible : Visibility.Collapsed;
        PrintFeedback.Visibility = Visibility.Collapsed;
        RefreshPreview();
    }

    private void RecordEditor_Changed(object sender, SelectionChangedEventArgs e) => LoadEditor();

    private void LoadEditor()
    {
        if (EditedRecord is not { } record) return;
        _loadingEditor = true;
        try
        {
            if (record.Category == ProductCategory.Shooyande)
            {
                FormulaBox.Text = record.Product;
                WeightBox.Text = record.Weight;
            }
            else
            {
                ProductPicker.Text = record.Product;
                WeightPicker.Text = record.Weight;
            }
            UnitPicker.Text = record.Unit;
            QuantityInput.Text = record.Quantity;
            LabNumberInput.Text = record.LabNo;
        }
        finally
        {
            _loadingEditor = false;
        }
    }

    private void EditorText_Changed(object sender, TextChangedEventArgs e) =>
        SetEditorValue((TextBox)sender, ((TextBox)sender).Text);

    private void EditorPickerText_Changed(object sender, TextChangedEventArgs e)
    {
        if (e.OriginalSource is TextBox text) SetEditorValue((ComboBox)sender, text.Text);
    }

    private void EditorPicker_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (sender is ComboBox { SelectedItem: string value } picker) SetEditorValue(picker, value);
    }

    private void SetEditorValue(Control input, string value)
    {
        if (_loadingEditor || EditedRecord is not { } record) return;

        if (input == ProductPicker || input == FormulaBox)
        {
            if (record.Product == value) return;
            record.Product = value;
            record.PreviewCode = null;
            SuggestUnit(record);
        }
        else if (input == WeightPicker || input == WeightBox)
        {
            if (record.Weight == value) return;
            record.Weight = value;
            record.PreviewCode = null;
            SuggestUnit(record);
        }
        else if (input == UnitPicker)
        {
            if (record.Unit == value) return;
            record.Unit = value;
            record.RecommendUnit = string.IsNullOrWhiteSpace(value);
        }
        else if (input == QuantityInput) record.Quantity = value;
        else if (input == LabNumberInput) record.LabNo = value;

        PrintFeedback.Visibility = Visibility.Collapsed;
        RefreshPreview();
    }

    private void SuggestUnit(SupplementRecord record)
    {
        if (!record.RecommendUnit) return;
        var product = record.Product.Trim();
        var recommendation = record.Category switch
        {
            ProductCategory.Metabisulfite => ProductCatalog.RecommendedMetabisulfiteUnit(product),
            ProductCategory.Shooyande when DeliveryEntryView.TryParseShooyandeWeight(record.Weight, out var weight) =>
                ProductCatalog.RecommendedShooyandeUnit(DeliveryEntryView.NormalizeShooyandeFormula(product), weight),
            ProductCategory.Ravansaz when product.Length > 0 =>
                ProductCatalog.RecommendedRavansazUnit(product, DeliveryEntryView.NormaliseWeight(record.Weight)),
            _ => null,
        };
        if (recommendation is null || recommendation == record.Unit) return;

        record.Unit = recommendation;
        _loadingEditor = true;
        try { UnitPicker.Text = recommendation; }
        finally { _loadingEditor = false; }
    }

    private void Voucher_CellEdited(object sender, VoucherEditEventArgs e)
    {
        var record = ActiveRecords.FirstOrDefault(record => record.TargetRow == e.Row);
        if (record is null) return;

        var text = e.Text.Trim();
        switch (e.Field)
        {
            case VoucherField.ProductCode:
                record.PreviewCode = text.ToUpperInvariant();
                var split = record.Category == ProductCategory.Metabisulfite
                    ? -1 : record.PreviewCode.LastIndexOf("-W", StringComparison.Ordinal);
                record.Product = split < 0 ? record.PreviewCode : record.PreviewCode[..split];
                var weightStart = split + (record.Category == ProductCategory.Shooyande ? 2 : 1);
                record.Weight = split < 0 ? string.Empty : record.PreviewCode[weightStart..];
                break;
            case VoucherField.Unit:
                record.Unit = text;
                record.RecommendUnit = text.Length == 0;
                break;
            case VoucherField.Quantity: record.Quantity = text; break;
            case VoucherField.LabNo: record.LabNo = text; break;
        }
        if (ReferenceEquals(record, EditedRecord)) LoadEditor();
        PrintFeedback.Visibility = Visibility.Collapsed;
        RefreshPreview();
    }

    private static int PositiveNumber(string text) =>
        int.TryParse(PersianDigits.ToLatin(text), out var value) && value > 0 ? value : 0;

    private static string ProductCode(SupplementRecord record)
    {
        if (record.PreviewCode is not null) return record.PreviewCode;
        var product = record.Product.Trim();
        if (product.Length == 0) return string.Empty;
        return record.Category switch
        {
            ProductCategory.Shooyande => DeliveryEntryView.ComposeShooyandeCode(product, record.Weight) ?? string.Empty,
            ProductCategory.Ravansaz when DeliveryEntryView.NormaliseWeight(record.Weight) is { } weight =>
                $"{product}-{weight}".ToUpperInvariant(),
            _ => product.ToUpperInvariant(),
        };
    }

    private static ReportLine ToLine(SupplementRecord record) => new()
    {
        Category = record.Category,
        ProductCode = ProductCode(record),
        Quantity = PositiveNumber(record.Quantity),
        Unit = record.Unit.Trim(),
        LabNo = PositiveNumber(record.LabNo),
    };

    private Dictionary<int, DeliveryVoucherRow> VoucherRows() => ActiveRecords.ToDictionary(record => record.TargetRow, record =>
    {
        var line = ToLine(record);
        return new DeliveryVoucherRow { ProductCode = line.ProductCode, Quantity = line.Quantity, Unit = line.Unit, LabNo = line.LabNo };
    });

    private void RefreshPreview() => SupplementVoucher.Apply(_guide, VoucherRows());

    private bool TryBuildSupplement(out IReadOnlyDictionary<int, DeliveryVoucherRow>? rows, out string? error)
    {
        foreach (var record in ActiveRecords)
        {
            if (DeliveryEntryView.MissingOn(ToLine(record)) is not { } missing) continue;
            rows = null;
            error = $"ردیف {Persian(record.TargetRow + 1)}: {missing} را کامل کنید.";
            RecordEditorPicker.SelectedItem = RecordEditorPicker.Items.Cast<EditorChoice>()
                .First(choice => ReferenceEquals(choice.Record, record));
            return false;
        }
        rows = VoucherRows();
        error = null;
        return true;
    }

    private void Print_Click(object sender, RoutedEventArgs e)
    {
        // Moving focus commits the last edited preview cell before validation.
        PrintAdditionsButton.Focus();
        if (!TryBuildSupplement(out var rows, out var error))
        {
            ShowFeedback(error!, "ErrorBrush");
            return;
        }

        try
        {
            if (DeliveryReportOutput.PrintSupplement(_guide, rows!))
                ShowFeedback($"{Persian(rows!.Count)} ردیف برای چاپ فرستاده شد.", "BrandDarkBrush");
        }
        catch (Exception ex)
        {
            ShowFeedback($"خطا در چاپ: {ex.Message}", "ErrorBrush");
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        SaveChangesButton.Focus();
        if (_dataStore is null || _saveTarget is null) return;
        if (!TryBuildSupplement(out _, out var error))
        {
            ShowFeedback(error!, "ErrorBrush");
            return;
        }

        // Rebuild from the opening snapshot so resaving a moved or removed
        // addition does not leave its previously saved copy in another row.
        var lines = _saveTarget.PositionedLines().ToDictionary(item => item.Row, item => item.Line);
        foreach (var record in ActiveRecords) lines[record.TargetRow] = ToLine(record);
        var updated = lines.OrderBy(item => item.Key).Select(item => new ReportLine
        {
            Category = item.Value.Category,
            ProductCode = item.Value.ProductCode,
            Quantity = item.Value.Quantity,
            Unit = item.Value.Unit,
            LabNo = item.Value.LabNo,
            VoucherRowIndex = item.Key,
        }).ToList();

        try
        {
            if (!_dataStore.UpdateReportLines(_saveTarget.Category, _saveTarget.Id, updated))
            {
                ShowFeedback("این گزارش دیگر در تاریخچه موجود نیست. پنل را دوباره باز کنید.", "ErrorBrush");
                return;
            }
            ReportSaved?.Invoke(this, EventArgs.Empty);
            ShowFeedback("تغییرات در آخرین گزارش ثبت‌شده ذخیره شد.", "BrandDarkBrush");
        }
        catch (Exception ex)
        {
            ShowFeedback($"خطا در ذخیره: {ex.Message}", "ErrorBrush");
        }
    }

    private void ShowFeedback(string text, string brush)
    {
        PrintFeedback.Text = text;
        PrintFeedback.SetResourceReference(ForegroundProperty, brush);
        PrintFeedback.Visibility = Visibility.Visible;
    }

    private void Close_Click(object sender, RoutedEventArgs e) => CloseRequested?.Invoke(this, EventArgs.Empty);

    private void Panel_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    private static string Persian(int value) => PersianDigits.ToPersian(value.ToString());
}
