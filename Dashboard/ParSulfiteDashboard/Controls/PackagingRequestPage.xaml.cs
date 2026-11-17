using System.Windows;
using System.Windows.Controls;
using ParSulfiteDashboard.Models;
using ParSulfiteDashboard.Utils;

namespace ParSulfiteDashboard.Controls;

public partial class PackagingRequestPage : UserControl
{
    private readonly double _strokeWidth;

    public PackagingRequestPage() : this(DoubleFormRules.DefaultStrokeWidth) { }

    private PackagingRequestPage(double strokeWidth)
    {
        _strokeWidth = strokeWidth;
        InitializeComponent();
    }

    internal static PackagingRequestPage CreateForPrint(PackagingRequestHeader header, IEnumerable<PackagingRequestLine> lines)
    {
        var page = new PackagingRequestPage(DoubleFormRules.DefaultStrokeWidth + 0.5);
        page.SetHeader(header);
        page.SetLines(lines);
        return page;
    }

    internal void SetLines(IEnumerable<PackagingRequestLine> lines) => RequestRows.ItemsSource = lines;

    internal void SetHeader(PackagingRequestHeader header)
    {
        DateText.Text = PersianDate.Format(header.Date);
        NumberText.Text = PersianDigits.ToPersian(header.Number);
        ProductionSupervisorImage.Source = header.ProductionSupervisor;
        ApprovedByImage.Source = header.ApprovedBy;
        DeliveredByImage.Source = header.DeliveredBy;
        ReceivedByImage.Source = header.ReceivedBy;
        WarehouseSupervisorImage.Source = header.WarehouseSupervisor;
    }

    private void FormFrame_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var rules = new DoubleFormRules(_strokeWidth);
        var inset = rules.EdgeInset;
        const double halfGap = DoubleFormRules.HalfGap;
        var frame = new Rect(inset, inset, e.NewSize.Width - 2 * inset, e.NewSize.Height - 2 * inset);
        var left = frame.Left - halfGap;
        var right = frame.Right + halfGap;
        var table = ColumnHeadings.TranslatePoint(new Point(), FormFrame);
        var rowsTop = RequestRows.TranslatePoint(new Point(), FormFrame).Y;
        var rowHeight = RequestRows.ActualHeight / PackagingRequestLine.SlotCount;
        var tableBottom = rowsTop + RequestRows.ActualHeight;
        var headerBottom = FormHeader.ActualHeight;

        rules.Outline(frame);
        rules.Horizontal(headerBottom, left, right);
        rules.Vertical(FormHeader.ColumnDefinitions[0].ActualWidth, frame.Top + halfGap, headerBottom - halfGap);
        rules.Horizontal(table.Y, left, right);
        for (var row = 0; row <= PackagingRequestLine.SlotCount; row++)
            rules.Horizontal(rowsTop + row * rowHeight, left, right);

        var x = table.X;
        foreach (var column in ColumnHeadings.ColumnDefinitions.SkipLast(1))
        {
            x += column.ActualWidth;
            rules.Vertical(x, table.Y + halfGap, tableBottom - halfGap);
        }

        rules.DrawOn(FormRules);
    }
}
