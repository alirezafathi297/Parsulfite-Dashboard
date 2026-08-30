using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using ParSulfiteDashboard.Controls;
using ParSulfiteDashboard.Models;
using ParSulfiteDashboard.Services;
using ParSulfiteDashboard.Utils;

namespace ParSulfiteDashboard.Views;

/// <summary>
/// Builds a run of product tags (اتیکت): the lines every tag shares, then the
/// number range, then print the sheets or save them as PDF. Six tags to an A5
/// sheet, as in the company's Word template.
/// </summary>
public partial class TagMakerView : UserControl
{
    private readonly PdfExportService _pdfService = new();

    /// <summary>
    /// True until the constructor finishes. Property values set in XAML — the
    /// checkbox's IsChecked="True" — raise their change events part-way through
    /// InitializeComponent, when the controls declared below them do not exist
    /// yet and a preview refresh would throw.
    /// </summary>
    private bool _isInitializing = true;

    /// <summary>Set while the opening defaults are written, all at once.</summary>
    private bool _isPrefilling;

    private int _previewPageIndex;

    public TagMakerView()
    {
        InitializeComponent();

        // Printed as Latin digits, so the picker shows them that way too.
        ShiftBox.ItemsSource = new[] { "1", "2", "3" };
        ShiftBox.SelectedIndex = 0;

        FragranceBox.ItemsSource = TagSheetSpec.FragranceOptions;
        FragranceBox.SelectedIndex = 0;

        LabelGranuleOptions();

        _isPrefilling = true;
        DateBox.Text = PersianDate.FormatMonthDay(DateTime.Today);
        FirstNumberBox.Text = "1";
        CountBox.Text = TagSheetSpec.CellsPerPage.ToString();
        SheetCountBox.Text = "1";
        _isPrefilling = false;

        _isInitializing = false;
        ApplyListLineCount();
        ApplyKindVisibility();
        RefreshPreview();
    }

    private void Field_Changed(object sender, RoutedEventArgs e) => RefreshPreview();

    /// <summary>Which tag the run is making — the segmented control at the top.</summary>
    private TagKind Kind => ListKindButton.IsChecked == true ? TagKind.List : TagKind.JumboNumber;

    /// <summary>
    /// Swaps the form and the preview between the two tags. The list tag shares
    /// none of the jumbo tag's lines, so its card replaces them outright rather
    /// than greying them out.
    /// </summary>
    private void TagKind_Changed(object sender, RoutedEventArgs e)
    {
        // Fires once for JumboKindButton's IsChecked="True" during
        // InitializeComponent, before the cards below it exist.
        if (_isInitializing) return;

        ApplyKindVisibility();
        _previewPageIndex = 0;
        RefreshPreview();
    }

    private void ApplyKindVisibility()
    {
        var list = Kind == TagKind.List;

        ListFieldsCard.Visibility = list ? Visibility.Visible : Visibility.Collapsed;
        JumboFieldsCard.Visibility = list ? Visibility.Collapsed : Visibility.Visible;
        CommentCard.Visibility = list ? Visibility.Collapsed : Visibility.Visible;

        PreviewListSheet.Visibility = list ? Visibility.Visible : Visibility.Collapsed;
        PreviewSheet.Visibility = list ? Visibility.Collapsed : Visibility.Visible;
    }

    private void PreviousPage_Click(object sender, RoutedEventArgs e)
    {
        _previewPageIndex--;
        RefreshPreview();
    }

    private void NextPage_Click(object sender, RoutedEventArgs e)
    {
        _previewPageIndex++;
        RefreshPreview();
    }

    private void RefreshPreview()
    {
        if (_isInitializing || _isPrefilling) return;

        ValidationMessage.Visibility = Visibility.Collapsed;

        if (Kind == TagKind.List)
        {
            RefreshListPreview();
            return;
        }

        var spec = CollectSpec();
        _previewPageIndex = Math.Clamp(_previewPageIndex, 0, spec.PageCount - 1);

        PreviewSheet.Apply(spec, _previewPageIndex);
        PreviewSheet.ShowPaper(spec.Paper);

        PaperNoticeBorder.Visibility = Visibility.Visible;
        PaperNoticeBorder.Background = TagSheetPage.PaperBrush(spec.Paper);
        PaperNoticeText.Text = $"کاغذ {TagSheetSpec.PaperName(spec.Paper)} در چاپگر قرار دهید";
        PaperNoticeHint.Visibility = spec.Paper == PaperColour.White
            ? Visibility.Collapsed
            : Visibility.Visible;

        PageIndicatorText.Text =
            $"صفحه {Persian(_previewPageIndex + 1)} از {Persian(spec.PageCount)}";
        PreviousPageButton.IsEnabled = _previewPageIndex > 0;
        NextPageButton.IsEnabled = _previewPageIndex < spec.PageCount - 1;

        CommentPreviewText.Text = spec.Comment.Length == 0
            ? "بدون توضیحات — زیر خط تاریخ/شیفت چیزی چاپ نمی‌شود."
            : $"زیر خط تاریخ/شیفت چاپ می‌شود:\n{spec.Comment}";

        RunSummaryText.Text = spec.Count < 1
            ? "تعداد شماره باید حداقل ۱ باشد."
            : $"{Persian(spec.Count)} شماره از {Persian(spec.FirstNumber)} تا " +
              $"{Persian(spec.LastNumber)} — در مجموع {Persian(spec.TotalTags)} اتیکت " +
              $"روی {Persian(spec.PageCount)} برگ A5.";
    }

    /// <summary>
    /// Every sheet of a list run is identical, so the preview is always sheet one
    /// and the pager has nothing to page through.
    /// </summary>
    private void RefreshListPreview()
    {
        var spec = CollectListSpec();

        PreviewListSheet.Apply(spec);

        _previewPageIndex = 0;
        PageIndicatorText.Text = $"صفحه ۱ از {Persian(spec.PageCount)}";
        PreviousPageButton.IsEnabled = false;
        NextPageButton.IsEnabled = false;

        // A list run carries no fragrance, so there is no paper to ask for.
        PaperNoticeBorder.Visibility = Visibility.Collapsed;

        ListSummaryText.Text = !spec.HasText
            ? "متن اتیکت را وارد کنید."
            : $"{Persian(spec.PageCount)} برگ A5 — روی هر برگ {Persian(spec.TagsPerPage)} اتیکت " +
              $"({Persian(spec.LinesPerSheet)} خط)، در مجموع {Persian(spec.TotalTags)} اتیکت.";

    }

    private ListSheetSpec CollectListSpec() => new()
    {
        Lines = ListLines(),
        LinesPerSheet = LinesPerSheetBox.SelectedItem as int? ?? ListSheetSpec.DefaultLinesPerSheet,
        SheetCount = ParseOr(SheetCountBox.Text, 0),
    };

    /// <summary>How many lines the label is — the segmented control above the boxes.</summary>
    private int LinesPerTag =>
        ThreeLineButton.IsChecked == true ? 3 : TwoLineButton.IsChecked == true ? 2 : 1;

    /// <summary>The label, trimmed, one entry per line the operator asked for.</summary>
    private IReadOnlyList<string> ListLines() =>
        new[] { ListLine1Box.Text.Trim(), ListLine2Box.Text.Trim(), ListLine3Box.Text.Trim() }
            .Take(LinesPerTag)
            .ToList();

    /// <summary>
    /// Shows as many boxes as the label has lines, and re-offers the sheet splits
    /// that divide evenly by it — a three-line label only fits 3, 6 or 9 lines to
    /// a sheet.
    /// </summary>
    private void ListLineCount_Changed(object sender, RoutedEventArgs e)
    {
        // Fires for OneLineButton's IsChecked="True" during InitializeComponent,
        // before the boxes below it exist.
        if (_isInitializing) return;

        ApplyListLineCount();
        RefreshPreview();
    }

    private void ApplyListLineCount()
    {
        var lines = LinesPerTag;

        ListLine2Label.Visibility = ListLine2Box.Visibility =
            lines >= 2 ? Visibility.Visible : Visibility.Collapsed;
        ListLine3Label.Visibility = ListLine3Box.Visibility =
            lines >= 3 ? Visibility.Visible : Visibility.Collapsed;

        var wanted = LinesPerSheetBox.SelectedItem as int? ?? ListSheetSpec.DefaultLinesPerSheet;

        LinesPerSheetBox.ItemsSource = ListSheetSpec.LineCountsFor(lines);
        LinesPerSheetBox.SelectedItem = ListSheetSpec.NearestLineCount(wanted, lines);
    }

    private TagSheetSpec CollectSpec() => new()
    {
        ProductCode = ProductCodeBox.Text.Trim(),
        LabNo = LabNoBox.Text.Trim(),
        DateShift = BuildDateShift(),
        Comment = BuildComment(),
        // No comment means no fragrance was chosen for this run, so it goes on
        // plain white whatever the picker happens to be left showing.
        Paper = CommentWanted ? TagSheetSpec.PaperFor(SelectedFragrance) : PaperColour.White,
        FirstNumber = ParseOr(FirstNumberBox.Text, 1),
        Count = ParseOr(CountBox.Text, 0),
        RepeatNumberAcrossRow = RepeatNumberBox.IsChecked == true,
    };

    private bool CommentWanted => IncludeCommentBox.IsChecked == true;

    private string SelectedFragrance => FragranceBox.SelectedItem as string ?? string.Empty;

    /// <summary>
    /// The colour granule and نیدل are one pick of four, so they are read back
    /// off whichever of the four is down.
    /// </summary>
    private bool ColourGranule =>
        GranuleButton.IsChecked == true || GranuleNeedleButton.IsChecked == true;

    private bool Needle =>
        NoGranuleNeedleButton.IsChecked == true || GranuleNeedleButton.IsChecked == true;

    /// <summary>
    /// Labels the four buttons with the exact wording each would print, so the
    /// picker and the tag can never drift apart.
    /// </summary>
    private void LabelGranuleOptions()
    {
        NoGranuleButton.Content = TagSheetSpec.GranuleAndNeedle(false, false);
        NoGranuleNeedleButton.Content = TagSheetSpec.GranuleAndNeedle(false, true);
        GranuleButton.Content = TagSheetSpec.GranuleAndNeedle(true, false);
        GranuleNeedleButton.Content = TagSheetSpec.GranuleAndNeedle(true, true);
    }

    /// <summary>Puts a remembered granule/نیدل pair back on the right button.</summary>
    private void ApplyGranuleOption(bool colourGranule, bool needle)
    {
        NoGranuleButton.IsChecked = !colourGranule && !needle;
        NoGranuleNeedleButton.IsChecked = !colourGranule && needle;
        GranuleButton.IsChecked = colourGranule && !needle;
        GranuleNeedleButton.IsChecked = colourGranule && needle;
    }


    /// <summary>
    /// The comment as one line. With it on, the colour granule always says one
    /// or the other, so a tag never leaves the question open.
    /// </summary>
    private string BuildComment() =>
        !CommentWanted
            ? string.Empty
            : TagSheetSpec.BuildComment(ColourGranule, Needle, SelectedFragrance);

    /// <summary>The fourth line, e.g. "06/3-1" — production date then shift.</summary>
    private string BuildDateShift()
    {
        var date = DateBox.Text.Trim();
        if (string.IsNullOrEmpty(date)) return string.Empty;

        var shift = ShiftBox.SelectedItem as string;
        return string.IsNullOrEmpty(shift) ? date : $"{date}-{shift}";
    }

    private static int ParseOr(string text, int fallback) =>
        int.TryParse(PersianDigits.ToLatin(text.Trim()), out var value) ? value : fallback;

    private static string Persian(int value) => PersianDigits.ToPersian(value.ToString());

    private static string Persian(string value) => PersianDigits.ToPersian(value);

    /// <summary>
    /// Detached, laid-out copies of every sheet in the run. The preview sheet is
    /// part of a window and scaled by a Viewbox; these are laid out at their
    /// exact A5 size and owned by nothing, which is what printing and
    /// rasterising both need.
    /// </summary>
    private bool TryBuildSheets(out List<FrameworkElement> sheets) =>
        Kind == TagKind.List ? TryBuildListSheets(out sheets) : TryBuildJumboSheets(out sheets);

    private bool TryBuildListSheets(out List<FrameworkElement> sheets)
    {
        sheets = new List<FrameworkElement>();
        var spec = CollectListSpec();

        if (!spec.HasText)
        {
            ShowValidationError("متن اتیکت را وارد کنید.");
            return false;
        }

        if (spec.SheetCount < 1)
        {
            ShowValidationError("تعداد برگ باید حداقل ۱ باشد.");
            return false;
        }

        if (spec.SheetCount > ListSheetSpec.HighestSheetCount)
        {
            ShowValidationError(
                $"حداکثر {Persian(ListSheetSpec.HighestSheetCount)} برگ در هر بار چاپ مجاز است.");
            return false;
        }

        // Every sheet of the run is the same, but the printer and the PDF each
        // need their own laid-out element per page.
        for (var page = 0; page < spec.PageCount; page++)
        {
            var sheet = new ListSheetPage();
            sheet.Apply(spec);
            Layout(sheet);
            sheets.Add(sheet);
        }

        return true;
    }

    private bool TryBuildJumboSheets(out List<FrameworkElement> sheets)
    {
        sheets = new List<FrameworkElement>();
        var spec = CollectSpec();

        if (string.IsNullOrWhiteSpace(spec.ProductCode))
        {
            ShowValidationError("کد کالا را وارد کنید.");
            return false;
        }

        if (spec.Count < 1)
        {
            ShowValidationError("تعداد شماره باید حداقل ۱ باشد.");
            return false;
        }

        if (spec.FirstNumber < 1)
        {
            ShowValidationError("شماره شروع باید حداقل ۱ باشد.");
            return false;
        }

        if (spec.LastNumber > TagSheetSpec.HighestNumber)
        {
            ShowValidationError(
                $"این تعداد، شماره‌ها را تا {Persian(spec.LastNumber)} می‌برد؛ حداکثر مجاز {Persian(TagSheetSpec.HighestNumber)} است.");
            return false;
        }

        for (var page = 0; page < spec.PageCount; page++)
        {
            var sheet = new TagSheetPage();
            sheet.Apply(spec, page);
            Layout(sheet);
            sheets.Add(sheet);
        }

        return true;
    }

    private static void Layout(FrameworkElement sheet)
    {
        sheet.Measure(new Size(sheet.Width, sheet.Height));
        sheet.Arrange(new Rect(0, 0, sheet.Width, sheet.Height));
        sheet.UpdateLayout();
    }

    private void Print_Click(object sender, RoutedEventArgs e)
    {
        if (!TryBuildSheets(out var sheets)) return;

        var dialog = new PrintDialog { UserPageRangeEnabled = false };
        TryRequestA5(dialog);

        if (dialog.ShowDialog() != true) return;

        try
        {
            var paginator = new SheetPaginator(
                sheets, new Size(dialog.PrintableAreaWidth, dialog.PrintableAreaHeight));

            dialog.PrintDocument(paginator, "اتیکت محصول");
            StatusText.Text = $"{Persian(sheets.Count)} برگ به چاپگر ارسال شد — {DateTime.Now:HH:mm:ss}";
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"خطا در چاپ اتیکت:\n{ex.Message}",
                "خطا",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    /// <summary>Preselects A5 paper where the printer offers it.</summary>
    private static void TryRequestA5(PrintDialog dialog)
    {
        try
        {
            var ticket = dialog.PrintTicket ?? new PrintTicket();
            ticket.PageMediaSize = new PageMediaSize(PageMediaSizeName.ISOA5);
            ticket.PageOrientation = PageOrientation.Portrait;
            dialog.PrintTicket = ticket;
        }
        catch (Exception)
        {
            // No A5 tray on this printer: the user picks the paper in the dialog
            // and each sheet is fitted to whatever they choose.
        }
    }

    private void ExportPdf_Click(object sender, RoutedEventArgs e)
    {
        if (!TryBuildSheets(out var sheets)) return;

        var dialog = new SaveFileDialog
        {
            Filter = "PDF Document (*.pdf)|*.pdf",
            FileName = SuggestedPdfName(),
            AddExtension = true,
            DefaultExt = ".pdf",
        };

        if (dialog.ShowDialog() != true) return;

        try
        {
            _pdfService.Export(sheets, dialog.FileName);
            StatusText.Text = $"فایل PDF ساخته شد: {Path.GetFileName(dialog.FileName)}";

            // Open it so the sheets can be checked and printed straight away.
            Process.Start(new ProcessStartInfo(dialog.FileName) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"خطا در ساخت فایل PDF:\n{ex.Message}",
                "خطا",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private string SuggestedPdfName()
    {
        var label = Kind == TagKind.List
            ? string.Join(" ", ListLines().Where(line => line.Length > 0))
            : ProductCodeBox.Text.Trim();

        foreach (var invalid in Path.GetInvalidFileNameChars())
            label = label.Replace(invalid, '-');

        return $"اتیکت {label}.pdf";
    }

    private void ShowValidationError(string message)
    {
        ValidationMessage.Text = message;
        ValidationMessage.Visibility = Visibility.Visible;
    }

    private void DigitsOnly_PreviewTextInput(object sender, TextCompositionEventArgs e) =>
        e.Handled = !e.Text.All(char.IsDigit);
}
