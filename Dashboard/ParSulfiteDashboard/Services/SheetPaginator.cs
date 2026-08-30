using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace ParSulfiteDashboard.Services;

/// <summary>
/// Feeds a run of laid-out sheets to the printer, one sheet per page. Each is
/// centred on the paper and scaled down only if the paper is smaller than the
/// sheet — a tag sheet that silently grew to fill A4 would print tags of the
/// wrong physical size.
/// </summary>
public sealed class SheetPaginator : DocumentPaginator
{
    private readonly IReadOnlyList<FrameworkElement> _sheets;
    private Size _pageSize;

    public SheetPaginator(IReadOnlyList<FrameworkElement> sheets, Size pageSize)
    {
        _sheets = sheets;
        _pageSize = pageSize;
    }

    public override bool IsPageCountValid => true;

    public override int PageCount => _sheets.Count;

    public override Size PageSize
    {
        get => _pageSize;
        set => _pageSize = value;
    }

    public override IDocumentPaginatorSource Source => null!;

    public override DocumentPage GetPage(int pageNumber)
    {
        var sheet = _sheets[pageNumber];

        // Spoolers are free to ask for the same page twice; a sheet still parented
        // from the previous call would throw on being added again.
        if (sheet.Parent is Viewbox previousHost) previousHost.Child = null;

        var host = new Grid
        {
            Width = _pageSize.Width,
            Height = _pageSize.Height,
            Background = Brushes.White,
        };

        host.Children.Add(new Viewbox
        {
            Child = sheet,
            Stretch = Stretch.Uniform,
            StretchDirection = StretchDirection.DownOnly,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        });

        host.Measure(_pageSize);
        host.Arrange(new Rect(new Point(), _pageSize));
        host.UpdateLayout();

        return new DocumentPage(host);
    }
}
