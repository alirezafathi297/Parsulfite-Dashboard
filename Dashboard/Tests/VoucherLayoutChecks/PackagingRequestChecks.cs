using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ParSulfiteDashboard.Controls;
using ParSulfiteDashboard.Services;
using ParSulfiteDashboard.Utils;
using ParSulfiteDashboard.Views;

internal static class PackagingRequestChecks
{
    public static (PackagingRequestView View, FrameworkElement PrintedPage) Run()
    {
        var view = new PackagingRequestView { Width = 1400, Height = 800 };
        view.Measure(new Size(view.Width, view.Height));
        view.Arrange(new Rect(0, 0, view.Width, view.Height));
        view.UpdateLayout();

        var editors = (ItemsControl)view.FindName("LineEditors");
        var preview = (PackagingRequestPage)view.FindName("RequestPreview");
        var rows = (ItemsControl)preview.FindName("RequestRows");
        var date = (PersianDatePicker)view.FindName("RequestDatePicker");
        var printedDate = (TextBlock)preview.FindName("DateText");
        var number = (TextBox)view.FindName("RequestNumberBox");
        var search = (TextBox)view.FindName("SupplySearchBox");
        var categoryFilter = (ComboBox)view.FindName("CategoryFilter");
        var options = (ListBox)view.FindName("SupplyList");
        var add = (Button)view.FindName("AddSupplyButton");
        Require(editors.Items.Count == 5 && rows.Items.Count == 5,
            "The entry and print preview must have the same five slots.");
        Require(options.Items.Count == 60 && options.SelectedIndex == -1 && !add.IsEnabled
            && number.Text == string.Empty && view.FindName("ProductionUnitBox") is null
            && view.FindName("RequiredDateBox") is null && view.FindName("RequiredTimeBox") is null,
            "A fresh request must show all 60 options, with no production-unit or requested-delivery inputs.");
        var yesterday = DateTime.Today.AddDays(-1);
        Require(date.SelectedDate == yesterday && printedDate.Text == PersianDate.Format(yesterday),
            "Yesterday must be suggested in both the date picker and the preview.");

        var editDate = (Button)date.FindName("EditDateButton");
        var dateOptions = (FrameworkElement)date.FindName("DateEditPanel");
        Click(editDate);
        Require(dateOptions.Visibility == Visibility.Visible, "The daily delivery date editor must open in the request.");
        var day = (ComboBox)date.FindName("DayBox");
        var dayChange = day.SelectedIndex == 0 ? 1 : -1;
        day.SelectedIndex += dayChange;
        var editedDate = yesterday.AddDays(dayChange);
        Click(editDate);
        Require(dateOptions.Visibility == Visibility.Collapsed && date.SelectedDate == editedDate
            && printedDate.Text == PersianDate.Format(editedDate) && number.Text == string.Empty,
            "Changing the day must update the request date and leave its number available for entry.");

        categoryFilter.SelectedValue = "متابی سولفیت";
        var metabisulfiteItems = options.Items.Cast<object>().Select(item => item.ToString()).ToArray();
        Require(categoryFilter.Text == "متابی سولفیت" && categoryFilter.Items.Count == 5
            && metabisulfiteItems.Length == 16
            && metabisulfiteItems.Contains("جامبوبگ دو سر قیف 85*85*120")
            && metabisulfiteItems.Contains("جامبوبگ دوسرقیف متابی سولفیت سدیم")
            && metabisulfiteItems.Contains("طاقه نایلون"),
            "One metabisulfite filter must cover the parent and both former subcategories.");
        search.Text = "آذربایجان";
        Require(options.Items.Count == 1 && options.Items[0].ToString() == "جامبوبگ دو سر قیف 85*85*120",
            "Searching the group by an original category name must find its item.");
        search.Clear();
        categoryFilter.SelectedIndex = 0;

        search.Text = "كيسه مادر";
        Require(options.Items.Count == 1, "Arabic keyboard spellings must match Persian names.");
        AddItem("کیسه مادر 3 کیلوگرمی");
        view.UpdateLayout();
        var editedLine = editors.Items[0];
        EntryBox(editedLine, "QuantityBox").Text = "۳۱";
        EntryBox(editedLine, "PackageCountBox").Text = "۲";
        EntryBox(editedLine, "LineCategoryBox").Text = "دسته نمونه";

        search.Text = "۷۰۱۱۱۰۰۰۰۷";
        Require(options.Items.Count == 1, "Persian digits must match the workbook's item codes.");
        categoryFilter.SelectedValue = "شوینده";
        Require(options.Items.Count == 0 && ((TextBlock)view.FindName("EmptyResults")).Visibility == Visibility.Visible,
            "The category filter must combine with the item search.");
        categoryFilter.SelectedIndex = 0;
        Require(options.Items.Count == 1, "Clearing the category filter must show the matching option again.");
        AddItem("جامبوبگ درب باز چاپی 105*105*160");
        search.Clear();
        AddItem("لفاف پودر لباسشویی دستی بلوئن 5 کیلوگرمی (صادراتی)");
        AddItem("جامبوبگ دوسرقیف متابی سولفیت سدیم");
        AddItem("جامبوبگ دو سر قیف 85*85*120");
        Require(!add.IsEnabled, "Adding items must stop after the five print slots are filled.");
        view.UpdateLayout();

        string[] catalogOrder =
        [
            "جامبوبگ درب باز چاپی 105*105*160",
            "جامبوبگ دو سر قیف 85*85*120",
            "جامبوبگ دوسرقیف متابی سولفیت سدیم",
            "لفاف پودر لباسشویی دستی بلوئن 5 کیلوگرمی (صادراتی)",
            "کیسه مادر 3 کیلوگرمی",
        ];
        Require(Descriptions(editors).SequenceEqual(catalogOrder) && Descriptions(rows).SequenceEqual(catalogOrder),
            "The selected rows and preview must follow the catalog order even when items are added out of order.");
        Require(ReferenceEquals(editors.Items[4], editedLine)
            && EntryBox(editedLine, "QuantityBox").Text == "۳۱"
            && EntryBox(editedLine, "PackageCountBox").Text == "۲"
            && EntryBox(editedLine, "LineCategoryBox").Text == "دسته نمونه",
            "Quantity, package count and category changes must stay with the item as its row moves.");

        var input = Descendants<TextBox>(editors).First(box => box.Name == "QuantityBox");
        var category = Descendants<TextBox>(editors).First(box => box.Name == "LineCategoryBox");
        Require(category.Text == "روانساز", "Adding an item must populate the row category from the workbook.");
        category.Text = "روانساز آزمایشی";
        input.Text = "۱۲۵";
        var values = Descendants<TextBlock>(rows).Select(block => block.Text).ToArray();
        Require(values.Contains("جامبوبگ درب باز چاپی 105*105*160") && values.Contains("7011100007") && values.Contains("۱۲۵"),
            "Picking an item and entering its quantity must immediately fill the corresponding print row.");
        Require(Descendants<PackagingItemText>(rows).First().Inlines.OfType<Run>()
                .Any(run => run.Text == "105*105*160" && run.FlowDirection == FlowDirection.LeftToRight),
            "The preview must render the workbook's dimensions in their original order.");
        Require(values.Contains("جامبوبگ دو سر قیف 85*85*120")
            && values.Contains("روانساز آزمایشی")
            && !((TextBlock)preview.FindName("InstructionText")).Text.Contains("تا تاریخ"),
            "Edited categories and the last slot must reach the preview with no requested-delivery text.");
        CheckTypography(preview);

        var print = (Button)view.FindName("PrintRequestButton");
        var validation = (TextBlock)view.FindName("ValidationMessage");
        input.Text = "۱٫۵";
        Click(print);
        Require(validation.Text.Contains("عدد صحیح") && validation.Text.Contains("ردیف ۱"),
            "An invalid quantity must report the current row number after reordering.");
        input.Text = "۱۲۵";
        Require(validation.Text == string.Empty, "Correcting a row must clear the validation message.");

        Require(view.FindName("ApprovedByBox") is null && view.FindName("ReceivedByBox") is null,
            "The signature controls must replace the text entry fields.");
        CheckSignatureLayout(preview);
        var approverOption = (ContentControl)view.FindName("ApprovedBySignature");
        var approverToggle = Descendants<Button>(approverOption).Single();
        var approverThumbnail = Descendants<Image>(approverOption).Single();
        var approverEmpty = Descendants<TextBlock>(approverOption).Single(block => block.Name == "EmptySignature");
        var approverInk = approverThumbnail.Source;
        Require(approverInk is not null && Equals(approverToggle.Content, "حذف امضا")
            && approverEmpty.Visibility == Visibility.Collapsed,
            "An included signature must show its thumbnail and a remove button.");
        Click(approverToggle);
        Require(((Image)preview.FindName("ApprovedByImage")).Source is null
            && ((Image)preview.FindName("ProductionSupervisorImage")).Source is not null
            && approverThumbnail.Source is null && approverEmpty.Visibility == Visibility.Visible
            && Equals(approverToggle.Content, "افزودن امضا"),
            "Removing one signature must show an empty thumbnail and remove only that signature from the preview.");

        var readHeader = typeof(PackagingRequestView).GetMethod("ReadHeader", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var createForPrint = typeof(PackagingRequestPage).GetMethod("CreateForPrint", BindingFlags.Static | BindingFlags.NonPublic)!;
        var lines = typeof(PackagingRequestView).GetField("_lines", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(view);
        var unsignedSheet = (PackagingRequestPage)createForPrint.Invoke(null, new[] { readHeader.Invoke(view, null), lines })!;
        Require(((Image)unsignedSheet.FindName("ApprovedByImage")).Source is null,
            "An unchecked signature must also be excluded from the print sheet.");
        Click(approverToggle);
        Require(ReferenceEquals(approverThumbnail.Source, approverInk)
            && Equals(approverToggle.Content, "حذف امضا") && approverEmpty.Visibility == Visibility.Collapsed
            && ReferenceEquals(((Image)preview.FindName("ApprovedByImage")).Source, approverInk),
            "Restoring a signature must put the same ink back in the thumbnail and preview.");
        var sheet = (PackagingRequestPage)createForPrint.Invoke(null, new[] { readHeader.Invoke(view, null), lines })!;
        var paper = new Size(793.70, 559.37);
        var document = DeliveryVoucherPrintLayout.CreateDocument(sheet, paper, new Rect(14, 14, 765, 530));
        var printedPage = document.DocumentPaginator.GetPage(0);
        Require(document.Pages.Count == 1 && printedPage.Size == paper,
            "A packaging request must print as a single landscape A5 page.");
        Require(((TextBlock)sheet.FindName("DateText")).Text == PersianDate.Format(editedDate),
            "The printed date must use the edited date from the picker.");
        Require(Descriptions(sheet).SequenceEqual(catalogOrder), "The A5 printout must follow the catalog order.");
        CheckTypography(sheet);
        CheckSignatureLayout(sheet);

        Click(Descendants<Button>(editors).Single(button => button.Tag == editors.Items[0]));
        view.UpdateLayout();
        Require(add.IsEnabled && Descriptions(rows).Take(4).SequenceEqual(catalogOrder.Skip(1))
            && string.IsNullOrEmpty(Descriptions(rows).Last())
            && EntryBox(editedLine, "QuantityBox").Text == "۳۱",
            "Removing a row must move the remaining rows up and leave the unused print slot at the end.");
        AddItem(catalogOrder[0]);
        view.UpdateLayout();
        Require(Descriptions(rows).SequenceEqual(catalogOrder) && EntryBox(editors.Items[0], "QuantityBox").Text == string.Empty,
            "Adding an item again must restore its place in the order with a fresh quantity.");
        EntryBox(editors.Items[0], "QuantityBox").Text = "۱۲۵";
        return (view, (FrameworkElement)printedPage.Visual);

        TextBox EntryBox(object line, string name) => Descendants<TextBox>(editors)
            .Single(box => ReferenceEquals(box.DataContext, line) && box.Name == name);

        void AddItem(string name)
        {
            options.SelectedItem = options.Items.Cast<object>().Single(item => item.ToString() == name);
            Require(add.IsEnabled, $"'{name}' must be available to add to the request.");
            Click(add);
        }
    }

    private static IEnumerable<string> Descriptions(DependencyObject parent) =>
        Descendants<PackagingItemText>(parent).Select(item => item.Description);

    private static void CheckSignatureLayout(PackagingRequestPage page)
    {
        var frame = (FrameworkElement)page.FindName("FormFrame");
        var supervisor = SignatureBounds("ProductionSupervisor", "receiver", new Rect(575, 78, 95, 94));
        var approver = SignatureBounds("ApprovedBy", "approver", new Rect(109, 72, 114, 96));
        var deliverer = SignatureBounds("DeliveredBy", "deliverer", new Rect(546, 354, 147, 81));
        var receiver = SignatureBounds("ReceivedBy", "receiver", new Rect(330, 359, 87, 97));
        var warehouse = SignatureBounds("WarehouseSupervisor", "deliverer", new Rect(99, 348, 146, 75));
        var headings = (FrameworkElement)page.FindName("ColumnHeadings");
        var rows = (ItemsControl)page.FindName("RequestRows");
        var instructions = (FrameworkElement)page.FindName("InstructionText");
        var tableTop = headings.TranslatePoint(new Point(), frame).Y;
        var tableBottom = rows.TranslatePoint(new Point(0, rows.ActualHeight), frame).Y;
        var lastRowTop = tableBottom - rows.ActualHeight / rows.Items.Count;
        var instructionsBottom = instructions.TranslatePoint(new Point(0, instructions.ActualHeight), frame).Y;

        Require(new[] { approver, supervisor }.All(ink => ink.Top < instructionsBottom && ink.Bottom < tableTop),
            "The two upper signatures must reach into the instructions and end above the table.");
        Require(new[] { warehouse, receiver, deliverer }.All(ink => ink.Top >= lastRowTop - 2
            && ink.Top < tableBottom && ink.Bottom > tableBottom),
            "The three lower signatures must cross from the last item row into the footer.");

        Rect SignatureBounds(string role, string scanName, Rect expected)
        {
            var image = (Image)page.FindName(role + "Image");
            var caption = (FrameworkElement)page.FindName(role + "Caption");
            var asset = $"signature-packaging-{scanName}.png";
            var signature = (BitmapSource)image.Source;
            var scan = new BitmapImage(new Uri($"pack://application:,,,/ParSulfiteDashboard;component/Assets/{asset}"));
            Require(signature.Format == PixelFormats.Bgra32 && signature.PixelWidth == scan.PixelWidth
                && signature.PixelHeight == scan.PixelHeight && image.ActualHeight > 30,
                $"The source signature {asset} must be visible in the correct slot.");

            var gray = new FormatConvertedBitmap(scan, PixelFormats.Gray8, null, 0);
            var original = new byte[scan.PixelWidth * scan.PixelHeight];
            gray.CopyPixels(original, scan.PixelWidth, 0);
            var displayed = new byte[original.Length * 4];
            signature.CopyPixels(displayed, scan.PixelWidth * 4, 0);
            Require(original.Contains((byte)255) && original.Any(tone => tone < 50)
                && original.Select((tone, index) => displayed[index * 4 + 3] == 255 - tone).All(matches => matches),
                $"The background of {asset} must be transparent and the original ink pixels must be preserved.");

            var toFrame = image.TransformToVisual(frame);
            var ink = Rect.Empty;
            for (var pixel = 0; pixel < original.Length; pixel++)
            {
                if (original[pixel] < 110)
                    ink.Union(toFrame.Transform(new Point(pixel % scan.PixelWidth, pixel / scan.PixelWidth)));
            }
            Require((ink.TopLeft - expected.TopLeft).Length < 2 && (ink.BottomRight - expected.BottomRight).Length < 2,
                $"The {role} ink must match its size and placement in the reference photo.");

            var captionCenter = caption.TranslatePoint(new Point(caption.ActualWidth / 2, caption.ActualHeight / 2), frame);
            Require(ink.Contains(captionCenter), $"The {role} signature must overlap its printed role.");
            return ink;
        }
    }

    private static void CheckTypography(PackagingRequestPage page)
    {
        var text = Descendants<TextBlock>(page).ToArray();
        CheckFont("فرم درخواست ملزومات بسته بندی از انبار", "B Zar", 16);
        CheckFont("تعداد بسته", "B Zar", 12);
        CheckFont("۱۲۵", "B Zar", 18);
        CheckFont("جامبوبگ درب باز چاپی 105*105*160", "Arial", 10);
        CheckFont("لفاف پودر لباسشویی دستی بلوئن 5 کیلوگرمی (صادراتی)", "Arial", 9);
        CheckFont("7011100007", "B Roya", 10);
        CheckFont("کیسه مادر 3 کیلوگرمی", "B Roya", 12);
        CheckFont("7011300023", "B Roya", 11);
        Require(text.Any(block => block.Text == "دسته") && !text.Any(block => block.Text == "Lab.No"),
            "The printed column must use the worksheet category.");
        var coloredItem = text.OfType<PackagingItemText>().Single(block => block.Description == "جامبوبگ درب باز چاپی 105*105*160");
        Require(coloredItem.Parent is Border { Background: SolidColorBrush fill } && fill.Color == Color.FromRgb(153, 255, 204),
            "The item's green workbook fill must carry through to the preview and print sheet.");
        Require(coloredItem.FlowDirection == FlowDirection.RightToLeft && coloredItem.TextAlignment == TextAlignment.Left,
            "The description must be aligned to the right edge of its right-to-left cell.");
        Require(text.Any(block => block.Text == "متابی آذربایجان")
            && text.Single(block => block.Text == "متابی اروندی").Foreground is SolidColorBrush foreground && foreground.Color == Colors.Red,
            "The grouped items must retain their original category labels and colors in the request.");

        var quantity = text.Single(block => block.Text == "۱۲۵");
        var quantityCell = Descendants<Viewbox>(page).Single(cell => cell.Child == quantity);
        var quantityScale = quantity.TransformToAncestor(quantityCell).TransformBounds(new Rect(0, 0, 1, 1));
        Require(Math.Abs(quantityScale.Height - 1) < 0.01, "A typical quantity must fit at its full 18 pt size.");

        void CheckFont(string value, string family, double points)
        {
            var block = text.Single(candidate => (candidate is PackagingItemText item ? item.Description : candidate.Text) == value);
            var face = new Typeface(block.FontFamily, block.FontStyle, block.FontWeight, block.FontStretch);
            var resolved = face.TryGetGlyphTypeface(out var glyph);
            Require(Math.Abs(block.FontSize - points * 96 / 72) < 0.01
                && block.FontWeight == FontWeights.Normal
                && resolved && glyph.FamilyNames.Values.Contains(family),
                $"'{value}' must use the workbook's {family} {points} pt regular font.");
            if (family == "B Roya")
                Require(resolved && glyph.FontUri.OriginalString.Contains(";component/Assets/Fonts/", StringComparison.OrdinalIgnoreCase),
                    "B Roya must load from the dashboard's bundled fonts.");
        }
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            if (child is T match) yield return match;
            foreach (var descendant in Descendants<T>(child)) yield return descendant;
        }
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
