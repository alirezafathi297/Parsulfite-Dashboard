using System.Globalization;
using ParSulfiteDashboard.Utils;

namespace ParSulfiteDashboard.Models;

/// <summary>A raw-material request draft, independent of delivery reports and their numbering.</summary>
public sealed class MaterialRequest
{
    public const int MaxLines = 5;

    public ProductCategory Category { get; set; }
    public string Number { get; set; } = string.Empty;
    public string DateText { get; set; } = PersianDate.Format(DateTime.Today);
    public string RequiredDateText { get; set; } = string.Empty;
    public string RequiredTimeText { get; set; } = string.Empty;
    public string ProductionSupervisor { get; set; } = string.Empty;
    public string ApprovedBy { get; set; } = string.Empty;
    public string DeliveredBy { get; set; } = string.Empty;
    public string ReceivedBy { get; set; } = string.Empty;
    public string WarehouseSupervisor { get; set; } = string.Empty;
    public string LabOfficer { get; set; } = string.Empty;
    public List<MaterialRequestLine> Lines { get; set; } = new();
}

public sealed record MaterialRequestLine
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string MaterialName { get; init; } = string.Empty;
    public string MaterialCode { get; init; } = string.Empty;
    public string Specification { get; init; } = string.Empty;
    public decimal WeightKg { get; init; }
    public decimal Quantity { get; init; }
    public string Packaging { get; init; } = "فله ای";
    public string LabNo { get; init; } = string.Empty;

    public string QuantityText => Figure(Quantity);
    public string WeightText => Figure(WeightKg);
    public string Detail => $"{WeightText} کیلوگرم · {Packaging}"
        + (Quantity > 0 ? $" · تعداد {QuantityText}" : string.Empty)
        + (MaterialCode.Length > 0 ? $" · {MaterialCode}" : string.Empty);

    private static string Figure(decimal value) => value > 0
        ? PersianDigits.ToPersian(value.ToString("0.############################", CultureInfo.InvariantCulture))
        : string.Empty;
}
