using System.Globalization;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using ParSulfiteDashboard.Controls;
using ParSulfiteDashboard.Models;
using ParSulfiteDashboard.Services;
using ParSulfiteDashboard.Utils;

namespace ParSulfiteDashboard.Views;

public partial class MaterialRequestView : UserControl
{
    private sealed class RequestDraft
    {
        public MaterialRequest Request { get; init; } = new();
        public string MaterialName { get; set; } = string.Empty;
        public string MaterialCode { get; set; } = string.Empty;
        public string Specification { get; set; } = string.Empty;
        public string Weight { get; set; } = string.Empty;
        public string Quantity { get; set; } = string.Empty;
        public string Packaging { get; set; } = "فله ای";
        public string LabNo { get; set; } = string.Empty;
        public Guid? EditingId { get; set; }
    }

    private readonly Dictionary<ProductCategory, RequestDraft> _drafts = AppDataStore.Categories
        .ToDictionary(category => category, category => new RequestDraft { Request = new MaterialRequest { Category = category } });
    private ProductCategory _category = ProductCategory.Ravansaz;
    private bool _isLoading = true;
    private bool _updatingZoom;
    private double _zoom = 1;
    private RequestDraft Draft => _drafts[_category];

    public MaterialRequestView()
    {
        InitializeComponent();
        MaterialPackagingBox.ItemsSource = new[] { "فله ای", "جامبو فله ای", "کیسه", "جامبو 1تنی", "بشکه 50کیلویی", "بشکه 200کیلویی" };
        MaterialPackagingBox.AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler(Field_Changed));
        LoadDraft();
        SetZoom(1);
    }

    private void CaptureDraft()
    {
        Draft.Request.Number = RequestNumberBox.Text.Trim();
        Draft.Request.DateText = RequestDateBox.Text.Trim();
        Draft.Request.RequiredDateText = RequiredDateBox.Text.Trim();
        Draft.Request.RequiredTimeText = RequiredTimeBox.Text.Trim();
        Draft.Request.ProductionSupervisor = ProductionSupervisorBox.Text.Trim();
        Draft.Request.ApprovedBy = ApprovedByBox.Text.Trim();
        Draft.Request.DeliveredBy = DeliveredByBox.Text.Trim();
        Draft.Request.ReceivedBy = ReceivedByBox.Text.Trim();
        Draft.Request.WarehouseSupervisor = WarehouseSupervisorBox.Text.Trim();
        Draft.Request.LabOfficer = LabOfficerBox.Text.Trim();
        Draft.MaterialName = MaterialNameBox.Text;
        Draft.MaterialCode = MaterialCodeBox.Text;
        Draft.Specification = MaterialSpecificationBox.Text;
        Draft.Weight = MaterialWeightBox.Text;
        Draft.Quantity = MaterialQuantityBox.Text;
        Draft.Packaging = MaterialPackagingBox.Text;
        Draft.LabNo = MaterialLabNoBox.Text;
    }

    private void LoadDraft()
    {
        _isLoading = true;
        RequestNumberBox.Text = Draft.Request.Number;
        RequestDateBox.Text = Draft.Request.DateText;
        RequiredDateBox.Text = Draft.Request.RequiredDateText;
        RequiredTimeBox.Text = Draft.Request.RequiredTimeText;
        ProductionSupervisorBox.Text = Draft.Request.ProductionSupervisor;
        ApprovedByBox.Text = Draft.Request.ApprovedBy;
        DeliveredByBox.Text = Draft.Request.DeliveredBy;
        ReceivedByBox.Text = Draft.Request.ReceivedBy;
        WarehouseSupervisorBox.Text = Draft.Request.WarehouseSupervisor;
        LabOfficerBox.Text = Draft.Request.LabOfficer;
        MaterialNameBox.Text = Draft.MaterialName;
        MaterialCodeBox.Text = Draft.MaterialCode;
        MaterialSpecificationBox.Text = Draft.Specification;
        MaterialWeightBox.Text = Draft.Weight;
        MaterialQuantityBox.Text = Draft.Quantity;
        MaterialPackagingBox.Text = Draft.Packaging;
        MaterialLabNoBox.Text = Draft.LabNo;
        RequestCategoryBox.SelectedItem = RequestCategoryBox.Items.Cast<ComboBoxItem>().Single(item => item.Tag as string == _category.ToString());
        foreach (var tab in new[] { RequestRavansazTab, RequestShooyandeTab, RequestMetabisulfiteTab })
            tab.IsChecked = tab.Tag as string == _category.ToString();
        RequestValidationMessage.Visibility = Visibility.Collapsed;
        _isLoading = false;
        RefreshPreview();
    }

    private void Category_Checked(object sender, RoutedEventArgs e)
    {
        if (_isLoading || sender is not RadioButton { Tag: string tag }
            || !Enum.TryParse<ProductCategory>(tag, out var category) || category == _category) return;
        SwitchCategory(category);
    }

    private void Category_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoading || RequestCategoryBox.SelectedItem is not ComboBoxItem { Tag: string tag }
            || !Enum.TryParse<ProductCategory>(tag, out var category)) return;
        SwitchCategory(category);
    }

    private void SwitchCategory(ProductCategory category)
    {
        if (category == _category) return;
        CaptureDraft();
        _category = category;
        LoadDraft();
    }

    private void Field_Changed(object sender, TextChangedEventArgs e) => FieldsChanged();
    private void Packaging_Changed(object sender, SelectionChangedEventArgs e) => FieldsChanged();
    private void FieldsChanged()
    {
        if (_isLoading) return;
        CaptureDraft();
        RequestValidationMessage.Visibility = Visibility.Collapsed;
        RefreshPreview();
    }

    private bool HasPendingLine => !string.IsNullOrWhiteSpace(Draft.MaterialName)
        || !string.IsNullOrWhiteSpace(Draft.MaterialCode) || !string.IsNullOrWhiteSpace(Draft.Quantity)
        || !string.IsNullOrWhiteSpace(Draft.Specification) || !string.IsNullOrWhiteSpace(Draft.Weight)
        || !string.IsNullOrWhiteSpace(Draft.LabNo);

    private MaterialRequestLine PendingLine()
    {
        return new MaterialRequestLine
        {
            Id = Draft.EditingId ?? Guid.NewGuid(), MaterialName = Draft.MaterialName.Trim(),
            MaterialCode = Draft.MaterialCode.Trim(), Specification = Draft.Specification.Trim(),
            WeightKg = ParseAmount(Draft.Weight), Quantity = ParseAmount(Draft.Quantity),
            Packaging = Draft.Packaging.Trim(), LabNo = Draft.LabNo.Trim(),
        };
    }

    private static decimal ParseAmount(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return 0;
        return decimal.TryParse(PersianDigits.ToLatin(text.Trim()).Replace('٫', '.'),
            NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) ? value : -1;
    }

    /// <summary>Includes the current entry once, so previewing and printing never lose unadded edits.</summary>
    private MaterialRequest CurrentRequest()
    {
        var lines = Draft.Request.Lines.ToList();
        var index = lines.FindIndex(line => line.Id == Draft.EditingId);
        if (index >= 0)
            lines[index] = PendingLine();
        else if (HasPendingLine && lines.Count < MaterialRequest.MaxLines)
            lines.Add(PendingLine());
        return new MaterialRequest
        {
            Category = _category, Number = Draft.Request.Number, DateText = Draft.Request.DateText,
            RequiredDateText = Draft.Request.RequiredDateText, RequiredTimeText = Draft.Request.RequiredTimeText,
            ProductionSupervisor = Draft.Request.ProductionSupervisor, ApprovedBy = Draft.Request.ApprovedBy,
            DeliveredBy = Draft.Request.DeliveredBy, ReceivedBy = Draft.Request.ReceivedBy,
            WarehouseSupervisor = Draft.Request.WarehouseSupervisor, LabOfficer = Draft.Request.LabOfficer, Lines = lines,
        };
    }

    private void RefreshPreview()
    {
        var request = CurrentRequest();
        RequestPreview.Apply(request);
        MaterialLinesList.ItemsSource = Draft.Request.Lines.ToArray();
        EmptyRequestText.Visibility = Draft.Request.Lines.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        MaterialRowsHeading.Text = $"ردیف‌های برگه · {Persian(Draft.Request.Lines.Count)} از {Persian(MaterialRequest.MaxLines)}";
        AddMaterialButton.Content = Draft.EditingId is null ? "افزودن به برگه" : "ذخیره ویرایش ردیف";
        AddMaterialButton.IsEnabled = Draft.EditingId is not null || Draft.Request.Lines.Count < MaterialRequest.MaxLines;
        CancelMaterialEditButton.Visibility = HasPendingLine ? Visibility.Visible : Visibility.Collapsed;
        CancelMaterialEditButton.Content = Draft.EditingId is null ? "پاک کردن ردیف جاری" : "انصراف از ویرایش";
        RequestStatusText.Text = $"{Persian(request.Lines.Count)} ردیف از {Persian(MaterialRequest.MaxLines)} · پیش‌نویس";
    }

    private static string Persian(int value) => PersianDigits.ToPersian(value.ToString());

    private bool ValidateLine(MaterialRequestLine line)
    {
        if (line.MaterialName.Length == 0) return ShowError("نام ماده اولیه را وارد کنید.");
        if (line.WeightKg <= 0) return ShowError("وزن به کیلوگرم باید یک عدد بزرگ‌تر از صفر باشد.");
        if (line.Quantity < 0 || decimal.Truncate(line.Quantity) != line.Quantity)
            return ShowError("تعداد باید یک عدد صحیح باشد؛ برای مواد فله می‌توانید آن را خالی بگذارید.");
        if (line.Packaging.Length == 0) return ShowError("نوع بسته بندی را وارد کنید.");
        return true;
    }

    private bool ShowError(string message)
    {
        RequestValidationMessage.Text = message;
        RequestValidationMessage.Visibility = Visibility.Visible;
        RequestValidationMessage.BringIntoView();
        return false;
    }

    private void AddMaterial_Click(object sender, RoutedEventArgs e)
    {
        CaptureDraft();
        var line = PendingLine();
        if (!ValidateLine(line)) return;
        var index = Draft.Request.Lines.FindIndex(item => item.Id == Draft.EditingId);
        if (index >= 0) Draft.Request.Lines[index] = line;
        else if (Draft.Request.Lines.Count < MaterialRequest.MaxLines) Draft.Request.Lines.Add(line);
        else { ShowError("هر درخواست مطابق فرم اکسل حداکثر پنج ردیف دارد."); return; }
        ClearEntry();
        MaterialNameBox.Focus();
    }

    private void ClearEntry()
    {
        Draft.MaterialName = Draft.MaterialCode = Draft.Quantity = string.Empty;
        Draft.Specification = Draft.Weight = Draft.LabNo = string.Empty;
        Draft.EditingId = null;
        LoadDraft();
    }

    private void EditMaterial_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: MaterialRequestLine line }) return;
        if (Draft.EditingId == line.Id) return;
        // Keep an unfinished new row instead of overwriting it when an existing row is clicked.
        if (HasPendingLine && Draft.EditingId != line.Id)
        {
            ShowError("ابتدا ردیف در حال ورود را به درخواست اضافه کنید یا ویرایش آن را لغو کنید.");
            return;
        }
        Draft.MaterialName = line.MaterialName;
        Draft.MaterialCode = line.MaterialCode;
        Draft.Specification = line.Specification;
        Draft.Weight = line.WeightText;
        Draft.Quantity = line.QuantityText;
        Draft.Packaging = line.Packaging;
        Draft.LabNo = line.LabNo;
        Draft.EditingId = line.Id;
        LoadDraft();
        MaterialNameBox.Focus();
    }

    private void RemoveMaterial_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: MaterialRequestLine line }) return;
        Draft.Request.Lines.RemoveAll(item => item.Id == line.Id);
        if (Draft.EditingId == line.Id) ClearEntry();
        else RefreshPreview();
    }

    private void CancelMaterialEdit_Click(object sender, RoutedEventArgs e) => ClearEntry();

    private void PrintRequest_Click(object sender, RoutedEventArgs e)
    {
        CaptureDraft();
        var request = CurrentRequest();
        if (HasPendingLine && Draft.EditingId is null && Draft.Request.Lines.Count >= MaterialRequest.MaxLines)
        { ShowError("برگه پنج ردیف دارد؛ ردیف تازه را پاک کنید یا یکی از ردیف‌های برگه را حذف کنید."); return; }
        if (request.Lines.Count == 0) { ShowError("حداقل یک ماده اولیه به درخواست اضافه کنید."); return; }
        if (request.Lines.Any(line => !ValidateLine(line))) return;
        if (!IsValidDate(request.DateText)) { ShowError("تاریخ شمسی را به صورت سال/ماه/روز وارد کنید."); return; }
        if (request.RequiredDateText.Length > 0 && !IsValidDate(request.RequiredDateText))
        { ShowError("تاریخ تحویل را به صورت سال/ماه/روز وارد کنید."); return; }
        if (request.RequiredTimeText.Length > 0 && !TimeSpan.TryParseExact(PersianDigits.ToLatin(request.RequiredTimeText),
            new[] { @"h\:mm", @"hh\:mm" }, CultureInfo.InvariantCulture, out _))
        { ShowError("ساعت تحویل را به صورت ساعت:دقیقه، مانند ۱۴:۳۰ وارد کنید."); return; }
        try
        {
            var dialog = new PrintDialog();
            try
            {
                var initial = (dialog.PrintQueue?.UserPrintTicket ?? dialog.PrintQueue?.DefaultPrintTicket ?? new PrintTicket()).Clone();
                initial.PageMediaSize = new PageMediaSize(PageMediaSizeName.ISOA5);
                initial.PageOrientation = PageOrientation.Landscape;
                dialog.PrintTicket = initial;
            }
            catch (Exception) { /* The final dialog can select media the driver supports. */ }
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
            var sheet = new MaterialRequestPage();
            sheet.Apply(request);
            var document = DeliveryVoucherPrintLayout.CreateDocument(sheet, paper, printable);
            dialog.PrintDocument(document.DocumentPaginator, $"درخواست مواد اولیه {ProductCatalog.DisplayName(_category)} {request.DateText}");
        }
        catch (Exception ex) { ShowError($"خطا در چاپ درخواست: {ex.Message}"); }
    }

    private static bool IsValidDate(string text)
    {
        var parts = PersianDigits.ToLatin(text).Split('/');
        if (parts.Length != 3 || !int.TryParse(parts[0], out var year)
            || !int.TryParse(parts[1], out var month) || !int.TryParse(parts[2], out var day)) return false;
        try { _ = new PersianCalendar().ToDateTime(year, month, day, 0, 0, 0, 0); return true; }
        catch (ArgumentOutOfRangeException) { return false; }
    }

    private void ZoomIn_Click(object sender, RoutedEventArgs e) => SetZoom(_zoom + 0.1);
    private void ZoomOut_Click(object sender, RoutedEventArgs e) => SetZoom(_zoom - 0.1);
    private void ZoomLevelBox_LostFocus(object sender, RoutedEventArgs e) => SetZoom(_zoom);

    private void ZoomLevelBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isLoading || _updatingZoom || !int.TryParse(PersianDigits.ToLatin(ZoomLevelBox.Text), out var value)) return;
        _zoom = Math.Clamp(value / 100.0, 0.5, 3);
        PreviewScale.ScaleX = PreviewScale.ScaleY = _zoom;
    }

    private void SetZoom(double value)
    {
        _zoom = Math.Clamp(value, 0.5, 3);
        PreviewScale.ScaleX = PreviewScale.ScaleY = _zoom;
        _updatingZoom = true;
        ZoomLevelBox.Text = Persian((int)Math.Round(_zoom * 100));
        _updatingZoom = false;
    }
}
