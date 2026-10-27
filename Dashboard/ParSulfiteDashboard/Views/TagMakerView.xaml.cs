using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Microsoft.Win32;
using ParSulfiteDashboard.Controls;
using ParSulfiteDashboard.Models;
using ParSulfiteDashboard.Services;
using ParSulfiteDashboard.Utils;

namespace ParSulfiteDashboard.Views;

/// <summary>
/// Builds a run of product tags (اتیکت) — shared lines, shift and number range —
/// then prints the sheets or saves them as PDF. Six tags to an A5 sheet, as in
/// the company's Word template.
/// </summary>
public partial class TagMakerView : UserControl
{
    private readonly RunHistoryStore _runStore = new();
    private readonly PdfExportService _pdfService = new();

    /// <summary>
    /// True until the constructor finishes. Property values set in XAML — the
    /// checkbox's IsChecked="True" — raise their change events part-way through
    /// InitializeComponent, when the controls declared below them do not exist
    /// yet and a preview refresh would throw.
    /// </summary>
    private bool _isInitializing = true;

    /// <summary>Set while prefill writes a whole formful of fields at once.</summary>
    private bool _isPrefilling;

    private int _previewPageIndex;

    private double _zoomLevel = 1.0;
    private bool _isSettingZoomBox;
    private const double ZoomStep = 0.1;
    private const double MinZoom = 0.5;
    private const double MaxZoom = 3.0;

    public TagMakerView()
    {
        InitializeComponent();

        // Printed as Latin digits, so the picker shows them that way too.
        ShiftBox.ItemsSource = new[] { "1", "2", "3" };
        ShiftBox.SelectedIndex = 0;

        FragranceBox.ItemsSource = TagSheetSpec.FragranceOptions;
        FragranceBox.SelectedIndex = 0;

        LabelGranuleOptions();
        LabelWeightOptions();

        PrepareHistoryFlyout();

        // Everything from here on works on controls the XAML has finished
        // building, so the change events they raise are safe to run.
        _isInitializing = false;

        var last = _runStore.Last;
        if (last is null) StartFresh();
        else ApplyRun(last, continueNumbering: true);
    }

    /// <summary>The opening form on a machine that has never printed anything.</summary>
    private void StartFresh()
    {
        _isPrefilling = true;
        try
        {
            DateBox.Text = PersianDate.FormatMonthDay(DateTime.Today);
            FirstNumberBox.Text = "1";
            CountBox.Text = TagSheetSpec.CellsPerPage.ToString();
            SheetCountBox.Text = "1";
        }
        finally
        {
            _isPrefilling = false;
        }

        ApplyFormLayout(ListSheetSpec.DefaultLinesPerSheet);
    }

    /// <summary>
    /// Puts a recorded run back in the form — its shared lines, its layout and
    /// its numbering. Everything stays editable; this only saves the retyping.
    /// </summary>
    /// <param name="continueNumbering">
    /// Set when the app is opening on the last run printed, where what is wanted
    /// is the next unused number. A run picked out of the history keeps the
    /// numbers it was printed with, so it can go out again exactly as it was.
    /// </param>
    private void ApplyRun(TagRunRecord run, bool continueNumbering)
    {
        _isPrefilling = true;
        try
        {
            ApplySharedLines(run);

            FirstNumberBox.Text = FirstNumberFor(run, continueNumbering).ToString();
            CountBox.Text = Math.Max(run.Count, 1).ToString();
            RepeatNumberBox.IsChecked = run.RepeatNumberAcrossRow;
            CutOrderBox.IsChecked = run.OrderForCutting;

            ApplyListLines(run.ListLines);
            SheetCountBox.Text = Math.Max(run.SheetCount, 1).ToString();
            ListKindButton.IsChecked = run.Kind == TagKind.List;
            JumboKindButton.IsChecked = run.Kind != TagKind.List;
        }
        finally
        {
            _isPrefilling = false;
        }

        ApplyFormLayout(run.LinesPerSheet);
    }

    private static int FirstNumberFor(TagRunRecord run, bool continueNumbering)
    {
        if (!continueNumbering) return Math.Max(run.FirstNumber, 1);

        // The number is a position within a batch, which the template keeps to
        // at most two digits, so a run that ended at 99 starts over at 1.
        var next = run.LastNumber + 1;
        return next > TagSheetSpec.HighestNumber ? 1 : next;
    }

    /// <summary>
    /// Brings the form round to what the fields now say — which card is showing,
    /// how many label lines have boxes, and which sheet splits are on offer for
    /// them — then draws the run.
    /// </summary>
    private void ApplyFormLayout(int wantedLinesPerSheet)
    {
        ApplyListLineCount();
        ApplyKindVisibility();

        // After ApplyListLineCount, which is what refills the picker for the
        // label's height; the wanted split only exists in it once it has.
        LinesPerSheetBox.SelectedItem = ListSheetSpec.NearestLineCount(wantedLinesPerSheet, LinesPerTag);

        _previewPageIndex = 0;
        RefreshPreview();
    }

    /// <summary>Every line a run's tags share — the four printed ones and the comment.</summary>
    private void ApplySharedLines(TagRunRecord run)
    {
        ProductCodeBox.Text = run.ProductCode;
        LabNoBox.Text = run.LabNo;
        DateBox.Text = run.Date;
        ShiftBox.SelectedItem = (ShiftBox.ItemsSource as IEnumerable<string>)
            ?.FirstOrDefault(shift => shift == run.Shift) ?? ShiftBox.SelectedItem;
        ApplyWeight(run.Weight);

        IncludeCommentBox.IsChecked = run.IncludeComment;
        CutGuidesBox.IsChecked = run.CutGuides;
        ApplyGranuleOption(run.ColourGranule, run.Needle);
        FragranceBox.SelectedItem = TagSheetSpec.FragranceOptions
            .FirstOrDefault(option => option == run.Fragrance) ?? FragranceBox.SelectedItem;
    }

    /// <summary>
    /// Puts a remembered label back in its boxes and ticks the matching line
    /// count. A record saved before the label could be more than one line has a
    /// single entry, which lands on «یک خط» exactly as it was printed.
    /// </summary>
    private void ApplyListLines(IReadOnlyList<string> lines)
    {
        ListLine1Box.Text = lines.Count > 0 ? lines[0] : string.Empty;
        ListLine2Box.Text = lines.Count > 1 ? lines[1] : string.Empty;
        ListLine3Box.Text = lines.Count > 2 ? lines[2] : string.Empty;

        OneLineButton.IsChecked = lines.Count <= 1;
        TwoLineButton.IsChecked = lines.Count == 2;
        ThreeLineButton.IsChecked = lines.Count >= 3;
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

    private void ZoomIn_Click(object sender, RoutedEventArgs e) => SetZoom(_zoomLevel + ZoomStep);

    private void ZoomOut_Click(object sender, RoutedEventArgs e) => SetZoom(_zoomLevel - ZoomStep);

    /// <summary>Live zoom-as-you-type: applies on every keystroke, but only
    /// while the box holds a value the user could plausibly still be typing
    /// (an out-of-range or incomplete number is left alone until it commits).</summary>
    private void ZoomLevelBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        // Fires once for the Text="100" default during InitializeComponent,
        // before PreviewScale2 (declared later in the tree) exists yet.
        if (_isInitializing || _isSettingZoomBox) return;
        if (!int.TryParse(PersianDigits.ToLatin(ZoomLevelBox.Text.Trim()), out var percent)) return;

        _zoomLevel = Math.Clamp(percent / 100.0, MinZoom, MaxZoom);
        PreviewScale2.ScaleX = _zoomLevel;
        PreviewScale2.ScaleY = _zoomLevel;
    }

    /// <summary>Once the user is done editing, normalise the box back to the
    /// clamped, rounded value actually applied (e.g. "9000" becomes "300").</summary>
    private void ZoomLevelBox_LostFocus(object sender, RoutedEventArgs e) => ApplyZoom();

    private void SetZoom(double level)
    {
        _zoomLevel = Math.Clamp(level, MinZoom, MaxZoom);
        ApplyZoom();
    }

    private void ApplyZoom()
    {
        PreviewScale2.ScaleX = _zoomLevel;
        PreviewScale2.ScaleY = _zoomLevel;

        _isSettingZoomBox = true;
        ZoomLevelBox.Text = ((int)Math.Round(_zoomLevel * 100)).ToString();
        _isSettingZoomBox = false;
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
        PaperNoticeBorder.ToolTip = spec.Paper == PaperColour.White
            ? null
            : "رنگ فقط در پیش‌نمایش دیده می‌شود؛ اتیکت‌ها بدون پس‌زمینه چاپ می‌شوند.";

        PageIndicatorText.Text =
            $"صفحه {Persian(_previewPageIndex + 1)} از {Persian(spec.PageCount)}";
        PreviousPageButton.IsEnabled = _previewPageIndex > 0;
        NextPageButton.IsEnabled = _previewPageIndex < spec.PageCount - 1;

        CommentPreviewText.Text = spec.Comment.Length == 0
            ? "بدون توضیحات"
            : spec.Comment;

        RunSummaryText.Text = spec.Count < 1
            ? "تعداد شماره باید حداقل ۱ باشد."
            : $"{Persian(spec.Count)} شماره از {Persian(spec.FirstNumber)} تا " +
              $"{Persian(spec.LastNumber)} — در مجموع {Persian(spec.TotalTags)} اتیکت " +
              $"روی {Persian(spec.PageCount)} برگ A5." + CutOrderNote(spec);
    }

    /// <summary>
    /// The cut the numbering was laid out for, spelled out under the run: the
    /// order only comes right if the sheets are cut this way and in one block.
    /// </summary>
    private static string CutOrderNote(TagSheetSpec spec)
    {
        if (!spec.OrderForCutting) return string.Empty;

        var note = $" شماره‌ها برای برش چیده شده: هر {Persian(spec.PageCount)} برگ را به ترتیب روی هم " +
                   "بگذارید، از خط عمودی ببرید، دستهٔ چپ را روی دستهٔ راست بگذارید و بعد دو برش افقی بزنید.";

        // Two tags to a number stop sharing a row past the first sheet, which
        // looks like a mistake on the sheet until it is said why.
        if (spec.RepeatNumberAcrossRow && spec.PageCount > 1)
            note += " دو اتیکت هر شماره روی برگ کنار هم نیست، ولی بعد از برش پشت سر هم قرار می‌گیرد.";

        return note;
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
        CutGuides = CutGuidesWanted,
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
        Weight = SelectedWeight,
        Comment = BuildComment(),
        // No comment means no fragrance was chosen for this run, so it goes on
        // plain white whatever the picker happens to be left showing.
        Paper = CommentWanted ? TagSheetSpec.PaperFor(SelectedFragrance) : PaperColour.White,
        FirstNumber = ParseOr(FirstNumberBox.Text, 1),
        Count = ParseOr(CountBox.Text, 0),
        RepeatNumberAcrossRow = RepeatNumberBox.IsChecked == true,
        OrderForCutting = CutOrderBox.IsChecked == true,
        CutGuides = CutGuidesWanted,
    };

    private bool CommentWanted => IncludeCommentBox.IsChecked == true;

    private bool CutGuidesWanted => CutGuidesBox.IsChecked == true;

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
        NoGranuleButton.Content = GranuleOptionLabel(false, false);
        NoGranuleNeedleButton.Content = GranuleOptionLabel(false, true);
        GranuleButton.Content = GranuleOptionLabel(true, false);
        GranuleNeedleButton.Content = GranuleOptionLabel(true, true);
    }

    /// <summary>
    /// "بدون دانه رنگی" and "با دانه رنگی" fit a quarter-width column on one
    /// line as-is. Only the نیدل variants are long enough to need a second
    /// line, split at the « و » — e.g. "بدون دانه رنگی" / "و با نیدل".
    /// </summary>
    private static TextBlock GranuleOptionLabel(bool colourGranule, bool needle)
    {
        var text = TagSheetSpec.GranuleAndNeedle(colourGranule, needle);
        var block = new TextBlock { TextAlignment = TextAlignment.Center };

        var andIndex = needle ? text.IndexOf(" و ", StringComparison.Ordinal) : -1;

        if (andIndex < 0)
        {
            block.Inlines.Add(new Run(text));
        }
        else
        {
            block.Inlines.Add(new Run(text[..andIndex]));
            block.Inlines.Add(new LineBreak());
            block.Inlines.Add(new Run(text[andIndex..].TrimStart()));
        }

        return block;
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

    /// <summary>The bag weight ticked for the date/shift line, or empty for none.</summary>
    private string SelectedWeight =>
        ThreeKgBox.IsChecked == true ? TagSheetSpec.ThreeKilograms
        : FiveKgBox.IsChecked == true ? TagSheetSpec.FiveKilograms
        : string.Empty;

    /// <summary>
    /// A tag carries one weight, so ticking either box clears the other. The
    /// clearing raises its own Unchecked refresh; this one draws the result.
    /// </summary>
    private void Weight_Checked(object sender, RoutedEventArgs e)
    {
        var other = sender == ThreeKgBox ? FiveKgBox : ThreeKgBox;
        other.IsChecked = false;

        RefreshPreview();
    }

    /// <summary>
    /// Labels the two weight boxes with exactly what the tag prints. In a Latin
    /// font of their own: the Persian families draw ASCII digits as Persian
    /// ones, and "3KG" would come out as «۳KG».
    /// </summary>
    private void LabelWeightOptions()
    {
        ThreeKgBox.Content = WeightLabel(TagSheetSpec.ThreeKilograms);
        FiveKgBox.Content = WeightLabel(TagSheetSpec.FiveKilograms);
    }

    private static TextBlock WeightLabel(string weight) => new()
    {
        Text = weight,
        FontFamily = new FontFamily("Segoe UI,Tahoma,Arial"),
        FlowDirection = FlowDirection.LeftToRight,
        Margin = new Thickness(6, 0, 0, 0),
    };

    /// <summary>Ticks the box for a remembered weight; anything else leaves both clear.</summary>
    private void ApplyWeight(string weight)
    {
        ThreeKgBox.IsChecked = weight == TagSheetSpec.ThreeKilograms;
        FiveKgBox.IsChecked = weight == TagSheetSpec.FiveKilograms;
    }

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

    /// <summary>How long the island stays up at full opacity before it leaves.</summary>
    private static readonly TimeSpan StatusHold = TimeSpan.FromSeconds(4);

    private static readonly TimeSpan StatusRise = TimeSpan.FromSeconds(0.22);
    private static readonly TimeSpan StatusLeave = TimeSpan.FromSeconds(0.5);

    /// <summary>Kept so a second message can cut the first one's run short.</summary>
    private Storyboard? _statusRun;

    /// <summary>
    /// Floats a message over the foot of the preview for a few seconds and then
    /// takes it away again. It is only ever an acknowledgement — that the sheets
    /// went to the printer, that the PDF was written — so it says its piece and
    /// leaves rather than holding a line of the window for the rest of the day.
    /// Anything that must be read and answered is a dialog, not this.
    /// </summary>
    private void SetStatus(string text)
    {
        StatusText.Text = text;
        StatusToast.Visibility = Visibility.Visible;

        // A message arriving while one is still up replaces it and gets its own
        // full run, rather than inheriting whatever was left of the first.
        _statusRun?.Stop(this);
        _statusRun = BuildStatusRun();
        _statusRun.Begin(this, true);
    }

    /// <summary>
    /// Rises into place, holds, then fades back down — one storyboard so the two
    /// halves of the movement can never come apart.
    /// </summary>
    private Storyboard BuildStatusRun()
    {
        var gone = StatusHold + StatusLeave;

        var fade = new DoubleAnimationUsingKeyFrames();
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(StatusRise)));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(StatusHold)));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(gone)));
        Storyboard.SetTarget(fade, StatusToast);
        Storyboard.SetTargetProperty(fade, new PropertyPath(OpacityProperty));

        var slide = new DoubleAnimationUsingKeyFrames();
        slide.KeyFrames.Add(new LinearDoubleKeyFrame(14, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        slide.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(StatusRise))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        });
        slide.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(StatusHold)));
        slide.KeyFrames.Add(new LinearDoubleKeyFrame(10, KeyTime.FromTimeSpan(gone)));
        Storyboard.SetTarget(slide, StatusToastSlide);
        Storyboard.SetTargetProperty(slide, new PropertyPath(TranslateTransform.YProperty));

        var run = new Storyboard();
        run.Children.Add(fade);
        run.Children.Add(slide);

        // Collapsed rather than left at zero opacity, so a spent message is out
        // of the tree entirely and not an invisible pane over the sheet.
        run.Completed += (_, _) => StatusToast.Visibility = Visibility.Collapsed;

        return run;
    }

    private Storyboard? _historyOpen;
    private Storyboard? _historyClose;

    private bool _isHistoryOpen;

    /// <summary>
    /// Takes the two flyout storyboards out of the resources once, and hangs the
    /// closing one's tidy-up on it there — attached here rather than at every
    /// close, where it would stack up a handler a click.
    /// </summary>
    private void PrepareHistoryFlyout()
    {
        _historyOpen = (Storyboard)FindResource("HistoryOpen");
        _historyClose = (Storyboard)FindResource("HistoryClose");

        // Collapsed rather than left transparent, so a shut panel is out of the
        // tree entirely and not an invisible pane over the form. Guarded: a
        // reopen during the fade-out has to win over the fade it interrupted.
        _historyClose.Completed += (_, _) =>
        {
            if (!_isHistoryOpen) HistoryOverlay.Visibility = Visibility.Collapsed;
        };
    }

    private void History_Click(object sender, RoutedEventArgs e)
    {
        if (_isHistoryOpen) CloseHistory();
        else OpenHistory();
    }

    private void OpenHistory()
    {
        FillHistory();

        _isHistoryOpen = true;
        HistoryOverlay.Visibility = Visibility.Visible;

        _historyClose?.Stop(this);
        _historyOpen?.Begin(this, true);
    }

    private void CloseHistory()
    {
        if (!_isHistoryOpen) return;

        _isHistoryOpen = false;

        _historyOpen?.Stop(this);
        _historyClose?.Begin(this, true);
    }

    /// <summary>
    /// Fills the panel from the store, newest first. Read fresh at every open:
    /// the list is short, and it is the printing that changes it.
    /// </summary>
    private void FillHistory()
    {
        var entries = _runStore.Runs.Select(RunHistoryEntry.From).ToList();

        // An unanswered question never carries over — into the next time the
        // panel is opened, or past the clearing that answered it.
        AskToClearHistory(false);

        HistoryList.ItemsSource = entries;
        HistoryEmptyText.Visibility = entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ClearHistoryButton.IsEnabled = entries.Count > 0;
        HistoryCountText.Text = entries.Count == 0
            ? string.Empty
            : $"{Persian(entries.Count)} چاپ اخیر";
    }

    /// <summary>
    /// A row puts its run back in the form as it went out — the same lines, the
    /// same numbers — ready to be printed again or edited into the next one.
    /// </summary>
    private void HistoryRow_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: RunHistoryEntry entry }) return;

        ApplyRun(entry.Run, continueNumbering: false);
        CloseHistory();
        SetStatus($"«{entry.Title}» از تاریخچه بازیابی شد");
    }

    /// <summary>
    /// Asks in the foot of the panel itself. The question is put where the
    /// button was, so the list it is about stays on screen behind it.
    /// </summary>
    private void ClearHistory_Click(object sender, RoutedEventArgs e) => AskToClearHistory(true);

    private void ClearHistoryCancel_Click(object sender, RoutedEventArgs e) => AskToClearHistory(false);

    private void ClearHistoryConfirm_Click(object sender, RoutedEventArgs e)
    {
        _runStore.Clear();
        FillHistory();
    }

    private void AskToClearHistory(bool asking)
    {
        HistoryConfirm.Visibility = asking ? Visibility.Visible : Visibility.Collapsed;
        HistoryFooter.Visibility = asking ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>Anywhere outside the panel dismisses it, as the start menu does.</summary>
    private void HistoryScrim_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => CloseHistory();

    private void View_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || !_isHistoryOpen) return;

        CloseHistory();
        e.Handled = true;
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
            RememberRun(RunOutput.Printer, sheets.Count);
            SetStatus($"{Persian(sheets.Count)} برگ به چاپگر ارسال شد — {DateTime.Now:HH:mm:ss}");
        }
        catch (Exception ex)
        {
            ShowError($"خطا در چاپ اتیکت:\n{ex.Message}");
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
            RememberRun(RunOutput.Pdf, sheets.Count);
            SetStatus($"فایل PDF ساخته شد: {Path.GetFileName(dialog.FileName)}");

            // Open it so the sheets can be checked and printed straight away.
            Process.Start(new ProcessStartInfo(dialog.FileName) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowError($"خطا در ساخت فایل PDF:\n{ex.Message}");
        }
    }

    /// <summary>
    /// Files the run that just went out, so the next session opens on it and on
    /// the number after it, and the history panel can offer it back.
    /// </summary>
    private void RememberRun(RunOutput output, int sheets)
    {
        var record = new TagRunRecord
        {
            Output = output,
            Sheets = sheets,
            Kind = Kind,
            ListLines = ListLines().ToList(),
            LinesPerSheet = LinesPerSheetBox.SelectedItem as int? ?? ListSheetSpec.DefaultLinesPerSheet,
            SheetCount = ParseOr(SheetCountBox.Text, 1),
            ProductCode = ProductCodeBox.Text.Trim(),
            LabNo = LabNoBox.Text.Trim(),
            Date = DateBox.Text.Trim(),
            Shift = ShiftBox.SelectedItem as string ?? string.Empty,
            Weight = SelectedWeight,
            IncludeComment = CommentWanted,
            CutGuides = CutGuidesWanted,
            ColourGranule = ColourGranule,
            Needle = Needle,
            Fragrance = FragranceBox.SelectedItem as string ?? string.Empty,
            FirstNumber = ParseOr(FirstNumberBox.Text, 1),
            Count = ParseOr(CountBox.Text, 0),
            RepeatNumberAcrossRow = RepeatNumberBox.IsChecked == true,
            OrderForCutting = CutOrderBox.IsChecked == true,
        };

        _runStore.Record(record);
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

    /// <summary>
    /// Owned by the shell window where there is one, so the dialog is modal to
    /// the app rather than a loose box the window can be brought up over. As a
    /// page rather than a window of its own, this control has no owner until it
    /// is in the tree.
    /// </summary>
    private void ShowError(string message)
    {
        var owner = Window.GetWindow(this);

        if (owner is null)
            MessageBox.Show(message, "خطا", MessageBoxButton.OK, MessageBoxImage.Error);
        else
            MessageBox.Show(owner, message, "خطا", MessageBoxButton.OK, MessageBoxImage.Error);
    }

    private void DigitsOnly_PreviewTextInput(object sender, TextCompositionEventArgs e) =>
        e.Handled = !e.Text.All(char.IsDigit);
}
