using System.Printing;
using System.Windows;
using System.Windows.Controls;

namespace ParSulfiteDashboard.Services;

internal static class RequestFormPrinting
{
    public static void Print(Func<FrameworkElement> createSheet, string jobName)
    {
        var dialog = new PrintDialog();
        try
        {
            var initial = (dialog.PrintQueue?.UserPrintTicket ?? dialog.PrintQueue?.DefaultPrintTicket ?? new PrintTicket()).Clone();
            initial.PageMediaSize = new PageMediaSize(PageMediaSizeName.ISOA5);
            initial.PageOrientation = PageOrientation.Landscape;
            dialog.PrintTicket = initial;
        }
        catch (Exception)
        {
            // The user can select media supported by the driver in the dialog.
        }

        if (dialog.ShowDialog() != true) return;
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
        var printable = area is null ? new Rect(paper) : new Rect(area.OriginWidth, area.OriginHeight, area.ExtentWidth, area.ExtentHeight);
        var document = DeliveryVoucherPrintLayout.CreateDocument(createSheet(), paper, printable);
        dialog.PrintDocument(document.DocumentPaginator, jobName);
    }
}
