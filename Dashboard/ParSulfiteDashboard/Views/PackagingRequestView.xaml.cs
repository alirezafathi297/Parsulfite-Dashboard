using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ParSulfiteDashboard.Controls;
using ParSulfiteDashboard.Models;
using ParSulfiteDashboard.Services;
using ParSulfiteDashboard.Utils;

namespace ParSulfiteDashboard.Views;

public partial class PackagingRequestView : UserControl
{
    public const string PageTitle = "درخواست ملزومات بسته بندی از انبار";

    private sealed record CategoryOption(string Label, string? Group);

    private sealed class SignatureOption(string role, ImageSource ink) : INotifyPropertyChanged
    {
        private bool _included = true;

        public string Role { get; } = role;
        public ImageSource? IncludedInk => _included ? ink : null;

        public event PropertyChangedEventHandler? PropertyChanged;

        public void Toggle()
        {
            _included = !_included;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IncludedInk)));
        }
    }

    private readonly ObservableCollection<PackagingRequestLine> _lines = new(
        Enumerable.Range(1, PackagingRequestLine.SlotCount).Select(number => new PackagingRequestLine(number)));
    private readonly PackagingSupply[] _supplies;
    private double _zoom = 1;
    private bool _updatingZoom;

    public PackagingRequestView()
    {
        InitializeComponent();
        var approverInk = LoadSignatureInk("signature-packaging-approver.png");
        var receiverInk = LoadSignatureInk("signature-packaging-receiver.png");
        var delivererInk = LoadSignatureInk("signature-packaging-deliverer.png");
        ProductionSupervisorSignature.Content = new SignatureOption("سرپرست تولید", receiverInk);
        ApprovedBySignature.Content = new SignatureOption("تائید کننده", approverInk);
        DeliveredBySignature.Content = new SignatureOption("تحویل دهنده", delivererInk);
        ReceivedBySignature.Content = new SignatureOption("تحویل گیرنده", receiverInk);
        WarehouseSupervisorSignature.Content = new SignatureOption("سرپرست انبار مواد اولیه", delivererInk);

        // ملزومات!B7:G79 supplies the item details and colors in worksheet order.
        var uri = new Uri("pack://application:,,,/ParSulfiteDashboard;component/Assets/packaging-supplies.json");
        var resource = Application.GetResourceStream(uri);
        using var stream = resource?.Stream ?? throw new FileNotFoundException("Packaging supplies catalog was not found.");
        _supplies = JsonSerializer.Deserialize<PackagingSupply[]>(stream) ?? Array.Empty<PackagingSupply>();
        LineEditors.ItemsSource = _lines;
        RequestPreview.SetLines(_lines);
        foreach (var line in _lines)
        {
            line.PropertyChanged += (_, change) =>
            {
                ValidationMessage.Text = string.Empty;
                if (change.PropertyName == nameof(PackagingRequestLine.Item)) UpdateLineStatus();
            };
        }
        CategoryFilter.ItemsSource = _supplies.Select(supply => CategoryGroup(supply.Category)).Distinct()
            .Select(group => new CategoryOption(group.Length == 0 ? "بدون دسته" : group, group))
            .Prepend(new CategoryOption("همه دسته‌ها", null))
            .ToArray();
        CategoryFilter.SelectedIndex = 0;
        RequestDatePicker.SelectedDate = DateTime.Today.AddDays(-1);
        UpdateHeader();
        SetZoom(1);
    }

    private PackagingRequestHeader ReadHeader() => new(
        RequestDatePicker.SelectedDate, RequestNumberBox.Text.Trim(),
        IncludedSignature(ProductionSupervisorSignature), IncludedSignature(ApprovedBySignature),
        IncludedSignature(DeliveredBySignature), IncludedSignature(ReceivedBySignature),
        IncludedSignature(WarehouseSupervisorSignature));

    private static ImageSource? IncludedSignature(ContentControl slot) => (slot.Content as SignatureOption)?.IncludedInk;

    private static BitmapSource LoadSignatureInk(string fileName)
    {
        var uri = new Uri($"pack://application:,,,/ParSulfiteDashboard;component/Assets/{fileName}");
        var scan = new BitmapImage(uri);
        var gray = new FormatConvertedBitmap(scan, PixelFormats.Gray8, null, 0);
        var grayscale = new byte[gray.PixelWidth * gray.PixelHeight];
        gray.CopyPixels(grayscale, gray.PixelWidth, 0);

        // Black ink with the inverse of the original grayscale as opacity
        // keeps the scan's strokes and antialiasing when composited on paper.
        var pixels = new byte[grayscale.Length * 4];
        for (var i = 0; i < grayscale.Length; i++)
            pixels[i * 4 + 3] = (byte)(255 - grayscale[i]);

        var ink = BitmapSource.Create(gray.PixelWidth, gray.PixelHeight, scan.DpiX, scan.DpiY,
            PixelFormats.Bgra32, null, pixels, gray.PixelWidth * 4);
        ink.Freeze();
        return ink;
    }

    private void Header_Changed(object sender, TextChangedEventArgs e) => UpdateHeader();
    private void RequestDate_Changed(object sender, EventArgs e) => UpdateHeader();

    private void ToggleSignature_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: SignatureOption signature })
        {
            signature.Toggle();
            UpdateHeader();
        }
    }

    private void SupplySearch_Changed(object sender, TextChangedEventArgs e) => RefreshSupplies();
    private void CategoryFilter_Changed(object sender, SelectionChangedEventArgs e) => RefreshSupplies();
    private void SupplyList_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateLineStatus();

    private void RefreshSupplies()
    {
        if (_supplies is null) return;

        var group = (CategoryFilter.SelectedItem as CategoryOption)?.Group;
        var terms = NormalizeSearch(SupplySearchBox.Text).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var results = _supplies.Where(supply => group is null || CategoryGroup(supply.Category) == group).Where(supply =>
        {
            var searchable = NormalizeSearch($"{supply.Name} {supply.Code} {supply.Category} {CategoryGroup(supply.Category)}");
            return terms.All(term => searchable.Contains(term, StringComparison.OrdinalIgnoreCase));
        }).ToArray();

        var selected = SupplyList.SelectedItem;
        SupplyList.ItemsSource = results;
        SupplyList.SelectedItem = selected;
        EmptyResults.Visibility = results.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateLineStatus();
    }

    private static string NormalizeSearch(string text) => PersianDigits.ToLatin(text)
        .Replace('ي', 'ی').Replace('ك', 'ک').Replace('\u200c', ' ');

    private static string CategoryGroup(string category) => category switch
    {
        "متابی" or "متابی آذربایجان" or "متابی اروندی" => "متابی سولفیت",
        _ => category,
    };

    private void UpdateLineStatus()
    {
        var count = _lines.Count(line => line.Item is not null);
        LineCountText.Text = PersianDigits.ToPersian($"{count} از {PackagingRequestLine.SlotCount}");
        EmptyRequestText.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
        AddSupplyButton.IsEnabled = count < _lines.Count && SupplyList.SelectedItem is PackagingSupply;
    }

    private void AddSupply_Click(object sender, RoutedEventArgs e)
    {
        if (SupplyList.SelectedItem is not PackagingSupply supply) return;
        var line = _lines.FirstOrDefault(row => row.Item is null);
        if (line is null) return;

        var catalogIndex = Array.IndexOf(_supplies, supply);
        var insertAt = _lines.TakeWhile(row => row.Item is { } item && Array.IndexOf(_supplies, item) <= catalogIndex).Count();
        MoveLine(line, insertAt);
        line.Category = supply.Category;
        line.Item = supply;
    }

    private void UpdateHeader()
    {
        if (RequestPreview is null) return;
        ValidationMessage.Text = string.Empty;
        RequestPreview.SetHeader(ReadHeader());
    }

    private void ClearLine_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: PackagingRequestLine line }) return;
        line.Quantity = line.PackageCount = line.Category = string.Empty;
        line.Item = null;
        MoveLine(line, _lines.Count - 1);
    }

    private void MoveLine(PackagingRequestLine line, int newIndex)
    {
        var index = _lines.IndexOf(line);
        if (index == newIndex) return;

        _lines.Move(index, newIndex);
        for (var i = Math.Min(index, newIndex); i <= Math.Max(index, newIndex); i++)
            _lines[i].SetRowNumber(i + 1);
    }

    private void PrintRequest_Click(object sender, RoutedEventArgs e)
    {
        var header = ReadHeader();
        var error = ValidateCounts();
        if (error is not null)
        {
            ValidationMessage.Text = error;
            return;
        }

        try
        {
            RequestFormPrinting.Print(() => PackagingRequestPage.CreateForPrint(header, _lines), PageTitle);
        }
        catch (Exception ex)
        {
            ValidationMessage.Text = $"خطا در چاپ درخواست: {ex.Message}";
        }
    }

    private string? ValidateCounts()
    {
        foreach (var line in _lines)
        {
            if (!IsOptionalCount(line.PackageCount) || !IsOptionalCount(line.Quantity))
                return $"تعدادهای ردیف {line.RowLabel} باید عدد صحیح مثبت باشند.";
        }

        return null;
    }

    private static bool IsOptionalCount(string text) => string.IsNullOrWhiteSpace(text)
        || long.TryParse(PersianDigits.ToLatin(text.Trim()), NumberStyles.None, CultureInfo.InvariantCulture, out var count) && count > 0;

    private void ZoomIn_Click(object sender, RoutedEventArgs e) => SetZoom(_zoom + 0.1);
    private void ZoomOut_Click(object sender, RoutedEventArgs e) => SetZoom(_zoom - 0.1);
    private void ZoomLevelBox_LostFocus(object sender, RoutedEventArgs e) => SetZoom(_zoom);

    private void ZoomLevelBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_updatingZoom || PreviewScale is null || !int.TryParse(PersianDigits.ToLatin(ZoomLevelBox.Text), out var value)) return;
        _zoom = Math.Clamp(value / 100.0, 0.5, 3);
        PreviewScale.ScaleX = PreviewScale.ScaleY = _zoom;
    }

    private void SetZoom(double value)
    {
        _zoom = Math.Clamp(value, 0.5, 3);
        PreviewScale.ScaleX = PreviewScale.ScaleY = _zoom;
        _updatingZoom = true;
        ZoomLevelBox.Text = PersianDigits.ToPersian(Math.Round(_zoom * 100).ToString(CultureInfo.InvariantCulture));
        _updatingZoom = false;
    }
}
