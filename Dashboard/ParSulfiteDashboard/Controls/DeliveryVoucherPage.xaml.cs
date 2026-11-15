using System;
using System.Windows;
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
    /// <summary>
    /// The line still on the form, tinted so it reads as the one about to be
    /// added. Screen only — the workbook gets an ordinary row.
    /// </summary>
    private static readonly Brush PendingFill = new SolidColorBrush(Color.FromRgb(0xEF, 0xF6, 0xFF));

    /// <summary>The product code prints large in a Latin serif, as on the paper form.</summary>
    private static readonly FontFamily CodeFont = new("Cambria");

    /// <summary>
    /// How solid a line carried over from the last report is drawn. Faint, so
    /// it reads as something offered rather than something entered — and as
    /// one wash over the whole row, which a paler ink would not be: the
    /// quantity and the code are set bold and large, and would still read as
    /// full strength beside the lighter cells.
    /// </summary>
    private const double SuggestedOpacity = 0.4;

    private readonly TextBox[] _labNo = new TextBox[DeliveryVoucherSpec.RowsPerVoucher];
    private readonly TextBox[] _unit = new TextBox[DeliveryVoucherSpec.RowsPerVoucher];
    private readonly TextBox[] _quantity = new TextBox[DeliveryVoucherSpec.RowsPerVoucher];
    private readonly TextBox[] _productCode = new TextBox[DeliveryVoucherSpec.RowsPerVoucher];
    private readonly Border[] _rowFill = new Border[DeliveryVoucherSpec.RowsPerVoucher];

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

            // Behind the cells, so the rules stay visible over a tinted line.
            var fill = new Border();
            Grid.SetRow(fill, row);
            Grid.SetColumnSpan(fill, Sheet.ColumnDefinitions.Count);
            DataRows.Children.Add(fill);
            _rowFill[row] = fill;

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

        const double halfGap = 1.2;
        // Compensate for stroke-width changes at the outside edges so the
        // printed form retains the original 0.8-DIP rules' exact outer size.
        var outerInset = (FormRules.StrokeThickness - 0.8) / 2;
        var rules = new StreamGeometry();
        using (var drawing = rules.Open())
        {
            void Line(double x1, double y1, double x2, double y2)
            {
                drawing.BeginFigure(new Point(x1, y1), isFilled: false, isClosed: false);
                drawing.LineTo(new Point(x2, y2), isStroked: true, isSmoothJoin: false);
            }

            void Vertical(int column, double top, double bottom)
            {
                var inset = column == 0 ? outerInset : column == x.Length - 1 ? -outerInset : 0;
                Line(x[column] - halfGap + inset, top, x[column] - halfGap + inset, bottom);
                Line(x[column] + halfGap + inset, top, x[column] + halfGap + inset, bottom);
            }

            foreach (var edge in y)
            {
                var inset = edge == 0 ? outerInset : edge == y[^1] ? -outerInset : 0;
                Line(-halfGap + outerInset, edge - halfGap + inset, x[^1] + halfGap - outerInset, edge - halfGap + inset);
                Line(-halfGap + outerInset, edge + halfGap + inset, x[^1] + halfGap - outerInset, edge + halfGap + inset);
            }

            Vertical(0, -halfGap, y[^1] + halfGap);
            Vertical(x.Length - 1, -halfGap, y[^1] + halfGap);
            foreach (var column in new[] { 1, 6 })
                Vertical(column, y[0] + halfGap, y[1] - halfGap);
            foreach (var column in new[] { 2, 3, 4, 7 })
                Vertical(column, y[1] + halfGap, y[9] - halfGap);
            foreach (var column in new[] { 2, 5 })
                Vertical(column, y[9] + halfGap, y[10] - halfGap);
        }

        // Keep the path's own bounds positive so WPF does not clip the outer
        // stroke. The canvas places it back around the cell-edge centerlines.
        rules.Transform = new TranslateTransform(1.6, 1.6);
        rules.Freeze();
        FormRules.Data = rules;
    }

    /// <summary>One bordered cell of the table, written on like the paper form.</summary>
    private TextBox AddCell(int row, int column, int span, VoucherField field)
    {
        var text = new TextBox { Style = (Style)FindResource("EditableCell") };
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
    public void Apply(DeliveryVoucherSpec spec)
    {
        Write(NumberText, spec.Number is int number ? PersianDigits.ToPersian(number.ToString()) : string.Empty, false);
        Write(DateText, PersianDate.Format(spec.ReportDate), false);

        for (var row = 0; row < DeliveryVoucherSpec.RowsPerVoucher; row++)
        {
            var line = row < spec.Rows.Count ? spec.Rows[row] : null;

            // Lines on the page, and the first empty one under them, are
            // written on straight here.
            var readOnly = row >= spec.EditableRows;

            // The paper form reads its figures in Persian digits; only the
            // product code stays Latin. A line still missing one of them shows
            // that cell empty rather than a nought.
            var suggested = line is { IsSuggested: true };

            Write(_labNo[row], Figure(line?.LabNo), readOnly || spec.Category == ProductCategory.Metabisulfite, suggested);
            Write(_unit[row], line?.Unit ?? string.Empty, readOnly, suggested);
            Write(_quantity[row], Figure(line?.Quantity), readOnly, suggested);
            var persianProduct = line?.ProductCode.Any(character => character is >= '\u0600' and <= '\u06FF') == true;
            _productCode[row].FontFamily = persianProduct ? (FontFamily)FindResource("FormFont") : CodeFont;
            _productCode[row].FontSize = persianProduct ? 20 : 26;
            _productCode[row].FlowDirection = persianProduct ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            _productCode[row].TextAlignment = persianProduct ? TextAlignment.Right : TextAlignment.Left;
            _productCode[row].Padding = persianProduct ? new Thickness(4, 0, 4, 0) : new Thickness(4, 0, 0, 0);
            Write(_productCode[row], line?.ProductCode ?? string.Empty, readOnly, suggested);

            _rowFill[row].Background = line is { IsPending: true } ? PendingFill : null;
        }

        LabOfficerSignature.Visibility = Show(spec.LabOfficerSignature);
        WarehouseReceiverSignature.Visibility = Show(spec.WarehouseReceiverSignature);
        ProductionDelivererSignature.Visibility = Show(spec.ProductionDelivererSignature);
    }

    /// <summary>
    /// Puts a value in a cell. The cell being typed in is left alone — a
    /// refresh runs on every keystroke elsewhere on the form, and it must not
    /// reach in and rewrite what someone is in the middle of writing.
    /// </summary>
    private static void Write(TextBox box, string text, bool readOnly, bool suggested = false)
    {
        box.IsReadOnly = readOnly;
        box.Opacity = suggested ? SuggestedOpacity : 1;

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
