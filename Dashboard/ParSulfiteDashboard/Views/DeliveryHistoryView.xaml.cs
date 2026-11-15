using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
using Microsoft.Win32;
using ParSulfiteDashboard.Models;
using ParSulfiteDashboard.Services;
using ParSulfiteDashboard.Utils;

namespace ParSulfiteDashboard.Views;

public sealed class DeliveryHistoryImportEventArgs : EventArgs
{
    public DeliveryReport Report { get; }
    public DeliveryHistoryImportEventArgs(DeliveryReport report) => Report = report;
}

public partial class DeliveryHistoryView : UserControl
{
    private sealed record CategoryOption(string Name, ProductCategory? Category);
    private readonly AppDataStore _store;
    private readonly List<DeliveryHistoryItem> _reports;
    private DeliveryHistoryItem? _pendingDelete;
    private bool _isInitializing = true;
    private bool _showingPreview;
    private bool _isClosing;
    private readonly Storyboard _historyOpen;
    private readonly Storyboard _historyClose;

    public event EventHandler? CloseRequested;
    public event EventHandler<DeliveryHistoryImportEventArgs>? ImportRequested;
    public event EventHandler? ReportsChanged;

    public DeliveryHistoryView(AppDataStore store, ProductCategory? category)
    {
        _store = store;
        _reports = store.GetReports().Select(report => new DeliveryHistoryItem(report)).ToList();
        InitializeComponent();
        _historyOpen = (Storyboard)FindResource("HistoryOpen");
        _historyClose = (Storyboard)FindResource("HistoryClose");
        _historyClose.Completed += (_, _) =>
        {
            if (_isClosing) CloseRequested?.Invoke(this, EventArgs.Empty);
        };
        var categories = new[] { new CategoryOption("همه محصولات", null) }
            .Concat(AppDataStore.Categories.Select(value => new CategoryOption(ProductCatalog.DisplayName(value), value))).ToList();
        HistoryCategoryBox.ItemsSource = categories;
        HistoryCategoryBox.SelectedItem = categories.First(option => option.Category == category);
        _isInitializing = false;
        ApplyFilter();
        Loaded += (_, _) =>
        {
            HistoryOverlay.Opacity = 0;
            HistorySlide.Y = 18;
            _historyOpen.Begin(this, true);
            HistorySearchBox.Focus();
        };
    }

    private void Filter_Changed(object sender, RoutedEventArgs e)
    {
        if (!_isInitializing) ApplyFilter();
    }

    private void ApplyFilter()
    {
        if (_pendingDelete is not null) CancelHistoryDelete();
        if (HistoryLargePreviewOverlay.Visibility == Visibility.Visible) CloseLargePreview();
        _showingPreview = false;
        var selectedId = (HistoryList.SelectedItem as DeliveryHistoryItem)?.Report.Id;
        var category = (HistoryCategoryBox.SelectedItem as CategoryOption)?.Category;
        var entries = _reports.Where(item => (category is null || item.Report.Category == category)
            && item.Matches(HistorySearchBox.Text)).ToList();
        HistoryList.ItemsSource = entries;
        HistoryList.SelectedItem = entries.FirstOrDefault(item => item.Report.Id == selectedId) ?? entries.FirstOrDefault();
        HistoryCountText.Text = $"{PersianDigits.ToPersian(entries.Count.ToString())} گزارش";
        HistoryEmptyPanel.Visibility = entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        var searching = !string.IsNullOrWhiteSpace(HistorySearchBox.Text);
        HistoryEmptyText.Text = searching ? "گزارشی پیدا نشد." : "هنوز گزارشی برای این بخش ثبت نشده است.";
        HistoryEmptyHint.Text = searching ? "نوع محصول یا عبارت جستجو را تغییر دهید."
            : "گزارش‌ها پس از «ثبت اطلاعات» در تاریخچه نمایش داده می‌شوند.";
        ShowSelectedReport();
    }

    private void HistoryList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isInitializing) ShowSelectedReport();
    }

    private void ShowSelectedReport()
    {
        var item = HistoryList.SelectedItem as DeliveryHistoryItem;
        HistoryPrintButton.IsEnabled = HistoryExportButton.IsEnabled = item is not null;
        HistoryLargePreviewButton.IsEnabled = HistoryImportButton.IsEnabled = item is not null;
        HistoryPreviewHost.Visibility = item is null || !_showingPreview ? Visibility.Collapsed : Visibility.Visible;
        HistorySelectedTitle.Text = item is null ? "پیش‌نمایش گزارش" : $"{item.Title} · {item.CategoryText}";
        HistorySelectedDetail.Text = item is null ? string.Empty : $"{item.DateText} · {item.DetailText}\n{item.SubmittedText}";
        HistoryStatusText.Text = string.Empty;
        HistoryStatusText.Visibility = Visibility.Collapsed;
        if (item is not null) HistoryVoucher.Apply(DeliveryReportOutput.VoucherSpec(item.Report));
        ApplyDisplayMode();
    }

    private void HistoryRow_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: DeliveryHistoryItem item }) return;
        HistoryList.SelectedItem = item;
        _showingPreview = true;
        ShowSelectedReport();
        HistoryBackButton.Focus();
    }

    private void RemoveHistory_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not Button { Tag: DeliveryHistoryItem item }) return;
        _pendingDelete = item;
        HistoryDeleteTitle.Text = $"{item.Title} · {item.CategoryText}";
        HistoryDeleteDetail.Text = $"{item.DateText} · {item.DetailText}";
        HistoryDeleteError.Visibility = Visibility.Collapsed;
        HistoryPanel.IsHitTestVisible = false;
        KeyboardNavigation.SetTabNavigation(HistoryPanel, KeyboardNavigationMode.None);
        HistoryDeleteOverlay.Visibility = Visibility.Visible;
        CancelHistoryDeleteButton.Focus();
    }

    private void CancelHistoryDelete()
    {
        _pendingDelete = null;
        HistoryDeleteOverlay.Visibility = Visibility.Collapsed;
        HistoryPanel.IsHitTestVisible = true;
        KeyboardNavigation.SetTabNavigation(HistoryPanel, KeyboardNavigationMode.Continue);
        HistoryList.Focus();
    }

    private void CancelHistoryDelete_Click(object sender, RoutedEventArgs e) => CancelHistoryDelete();

    private void DeleteScrim_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => CancelHistoryDelete();

    private void ConfirmHistoryDelete_Click(object sender, RoutedEventArgs e)
    {
        if (_pendingDelete is not { } item) return;
        try
        {
            var removed = _store.RemoveReport(item.Report.Category, item.Report.Id);
            _reports.Clear();
            _reports.AddRange(_store.GetReports().Select(report => new DeliveryHistoryItem(report)));
            CancelHistoryDelete();
            ApplyFilter();
            if (removed) ReportsChanged?.Invoke(this, EventArgs.Empty);
            SetStatus(removed ? "گزارش از تاریخچه حذف شد." : "این گزارش قبلاً از تاریخچه حذف شده است.");
        }
        catch (Exception ex)
        {
            HistoryDeleteError.Text = $"حذف گزارش انجام نشد: {ex.Message}";
            HistoryDeleteError.Visibility = Visibility.Visible;
            CancelHistoryDeleteButton.Focus();
        }
    }

    private void Back_Click(object sender, RoutedEventArgs e)
    {
        _showingPreview = false;
        ShowSelectedReport();
        HistoryList.Focus();
    }

    private void ApplyDisplayMode()
    {
        var preview = _showingPreview && HistoryList.SelectedItem is DeliveryHistoryItem;
        HistoryBrowsePanel.Visibility = HistoryListHint.Visibility = preview ? Visibility.Collapsed : Visibility.Visible;
        HistoryDetailsPanel.Visibility = HistoryDetailActions.Visibility = preview ? Visibility.Visible : Visibility.Collapsed;
        HistoryPanel.Height = preview ? 520 : double.NaN;
    }

    private void View_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        // Keep the same 442x540 flyout as the tag maker, within smaller windows.
        HistoryPanel.MaxWidth = Math.Max(0, ActualWidth - 36);
        HistoryPanel.MaxHeight = Math.Max(0, Math.Min(540, ActualHeight - 92));
        HistoryPanel.MinHeight = Math.Min(220, HistoryPanel.MaxHeight);
        HistoryDeletePanel.MaxWidth = Math.Max(0, ActualWidth - 48);
        SizeLargePreview();
    }

    private void SizeLargePreview()
    {
        LargePreviewPanel.Width = Math.Max(0, Math.Min(1000, Math.Min(ActualWidth * 0.84, ActualWidth - 48)));
        LargePreviewPanel.Height = Math.Max(0, Math.Min(690, Math.Min(ActualHeight * 0.84, ActualHeight - 48)));
    }

    private void Print_Click(object sender, RoutedEventArgs e)
    {
        if (HistoryList.SelectedItem is not DeliveryHistoryItem item) return;
        try
        {
            if (DeliveryReportOutput.Print(item.Report)) SetStatus("گزارش انتخاب‌شده برای چاپ فرستاده شد.");
        }
        catch (Exception ex)
        {
            SetStatus($"خطا در چاپ: {ex.Message}", error: true);
        }
    }

    private void LargePreview_Click(object sender, RoutedEventArgs e)
    {
        if (HistoryList.SelectedItem is not DeliveryHistoryItem item) return;
        LargeHistoryTitle.Text = $"{item.Title} · {item.CategoryText}";
        LargeHistoryDetail.Text = $"{item.DateText} · {item.DetailText}";
        LargeHistoryVoucher.Apply(DeliveryReportOutput.VoucherSpec(item.Report));
        SizeLargePreview();
        HistoryPanel.IsHitTestVisible = false;
        KeyboardNavigation.SetTabNavigation(HistoryPanel, KeyboardNavigationMode.None);
        HistoryLargePreviewOverlay.Visibility = Visibility.Visible;
        CloseLargePreviewButton.Focus();
    }

    private void CloseLargePreview()
    {
        HistoryLargePreviewOverlay.Visibility = Visibility.Collapsed;
        HistoryPanel.IsHitTestVisible = true;
        KeyboardNavigation.SetTabNavigation(HistoryPanel, KeyboardNavigationMode.Continue);
        HistoryLargePreviewButton.Focus();
    }

    private void CloseLargePreview_Click(object sender, RoutedEventArgs e) => CloseLargePreview();

    private void LargePreviewScrim_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => CloseLargePreview();

    private void Import_Click(object sender, RoutedEventArgs e)
    {
        if (HistoryList.SelectedItem is DeliveryHistoryItem item)
            ImportRequested?.Invoke(this, new DeliveryHistoryImportEventArgs(item.Report));
    }

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        if (HistoryList.SelectedItem is not DeliveryHistoryItem item) return;
        var dialog = new SaveFileDialog
        {
            Filter = "Excel Workbook (*.xlsx)|*.xlsx",
            FileName = $"گزارش تحویل {item.CategoryText} {item.DateText.Replace('/', '-')} {item.Report.Number}.xlsx",
            DefaultExt = ".xlsx",
            AddExtension = true,
        };
        if (dialog.ShowDialog() != true) return;
        try
        {
            new ExcelReportService().Export(item.Report, dialog.FileName);
            SetStatus($"فایل اکسل ساخته شد: {Path.GetFileName(dialog.FileName)}");
        }
        catch (Exception ex)
        {
            SetStatus($"خطا در ساخت فایل اکسل: {ex.Message}", error: true);
        }
    }

    private void SetStatus(string message, bool error = false)
    {
        HistoryStatusText.Text = message;
        HistoryStatusText.Visibility = Visibility.Visible;
        HistoryStatusText.Foreground = (System.Windows.Media.Brush)FindResource(error ? "ErrorBrush" : "BrandDarkBrush");
    }

    public void Close()
    {
        if (_isClosing) return;
        if (_pendingDelete is not null) CancelHistoryDelete();
        _isClosing = true;
        var opacity = HistoryOverlay.Opacity;
        var slide = HistorySlide.Y;
        _historyOpen.Stop(this);
        HistoryOverlay.Opacity = opacity;
        HistorySlide.Y = slide;
        _historyClose.Begin(this, true);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void HistoryScrim_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => Close();

    private void View_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _pendingDelete is not null)
        {
            CancelHistoryDelete();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape && HistoryLargePreviewOverlay.Visibility == Visibility.Visible)
        {
            CloseLargePreview();
            e.Handled = true;
            return;
        }
        if (e.Key != Key.Escape || HistoryCategoryBox.IsDropDownOpen) return;
        Close();
        e.Handled = true;
    }
}
