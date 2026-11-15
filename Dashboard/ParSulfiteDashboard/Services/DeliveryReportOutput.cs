using System;
using System.Linq;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using ParSulfiteDashboard.Controls;
using ParSulfiteDashboard.Models;
using ParSulfiteDashboard.Utils;

namespace ParSulfiteDashboard.Services;

/// <summary>The same clean voucher and printer fitting for new and saved reports.</summary>
public static class DeliveryReportOutput
{
    public static DeliveryVoucherSpec VoucherSpec(DeliveryReport report) => new()
    {
        EditableRows = 0,
        ReportDate = report.ReportDate,
        Number = report.Number,
        Category = report.Category,
        Rows = report.Lines.Select(line => new DeliveryVoucherRow
        {
            LabNo = line.LabNo,
            ProductCode = line.ProductCode,
            Quantity = line.Quantity,
            Unit = line.Unit,
        }).ToList(),
        LabOfficerSignature = report.LabOfficerSignature,
        WarehouseReceiverSignature = report.WarehouseReceiverSignature,
        ProductionDelivererSignature = report.ProductionDelivererSignature,
    };

    public static FixedDocument CreateDocument(DeliveryReport report, Size paperSize, Rect printableArea)
    {
        var voucher = new DeliveryVoucherPage();
        voucher.Apply(VoucherSpec(report));
        return DeliveryVoucherPrintLayout.CreateDocument(voucher, paperSize, printableArea);
    }

    /// <returns>False when the operator cancels the print dialog.</returns>
    public static bool Print(DeliveryReport report)
    {
        var dialog = new PrintDialog();
        try
        {
            // Start from the printer's own tray/quality settings.
            var initial = (dialog.PrintQueue?.UserPrintTicket ?? dialog.PrintQueue?.DefaultPrintTicket ?? new PrintTicket()).Clone();
            initial.PageMediaSize = new PageMediaSize(PageMediaSizeName.ISOA5);
            initial.PageOrientation = PageOrientation.Landscape;
            dialog.PrintTicket = initial;
        }
        catch (Exception)
        {
            // Drivers that reject A5 still use the final dialog's paper size.
        }

        if (dialog.ShowDialog() != true) return false;

        var ticket = dialog.PrintTicket.Clone();
        ticket.PageScalingFactor = 100;
        var queue = dialog.PrintQueue;
        if (queue is not null)
            ticket = queue.MergeAndValidatePrintTicket(queue.DefaultPrintTicket ?? new PrintTicket(), ticket).ValidatedPrintTicket;
        dialog.PrintTicket = ticket;

        var capabilities = queue?.GetPrintCapabilities(ticket);
        var paperSize = DeliveryVoucherPrintLayout.ResolvePaperSize(ticket, capabilities,
            new Size(dialog.PrintableAreaWidth, dialog.PrintableAreaHeight));
        var area = capabilities?.PageImageableArea;
        var printableArea = area is null ? new Rect(paperSize)
            : new Rect(area.OriginWidth, area.OriginHeight, area.ExtentWidth, area.ExtentHeight);
        var document = CreateDocument(report, paperSize, printableArea);
        dialog.PrintDocument(document.DocumentPaginator,
            $"گزارش تحویل {ProductCatalog.DisplayName(report.Category)} {PersianDate.Format(report.ReportDate)}");
        return true;
    }
}
