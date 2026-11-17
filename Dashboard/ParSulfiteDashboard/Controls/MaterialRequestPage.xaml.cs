using System.Windows;
using System.Windows.Controls;
using ParSulfiteDashboard.Models;
using ParSulfiteDashboard.Utils;

namespace ParSulfiteDashboard.Controls;

public partial class MaterialRequestPage : UserControl
{
    private const double PrintStrokeWidth = DoubleFormRules.DefaultStrokeWidth + 0.5;
    private readonly double _strokeWidth;

    private sealed record PreviewRow(string Order, string MaterialCode, string MaterialName, string Specification,
        string WeightText, string QuantityText, string Packaging, string LabNo);

    public MaterialRequestPage() : this(new MaterialRequest(), DoubleFormRules.DefaultStrokeWidth) { }

    public static MaterialRequestPage CreateForPrint(MaterialRequest request) => new(request, PrintStrokeWidth);

    private MaterialRequestPage(MaterialRequest request, double strokeWidth)
    {
        _strokeWidth = strokeWidth;
        InitializeComponent();
        Apply(request);
    }

    private void RequestFrame_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var rules = new DoubleFormRules(_strokeWidth);
        var inset = rules.EdgeInset;
        const double halfGap = DoubleFormRules.HalfGap;
        var frame = new Rect(inset, inset, e.NewSize.Width - 2 * inset, e.NewSize.Height - 2 * inset);
        var left = frame.Left - halfGap;
        var right = frame.Right + halfGap;
        var headerBottom = RequestHeader.TranslatePoint(new Point(0, RequestHeader.ActualHeight), RequestFrame).Y;
        var logoWidth = RequestHeaderColumns.ColumnDefinitions[0].ActualWidth;
        var logoRight = RequestHeaderColumns.TranslatePoint(new Point(logoWidth, 0), RequestFrame).X;
        var table = RequestColumnHeadings.TranslatePoint(new Point(), RequestFrame);
        var rowsTop = RequestRows.TranslatePoint(new Point(), RequestFrame).Y;
        var rowHeight = RequestRows.ActualHeight / MaterialRequest.MaxLines;
        var tableBottom = rowsTop + RequestRows.ActualHeight;

        rules.Outline(frame);
        rules.Horizontal(headerBottom, left, right);
        rules.Vertical(logoRight, frame.Top + halfGap, headerBottom - halfGap);

        rules.Horizontal(table.Y, left, right);
        for (var row = 0; row <= MaterialRequest.MaxLines; row++)
            rules.Horizontal(rowsTop + row * rowHeight, left, right);

        var x = table.X;
        foreach (var column in RequestColumnHeadings.ColumnDefinitions.SkipLast(1))
        {
            x += column.ActualWidth;
            rules.Vertical(x, table.Y + halfGap, tableBottom - halfGap);
        }

        rules.DrawOn(FormRules);
    }

    public void Apply(MaterialRequest request)
    {
        RequestNumberText.Text = PersianDigits.ToPersian(PersianDigits.ToLatin(request.Number));
        RequestDateText.Text = PersianDigits.ToPersian(PersianDigits.ToLatin(request.DateText));
        var date = request.RequiredDateText.Length > 0 ? PersianDigits.ToPersian(request.RequiredDateText) : ".......................";
        var time = request.RequiredTimeText.Length > 0 ? PersianDigits.ToPersian(request.RequiredTimeText) : "....................";
        RequestInstructionText.Text = $"احتراما خواهشمند است دستور فرمائید نسبت به تحویل مواد اولیه زیر به واحد تولید {ProductCatalog.DisplayName(request.Category)} تا تاریخ \u202A{date}\u202C و ساعت \u202A{time}\u202C اقدام نمایند.";
        ProductionSupervisorName.Text = request.ProductionSupervisor;
        ApprovedByName.Text = request.ApprovedBy;
        LabOfficerName.Text = request.LabOfficer;
        WarehouseSupervisorName.Text = request.WarehouseSupervisor;
        ReceivedByName.Text = request.ReceivedBy;
        DeliveredByName.Text = request.DeliveredBy;
        RequestRows.ItemsSource = Enumerable.Range(0, MaterialRequest.MaxLines).Select(index =>
        {
            var line = request.Lines.ElementAtOrDefault(index);
            return new PreviewRow(PersianDigits.ToPersian((index + 1).ToString()),
                line?.MaterialCode ?? string.Empty, line?.MaterialName ?? string.Empty,
                line?.Specification ?? string.Empty, line?.WeightText ?? string.Empty,
                line?.QuantityText ?? string.Empty, line?.Packaging ?? string.Empty,
                PersianDigits.ToPersian(line?.LabNo ?? string.Empty));
        }).ToArray();
    }
}
