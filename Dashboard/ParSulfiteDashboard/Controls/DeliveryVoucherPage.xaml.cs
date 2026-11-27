using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ParSulfiteDashboard.Models;
using ParSulfiteDashboard.Utils;

namespace ParSulfiteDashboard.Controls;

/// <summary>Which entry on the voucher an edit was made to.</summary>
public enum VoucherField
{
    Number,
    Date,
    LabNo,
    Unit,
    Quantity,
    ProductCode,
}

/// <summary>An entry written straight onto the voucher.</summary>
public class VoucherEditEventArgs : EventArgs
{
    public required VoucherField Field { get; init; }

    /// <summary>The line it belongs to, zero-based. Meaningless for the header.</summary>
    public int Row { get; init; }

    public required string Text { get; init; }
}

/// <summary>
/// One voucher of the daily delivery report. The preview renders this, laid out
/// to the page the workbook prints, so what the form shows and what comes out of
/// Excel are the same page.
/// <para>
/// It is also written on directly: the شماره, the تاریخ and the lines already on
/// the page take the caret, and every change is handed to whoever owns the
/// report through <see cref="CellEdited"/> rather than kept here — the sheet
/// draws what it is given and nothing more.
/// </para>
/// </summary>
public partial class DeliveryVoucherPage : UserControl
{
    /// <summary>The product code prints large in a Latin serif, as on the paper form.</summary>
    private static readonly FontFamily CodeFont = new("Cambria");

    /// <summary>Use the same gray text for suggested rows and rows awaiting transfer.</summary>
    private const double PreviewRowOpacity = 0.4;

    private readonly TextBox[] _labNo = new TextBox[DeliveryVoucherSpec.RowsPerVoucher];
    private readonly TextBox[] _unit = new TextBox[DeliveryVoucherSpec.RowsPerVoucher];
    private readonly TextBox[] _quantity = new TextBox[DeliveryVoucherSpec.RowsPerVoucher];
    private readonly TextBox[] _productCode = new TextBox[DeliveryVoucherSpec.RowsPerVoucher];
    private readonly TextBox[] _rowNumber = new TextBox[DeliveryVoucherSpec.RowsPerVoucher];
    private readonly Border[] _supplementRowFill = new Border[DeliveryVoucherSpec.RowsPerVoucher];

    /// <summary>Raised when something written on the sheet is ready to be taken up.</summary>
    public event EventHandler<VoucherEditEventArgs>? CellEdited;

    /// <summary>
    /// The laid-out form and footer, excluding the white A5 paper background.
    /// Printing fits these bounds so existing page margins are not added twice.
    /// </summary>
    public Rect PrintContentBounds => Sheet.TransformToAncestor(this)
        .TransformBounds(VisualTreeHelper.GetDescendantBounds(Sheet));

    public DeliveryVoucherPage()
    {
        InitializeComponent();

        BuildDataRows();
        BuildFormRules();

        PrepareHeaderCell(NumberText, VoucherField.Number, 0);
        PrepareHeaderCell(DateText, VoucherField.Date, 0);

        LabOfficerSignature.Source = TryLoadAsset("signature-lab-officer.png");
        WarehouseReceiverSignature.Source = TryLoadAsset("signature-warehouse-receiver.png");
        ProductionDelivererSignature.Source = TryLoadAsset("signature-production-deliverer.png");
    }

    /// <summary>
    /// Lays the seven data lines out once, so a refresh only writes text into
    /// cells that already exist rather than rebuilding the table on a keystroke.
    /// </summary>
    private void BuildDataRows()
    {
        foreach (var column in Sheet.ColumnDefinitions)
            DataRows.ColumnDefinitions.Add(new ColumnDefinition { Width = column.Width });

        for (var row = 0; row < DeliveryVoucherSpec.RowsPerVoucher; row++)
        {
            DataRows.RowDefinitions.Add(new RowDefinition { Height = Sheet.RowDefinitions[row + 2].Height });

            var fill = new Border { IsHitTestVisible = false, Visibility = Visibility.Collapsed };
            fill.SetResourceReference(BackgroundProperty, "BrandLightBrush");
            Grid.SetRow(fill, row);
            Grid.SetColumnSpan(fill, 7);
            DataRows.Children.Add(fill);
            _supplementRowFill[row] = fill;

            _labNo[row] = AddCell(row, 0, 2, VoucherField.LabNo);
            _labNo[row].FontSize = 21;

            _unit[row] = AddCell(row, 2, 1, VoucherField.Unit);

            _quantity[row] = AddCell(row, 3, 1, VoucherField.Quantity);
            _quantity[row].FontSize = 32;
            _quantity[row].FontWeight = FontWeights.Normal;
            // B Zar has generous font-wide line metrics. Use the form's line
            // height so the large digits sit in the middle of the ruled row.
            TextBlock.SetLineHeight(_quantity[row], 28);
            TextBlock.SetLineStackingStrategy(_quantity[row], LineStackingStrategy.BlockLineHeight);

            // شرح takes three columns, and the code sits at its left end in a
            // Latin serif, big and bold, as the paper form has it.
            _productCode[row] = AddCell(row, 4, 3, VoucherField.ProductCode);
            _productCode[row].FontFamily = CodeFont;
            _productCode[row].FontSize = 26;
            _productCode[row].FontWeight = FontWeights.Bold;
            _productCode[row].FlowDirection = FlowDirection.LeftToRight;
            _productCode[row].TextAlignment = TextAlignment.Left;
            _productCode[row].Padding = new Thickness(4, 0, 0, 0);

            // ردیف is pre-printed on the pad: it counts the lines, filled or
            // not, so it is the one cell of a line nobody writes on.
            var index = AddCell(row, 7, 1, VoucherField.Number);
            index.Text = PersianDigits.ToPersian((row + 1).ToString());
            index.IsReadOnly = true;
            index.ToolTip = null;
            _rowNumber[row] = index;
        }
    }

    /// <summary>
    /// Double-weight rules retain the original grid and outside dimensions.
    /// Draw shared edges once and move the outer strokes inward as they thicken.
    /// </summary>
    private void BuildFormRules()
    {
        var x = new double[Sheet.ColumnDefinitions.Count + 1];
        for (var i = 0; i < Sheet.ColumnDefinitions.Count; i++)
            x[i + 1] = x[i] + Sheet.ColumnDefinitions[i].Width.Value;

        var y = new double[11]; // Header, column titles, seven entries, signatures.
        for (var i = 0; i < y.Length - 1; i++)
            y[i + 1] = y[i] + Sheet.RowDefinitions[i].Height.Value;

        const double halfGap = DoubleFormRules.HalfGap;
        var rules = new DoubleFormRules();
        rules.Outline(new Rect(0, 0, x[^1], y[^1]));
        for (var i = 1; i < y.Length - 1; i++)
            rules.Horizontal(y[i], -halfGap, x[^1] + halfGap);

        foreach (var column in new[] { 1, 6 })
            rules.Vertical(x[column], y[0] + halfGap, y[1] - halfGap);
        foreach (var column in new[] { 2, 3, 4, 7 })
            rules.Vertical(x[column], y[1] + halfGap, y[9] - halfGap);
        foreach (var column in new[] { 2, 5 })
            rules.Vertical(x[column], y[9] + halfGap, y[10] - halfGap);

        rules.DrawOn(FormRules, rules.EdgeInset);
    }

    /// <summary>One bordered cell of the table, written on like the paper form.</summary>
    private TextBox AddCell(int row, int column, int span, VoucherField field)
    {
        var text = new TextBox { Style = (Style)FindResource("EditableCell") };
        if (field != VoucherField.Number)
        {
            var label = field switch
            {
                VoucherField.ProductCode => "شرح",
                VoucherField.Quantity => "مقدار",
                VoucherField.Unit => "واحد",
                _ => "Lab.No",
            };
            AutomationProperties.SetName(text, $"{label} ردیف {PersianDigits.ToPersian((row + 1).ToString())}");
        }
        PrepareHeaderCell(text, field, row);

        var cell = new Border
        {
            Style = (Style)FindResource("Cell"),
            Child = text,
        };

        Grid.SetRow(cell, row);
        Grid.SetColumn(cell, column);
        Grid.SetColumnSpan(cell, span);
        DataRows.Children.Add(cell);

        return text;
    }

    /// <summary>
    /// Hangs an entry's handling on a cell: it is taken up when the caret
    /// leaves or Enter is pressed, and Escape puts back what was there.
    /// </summary>
    private void PrepareHeaderCell(TextBox box, VoucherField field, int row)
    {
        box.LostKeyboardFocus += (_, _) => Commit(box, field, row);

        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                Commit(box, field, row);
                // Hands the caret back to the sheet, which re-renders the cell.
                Keyboard.ClearFocus();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                box.Text = box.Tag as string ?? string.Empty;
                Keyboard.ClearFocus();
                e.Handled = true;
            }
        };
    }

    private void Commit(TextBox box, VoucherField field, int row)
    {
        if (box.IsReadOnly) return;

        // Nothing to take up when the cell says what it already said.
        if (box.Text == box.Tag as string) return;

        CellEdited?.Invoke(this, new VoucherEditEventArgs { Field = field, Row = row, Text = box.Text.Trim() });
    }

    /// <summary>Draws one voucher of the report onto the sheet.</summary>
    public void Apply(DeliveryVoucherSpec spec, IReadOnlyDictionary<int, DeliveryVoucherRow>? supplement = null)
    {
        var supplementMode = supplement is not null;
        foreach (UIElement child in Sheet.Children)
            if (child != DataRows) child.Opacity = supplementMode ? PreviewRowOpacity : 1;

        Write(NumberText, spec.Number is int number ? PersianDigits.ToPersian(number.ToString()) : string.Empty, supplementMode);
        Write(DateText, PersianDate.Format(spec.ReportDate), supplementMode);

        for (var row = 0; row < DeliveryVoucherSpec.RowsPerVoucher; row++)
        {
            var addition = supplement?.GetValueOrDefault(row);
            var line = addition ?? (row < spec.Rows.Count ? spec.Rows[row] : null);
            var readOnly = supplementMode ? addition is null : row >= spec.EditableRows;
            var faint = supplementMode ? addition is null : line is { IsSuggested: true } or { IsPending: true };

            Write(_labNo[row], Figure(line?.LabNo), readOnly || spec.Category == ProductCategory.Metabisulfite, faint);
            Write(_unit[row], line?.Unit ?? string.Empty, readOnly, faint);
            Write(_quantity[row], Figure(line?.Quantity), readOnly, faint);
            var persianProduct = line?.ProductCode.Any(character => character is >= '\u0600' and <= '\u06FF') == true;
            _productCode[row].FontFamily = persianProduct ? (FontFamily)FindResource("FormFont") : CodeFont;
            _productCode[row].FontSize = persianProduct ? 20 : 26;
            _productCode[row].FlowDirection = persianProduct ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            _productCode[row].TextAlignment = persianProduct ? TextAlignment.Right : TextAlignment.Left;
            _productCode[row].Padding = persianProduct ? new Thickness(4, 0, 4, 0) : new Thickness(4, 0, 0, 0);
            Write(_productCode[row], line?.ProductCode ?? string.Empty, readOnly, faint);

            _rowNumber[row].Opacity = supplementMode ? PreviewRowOpacity : 1;
            _supplementRowFill[row].Visibility = Show(addition is not null);
        }

        LabOfficerSignature.Visibility = Show(spec.LabOfficerSignature);
        WarehouseReceiverSignature.Visibility = Show(spec.WarehouseReceiverSignature);
        ProductionDelivererSignature.Visibility = Show(spec.ProductionDelivererSignature);
    }

    /// <summary>Leaves only the added values after the full voucher has been fitted to paper.</summary>
    internal void KeepOnlySupplementInk(IReadOnlyDictionary<int, DeliveryVoucherRow> supplement)
    {
        Background = null;
        foreach (var child in Sheet.Children.Cast<UIElement>().Where(child => child != DataRows).ToArray())
            Sheet.Children.Remove(child);
        foreach (var child in DataRows.Children.Cast<UIElement>().ToArray())
            if (child is not Border { Child: TextBox } || !supplement.ContainsKey(Grid.GetRow(child)) || Grid.GetColumn(child) == 7)
                DataRows.Children.Remove(child);
    }

    /// <summary>
    /// Puts a value in a cell. The cell being typed in is left alone — a
    /// refresh runs on every keystroke elsewhere on the form, and it must not
    /// reach in and rewrite what someone is in the middle of writing.
    /// </summary>
    private static void Write(TextBox box, string text, bool readOnly, bool faint = false)
    {
        box.IsReadOnly = readOnly;
        box.Opacity = faint ? PreviewRowOpacity : 1;

        // What the sheet last said, for Escape to go back to and for telling a
        // real change from a cell that was only visited.
        box.Tag = text;

        if (!box.IsKeyboardFocused) box.Text = text;
    }

    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>A figure as the form prints it, or nothing where there is none yet.</summary>
    private static string Figure(int? value) =>
        value is > 0 ? PersianDigits.ToPersian(value.Value.ToString()) : string.Empty;

    /// <summary>Returns null when the artwork has not been added to Assets/ yet.</summary>
    private static BitmapImage? TryLoadAsset(string fileName)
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
}
