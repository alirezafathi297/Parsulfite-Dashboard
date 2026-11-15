using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using ParSulfiteDashboard.Controls;
using ParSulfiteDashboard.Models;

namespace ParSulfiteDashboard.Services;

internal static class DetergentRecipeOutput
{
    internal static IEnumerable<DetergentRecipeSheet> Group(IReadOnlyList<DetergentRecipe> recipes)
    {
        foreach (var group in recipes.Chunk(3))
        {
            var labelColumn = group.Length * 2;
            var labelSheet = group[^1].Preview;
            var widths = group.SelectMany(recipe => recipe.Preview.Widths.Take(2)).Append(labelSheet.Widths[2]);
            var cells = group.SelectMany((recipe, index) => recipe.Preview.Cells
                .Where(cell => cell.Column < 2)
                .Select(cell => cell with { Column = cell.Column + index * 2 }));
            var labels = labelSheet.Cells.Where(cell => cell.Column == 2).Select(cell => cell with { Column = labelColumn });
            yield return new(widths.ToArray(), cells.Concat(labels).ToArray());
        }
    }

    public static bool Print(DetergentRecipeCatalog catalog, IReadOnlyList<DetergentRecipe> recipes, bool showHiddenRows)
    {
        var dialog = new PrintDialog();
        var initial = dialog.PrintTicket.Clone();
        initial.PageOrientation = recipes.Count > 1 ? PageOrientation.Landscape : PageOrientation.Portrait;
        dialog.PrintTicket = initial;
        if (dialog.ShowDialog() != true) return false;

        var ticket = dialog.PrintTicket.Clone();
        ticket.PageScalingFactor = 100;
        var queue = dialog.PrintQueue;
        if (queue is not null)
            ticket = queue.MergeAndValidatePrintTicket(queue.DefaultPrintTicket ?? new PrintTicket(), ticket).ValidatedPrintTicket;
        dialog.PrintTicket = ticket;
        var capabilities = queue?.GetPrintCapabilities(ticket);
        var paper = DeliveryVoucherPrintLayout.ResolvePaperSize(ticket, capabilities,
            new Size(dialog.PrintableAreaWidth, dialog.PrintableAreaHeight));
        var area = capabilities?.PageImageableArea;
        var printable = area is null ? new Rect(0, 0, dialog.PrintableAreaWidth, dialog.PrintableAreaHeight)
            : new Rect(area.OriginWidth, area.OriginHeight, area.ExtentWidth, area.ExtentHeight);

        var document = CreateDocument(catalog, recipes, showHiddenRows, paper, printable);
        dialog.PrintDocument(document.DocumentPaginator, "فرمول‌های انتخاب‌شده شوینده");
        return true;
    }

    public static FixedDocument CreateDocument(DetergentRecipeCatalog catalog, IReadOnlyList<DetergentRecipe> recipes,
        bool showHiddenRows, Size paper, Rect printable)
    {
        if (!double.IsFinite(paper.Width) || !double.IsFinite(paper.Height) ||
            paper.Width <= 0 || paper.Height <= 0)
            throw new ArgumentException("اندازه کاغذ چاپگر معتبر نیست.");

        const double margin = 12;
        printable.Intersect(new Rect(paper));
        if (printable.IsEmpty || printable.Width <= 2 * margin || printable.Height <= 2 * margin)
            throw new ArgumentException("فضای قابل چاپ کاغذ کافی نیست.");
        printable.Inflate(-margin, -margin);

        var document = new FixedDocument();
        document.DocumentPaginator.PageSize = paper;
        foreach (var group in Group(recipes))
        {
            var sheet = DetergentRecipePreview.Create(catalog, group, showHiddenRows);
            var scale = Math.Min(1, Math.Min(printable.Width / sheet.Width, printable.Height / sheet.Height));
            sheet.RenderTransform = new ScaleTransform(scale, scale);
            Canvas.SetLeft(sheet, printable.Left + (printable.Width - sheet.Width * scale) / 2);
            Canvas.SetTop(sheet, printable.Top);

            var layout = new Canvas { Width = paper.Width, Height = paper.Height, Background = Brushes.White };
            layout.Children.Add(sheet);
            layout.Measure(paper);
            layout.Arrange(new Rect(paper));
            layout.UpdateLayout();

            var page = new FixedPage { Width = paper.Width, Height = paper.Height, FlowDirection = FlowDirection.LeftToRight };
            page.Children.Add(new FontIndependentPrintPage(layout));
            document.Pages.Add(new PageContent { Child = page });
        }
        return document;
    }
}
