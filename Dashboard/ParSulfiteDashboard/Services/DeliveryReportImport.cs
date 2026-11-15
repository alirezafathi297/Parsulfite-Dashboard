using System;
using System.Linq;
using ParSulfiteDashboard.Models;

namespace ParSulfiteDashboard.Services;

/// <summary>Copies a saved voucher into a new, unfiled report.</summary>
public static class DeliveryReportImport
{
    public static DeliveryReport CreateDraft(DeliveryReport saved, AppDataStore store, bool useToday, DateTime today)
    {
        if (saved.Lines.Count is < 1 or > DeliveryReport.MaxLines)
            throw new InvalidOperationException("برای ورود به فرم، گزارش باید بین یک تا هفت ردیف داشته باشد.");

        var category = ProductCatalog.Current(saved.Category);
        var date = useToday ? today.Date : saved.ReportDate.Date;
        var labNo = useToday ? store.GetNextLabNo(category) : (int?)null;
        return new DeliveryReport
        {
            Category = category,
            ReportDate = date,
            Number = useToday ? store.GetDailyReportNumber(today) : saved.Number,
            LabOfficerSignature = saved.LabOfficerSignature,
            WarehouseReceiverSignature = saved.WarehouseReceiverSignature,
            ProductionDelivererSignature = saved.ProductionDelivererSignature,
            Lines = saved.Lines.Select(line => new ReportLine
            {
                Category = category,
                ProductCode = line.ProductCode,
                Quantity = line.Quantity,
                Unit = line.Unit,
                LabNo = labNo ?? line.LabNo,
            }).ToList(),
        };
    }
}
