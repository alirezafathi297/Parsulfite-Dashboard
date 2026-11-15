using System.Windows.Controls;
using ParSulfiteDashboard.Models;
using ParSulfiteDashboard.Utils;

namespace ParSulfiteDashboard.Controls;

public partial class MaterialRequestPage : UserControl
{
    private sealed record PreviewRow(string Order, string MaterialCode, string MaterialName, string Specification,
        string WeightText, string QuantityText, string Packaging, string LabNo);

    public MaterialRequestPage()
    {
        InitializeComponent();
        Apply(new MaterialRequest());
    }

    public void Apply(MaterialRequest request)
    {
        RequestNumberText.Text = PersianDigits.ToPersian(PersianDigits.ToLatin(request.Number));
        RequestDateText.Text = PersianDigits.ToPersian(PersianDigits.ToLatin(request.DateText));
        var date = request.RequiredDateText.Length > 0 ? PersianDigits.ToPersian(request.RequiredDateText) : ".......................";
        var time = request.RequiredTimeText.Length > 0 ? PersianDigits.ToPersian(request.RequiredTimeText) : "....................";
        RequestInstructionText.Text = $"احتراما خواهشمند است دستور فرمائید نسبت به تحویل مواد اولیه زیر به واحد تولید {ProductCatalog.DisplayName(request.Category)} تا تاریخ \u202A{date}\u202C و ساعت \u202A{time}\u202C اقدام نمایند.";
        ProductionSupervisorText.Text = "سرپرست تولید: " + request.ProductionSupervisor;
        ApprovedByText.Text = "تائید کننده: " + request.ApprovedBy;
        LabOfficerText.Text = "مسئول آزمایشگاه\n" + request.LabOfficer;
        WarehouseSupervisorText.Text = "سرپرست انبار مواد اولیه\n" + request.WarehouseSupervisor;
        ReceivedByText.Text = "تحویل گیرنده\n" + request.ReceivedBy;
        DeliveredByText.Text = "تحویل دهنده\n" + request.DeliveredBy;
        RequestRows.ItemsSource = Enumerable.Range(0, MaterialRequest.MaxLines).Select(index =>
        {
            var line = request.Lines.ElementAtOrDefault(index);
            return new PreviewRow(PersianDigits.ToPersian((index + 1).ToString()),
                line?.MaterialCode ?? string.Empty, line?.MaterialName ?? string.Empty,
                line?.Specification ?? string.Empty, line?.WeightText ?? string.Empty,
                line?.QuantityText ?? string.Empty, line?.Packaging ?? string.Empty,
                PersianDigits.ToPersian(line?.LabNo ?? string.Empty));
        }).ToArray();
    }
}
