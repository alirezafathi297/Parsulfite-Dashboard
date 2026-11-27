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
        Rows = VoucherRows(report),
        LabOfficerSignature = report.LabOfficerSignature,
        WarehouseReceiverSignature = report.WarehouseReceiverSignature,
        ProductionDelivererSignature = report.ProductionDelivererSignature,
    };

    private static IReadOnlyList<DeliveryVoucherRow> VoucherRows(DeliveryReport report)
    {
        var rows = new List<DeliveryVoucherRow>();
        foreach (var (index, line) in report.PositionedLines())
        {
            while (rows.Count <= index) rows.Add(new DeliveryVoucherRow());
            rows[index] = new DeliveryVoucherRow
            {
                LabNo = line.LabNo,
                ProductCode = line.ProductCode,
                Quantity = line.Quantity,
                Unit = line.Unit,
            };
        }
        return rows;
    }

    public static FixedDocument CreateDocument(DeliveryReport report, Size paperSize, Rect printableArea)
    {
        var voucher = new DeliveryVoucherPage();
        voucher.Apply(VoucherSpec(report));
        return DeliveryVoucherPrintLayout.CreateDocument(voucher, paperSize, printableArea);
    }

    public static FixedDocument CreateSupplementDocument(DeliveryVoucherSpec guide, IReadOnlyDictionary<int, DeliveryVoucherRow> supplement,
        Size paperSize, Rect printableArea)
    {
        var voucher = new DeliveryVoucherPage();
        voucher.Apply(guide, supplement);
        var layout = DeliveryVoucherPrintLayout.CreatePage(voucher, paperSize, printableArea);
        voucher.KeepOnlySupplementInk(supplement);
        layout.UpdateLayout();
        return DeliveryVoucherPrintLayout.CreateDocument(layout);
    }

    /// <returns>False when the operator cancels the print dialog.</returns>
    public static bool Print(DeliveryReport report) =>
        Print($"گزارش تحویل {ProductCatalog.DisplayName(report.Category)} {PersianDate.Format(report.ReportDate)}",
            (paper, area) => CreateDocument(report, paper, area));

    public static bool PrintSupplement(DeliveryVoucherSpec guide, IReadOnlyDictionary<int, DeliveryVoucherRow> supplement) =>
        Print($"ردیف‌های تکمیلی تحویل {PersianDate.Format(guide.ReportDate)}",
            (paper, area) => CreateSupplementDocument(guide, supplement, paper, area));

    private static bool Print(string jobName, Func<Size, Rect, FixedDocument> createDocument)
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
        var document = createDocument(paperSize, printableArea);
        dialog.PrintDocument(document.DocumentPaginator, jobName);
        return true;
    }
}
