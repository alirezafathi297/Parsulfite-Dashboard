using System.Linq;
using System.Windows;
using ParSulfiteDashboard.Models;
using ParSulfiteDashboard.Utils;

namespace ParSulfiteDashboard.Views;

public partial class DeliveryReportImportDialog : Window
{
    private readonly DeliveryReport _original;
    private readonly DeliveryReport _today;
    public DeliveryReport? Draft { get; private set; }
    public DeliveryReport SelectedDraft => TodayMetadataOption.IsChecked == true ? _today : _original;

    public DeliveryReportImportDialog(DeliveryReport original, DeliveryReport today, bool replacesRows)
    {
        _original = original;
        _today = today;
        InitializeComponent();
        var item = new DeliveryHistoryItem(original);
        ImportReportText.Text = $"{item.Title} · {item.CategoryText} · {PersianDigits.ToPersian(original.Lines.Count.ToString())} ردیف";
        OriginalMetadataText.Text = Metadata(original);
        TodayMetadataText.Text = Metadata(today) + (today.Number is null ? "\nشماره امروز را پس از ورود در فرم وارد کنید." : string.Empty);
        if (replacesRows)
        {
            ImportReplaceText.Text = $"ردیف‌های فعلی بخش {item.CategoryText} با ردیف‌های این گزارش جایگزین می‌شوند.";
            ImportReplaceText.Visibility = Visibility.Visible;
            ConfirmImportButton.Content = "وارد کردن و جایگزینی ردیف‌ها";
        }
    }

    private static string Metadata(DeliveryReport report) =>
        $"تاریخ: {PersianDate.Format(report.ReportDate)}  ·  شماره: {(report.Number is { } number ? PersianDigits.ToPersian(number.ToString()) : "—")}\n" +
        $"Lab.No: {string.Join("، ", report.Lines.Where(line => line.LabNo > 0).Select(line => PersianDigits.ToPersian(line.LabNo.ToString())).Distinct().DefaultIfEmpty("—"))}";

    private void Confirm_Click(object sender, RoutedEventArgs e)
    {
        Draft = SelectedDraft;
        DialogResult = true;
    }
}
