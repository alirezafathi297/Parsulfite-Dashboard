using System;
using System.Globalization;
using System.Linq;
using ParSulfiteDashboard.Utils;

namespace ParSulfiteDashboard.Models;

/// <summary>A saved voucher's display and searchable fields.</summary>
public sealed class DeliveryHistoryItem
{
    public DeliveryReport Report { get; }
    public string Title => Report.Number is { } number ? $"گزارش شماره {Persian(number)}" : "گزارش بدون شماره";
    public string DateText => PersianDate.Format(Report.ReportDate);
    public string CategoryText => ProductCatalog.DisplayName(Report.Category);
    public string CodeSummary => string.Join("  ·  ", Report.Lines.Select(line => line.ProductCode).Distinct());
    public string DetailText
    {
        get
        {
            var labs = Report.Lines.Where(line => line.LabNo > 0).Select(line => Persian(line.LabNo)).Distinct().ToArray();
            return $"{Persian(Report.Lines.Count)} ردیف" + (labs.Length == 0 ? string.Empty : $"  ·  Lab.No {string.Join("، ", labs)}");
        }
    }
    public string SubmittedText => Report.SubmittedAt == default ? "زمان ثبت در دسترس نیست"
        : $"ثبت در {PersianDate.Format(Report.SubmittedAt)}، ساعت {PersianDigits.ToPersian(Report.SubmittedAt.ToString("HH:mm"))}";

    private readonly string _searchText;

    public DeliveryHistoryItem(DeliveryReport report)
    {
        Report = report;
        _searchText = Normalize($"{Title} {DateText} {CategoryText} {CodeSummary} {DetailText} " +
            string.Join(" ", report.Lines.Select(line => $"{line.Unit} {line.Quantity}")));
    }

    public bool Matches(string query) => Normalize(query)
        .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
        .All(term => _searchText.Contains(term, StringComparison.OrdinalIgnoreCase));

    private static string Persian(int number) => PersianDigits.ToPersian(number.ToString(CultureInfo.InvariantCulture));

    private static string Normalize(string text) => PersianDigits.ToLatin(text)
        .Replace('ي', 'ی').Replace('ك', 'ک').Replace('-', '/');
}
