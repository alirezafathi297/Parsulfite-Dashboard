using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using ParSulfiteDashboard.Controls;
using ParSulfiteDashboard.Models;
using ParSulfiteDashboard.Services;
using ParSulfiteDashboard.Utils;
using ParSulfiteDashboard.Views;

internal static class MaterialRequestChecks
{
    public static (FrameworkElement View, MaterialRequest Request) Run()
    {
        var store = DeliveryTestData.Store(new DeliveryReport
        {
            Category = ProductCategory.Ravansaz, ReportDate = DateTime.Today, Number = 82,
        });
        var view = new MaterialRequestView(store);
        var preview = (MaterialRequestPage)view.FindName("RequestPreview");
        Require(Request(view).Category == ProductCategory.Ravansaz && Request(view).Lines.Count == 0
            && Request(view).Number == "۸۲" && Request(view).DateText == PersianDate.Format(DateTime.Today)
            && ((ItemsControl)preview.FindName("RequestRows")).Items.Count == 5,
            "A new material request must show today's report number and the workbook's five rows.");
        Box(view, "RequestNumberBox").Text = "۱۲۳";
        Box(view, "ReceivedByBox").Text = "واحد تولید";
        Box(view, "ProductionSupervisorBox").Text = "سرپرست نمونه";
        Box(view, "ApprovedByBox").Text = "تأیید نمونه";
        Box(view, "RequiredDateBox").Text = "۱۴۰۵/۰۸/۱۵";
        Box(view, "RequiredTimeBox").Text = "۱۴:۳۰";
        Box(view, "MaterialNameBox").Text = "ماده اولیه نمونه";
        Box(view, "MaterialCodeBox").Text = "RM-01";
        Box(view, "MaterialSpecificationBox").Text = "R:2 P:38";
        Box(view, "MaterialLabNoBox").Text = "۸۵";
        Box(view, "MaterialQuantityBox").Text = "۲";
        Box(view, "MaterialWeightBox").Text = "۱۲٫۵";
        ((ComboBox)view.FindName("MaterialPackagingBox")).Text = "جامبو فله ای";
        var request = Request(view);
        Require(request.Lines.Single().WeightKg == 12.5m && request.Lines.Single().Quantity == 2
            && request.Lines.Single().LabNo == "۸۵" && request.Lines.Single().Specification == "R:2 P:38"
            && request.Lines.Single().Packaging == "جامبو فله ای"
            && ((TextBlock)preview.FindName("RequestNumberText")).Text == "۱۲۳"
            && ((Run)preview.FindName("ReceivedByName")).Text == "واحد تولید"
            && ((Run)preview.FindName("ProductionSupervisorName")).Text == "سرپرست نمونه"
            && ((Run)preview.FindName("ApprovedByName")).Text == "تأیید نمونه"
            && ((TextBlock)preview.FindName("RequestInstructionText")).Text.Contains("۱۴۰۵/۰۸/۱۵")
            && ((TextBlock)preview.FindName("RequestInstructionText")).Text.Contains("۱۴:۳۰"),
            "All workbook fields, decimal weight, package count, packaging, specification, Lab.No and deadlines must reach the live preview.");
        Click(view, "AddMaterialButton");
        var first = Request(view).Lines.Single();
        Require(first.WeightKg == 12.5m && Box(view, "MaterialNameBox").Text.Length == 0,
            "Adding a material must keep it once and clear the entry fields.");

        Invoke(view, "EditMaterial_Click", first);
        Box(view, "MaterialWeightBox").Text = "۲۰";
        Invoke(view, "EditMaterial_Click", first);
        Require(Request(view).Lines.Single().WeightKg == 20,
            "Editing or clicking an already edited row must not duplicate it or discard unfinished changes.");
        Tab(view, "RequestShooyandeTab");
        Require(Request(view).Lines.Count == 0 && Box(view, "RequestNumberBox").Text == "۸۲",
            "The detergent request must have a separate empty draft and header.");
        Box(view, "MaterialNameBox").Text = "ماده شوینده نمونه";
        Box(view, "MaterialWeightBox").Text = "٣٫٥";
        Tab(view, "RequestMetabisulfiteTab");
        Require(Request(view).Category == ProductCategory.Metabisulfite && Request(view).Lines.Count == 0
            && ((TextBlock)preview.FindName("RequestInstructionText")).Text.Contains("متابی سولفیت")
            && ((ComboBox)view.FindName("RequestCategoryBox")).SelectedIndex == 2,
            "The third request type must have its own form and appear on the preview.");
        Tab(view, "RequestRavansazTab");
        Require(Box(view, "RequestNumberBox").Text == "۱۲۳" && Request(view).Lines.Single().WeightKg == 20
            && Box(view, "RequiredTimeBox").Text == "۱۴:۳۰"
            && ((FrameworkElement)view.FindName("CancelMaterialEditButton")).Visibility == Visibility.Visible,
            "Switching types must restore the header and unfinished row edit.");
        Click(view, "CancelMaterialEditButton");
        Require(Request(view).Lines.Single().WeightKg == 12.5m,
            "Cancelling a row edit must restore the original request line.");
        Tab(view, "RequestShooyandeTab");
        Require(Request(view).Lines.Single().WeightKg == 3.5m && Request(view).Lines.Single().Quantity == 0
            && Box(view, "MaterialNameBox").Text == "ماده شوینده نمونه",
            "An unadded entry and Arabic-Indic decimal input must survive type switching.");
        Click(view, "AddMaterialButton");
        Tab(view, "RequestRavansazTab");
        Invoke(view, "EditMaterial_Click", first);
        Box(view, "MaterialWeightBox").Text = "۲۰";
        Click(view, "AddMaterialButton");
        Require(Request(view).Lines.Single().WeightKg == 20 && Request(view).Lines.Single().Id == first.Id,
            "Saving an edit must replace its original row while preserving its identity.");

        Box(view, "MaterialNameBox").Text = "مقدار نامعتبر";
        Box(view, "MaterialWeightBox").Text = "-۲";
        Click(view, "AddMaterialButton");
        Require(((ItemsControl)view.FindName("MaterialLinesList")).Items.Count == 1
            && ((FrameworkElement)view.FindName("RequestValidationMessage")).Visibility == Visibility.Visible,
            "Invalid quantities must leave existing request rows unchanged and display a validation message.");
        Box(view, "MaterialWeightBox").Text = "۲";
        Box(view, "MaterialQuantityBox").Text = "۱٫۵";
        Click(view, "AddMaterialButton");
        Require(((ItemsControl)view.FindName("MaterialLinesList")).Items.Count == 1,
            "Package counts must be whole numbers and must remain separate from decimal kilogram weights.");
        Box(view, "MaterialQuantityBox").Clear();
        Click(view, "AddMaterialButton");
        for (var index = 2; index < MaterialRequest.MaxLines; index++)
        {
            Box(view, "MaterialNameBox").Text = $"ماده {index + 1}";
            Box(view, "MaterialWeightBox").Text = "۱";
            Click(view, "AddMaterialButton");
        }
        Require(Request(view).Lines.Count == 5 && !((Button)view.FindName("AddMaterialButton")).IsEnabled,
            "Material requests must stop at the workbook's five-row limit.");
        Invoke(view, "RemoveMaterial_Click", Request(view).Lines.Last());
        Require(Request(view).Lines.Count == 4 && ((Button)view.FindName("AddMaterialButton")).IsEnabled,
            "Removing a material must make room for another row.");

        ((ComboBox)view.FindName("RequestCategoryBox")).SelectedIndex = 2;
        Require(((RadioButton)view.FindName("RequestMetabisulfiteTab")).IsChecked == true,
            "The category selector must update the preview's selected tab.");
        Tab(view, "RequestRavansazTab");
        var scale = (ScaleTransform)view.FindName("PreviewScale");
        Box(view, "ZoomLevelBox").Text = "۱۵۰";
        Require(scale.ScaleX == 1.5 && scale.ScaleY == 1.5
            && ((ScrollViewer)view.FindName("PreviewScroller")).HorizontalScrollBarVisibility == ScrollBarVisibility.Auto,
            "The preview must scroll and zoom like daily delivery rather than automatically shrink.");
        Click(view, "ZoomOutButton");
        Require(Math.Abs(scale.ScaleX - 1.4) < 0.001, "The preview minus button must decrease zoom.");
        Box(view, "ZoomLevelBox").Text = "۱۰۰";

        var picker = (PersianDatePicker)view.FindName("RequestDatePicker");
        var year = (ComboBox)picker.FindName("YearBox");
        var month = (ComboBox)picker.FindName("MonthBox");
        var day = (ComboBox)picker.FindName("DayBox");
        year.SelectedItem = year.Items.Cast<object>().Single(option => option.ToString() == "۱۴۴۹");
        month.SelectedIndex = 11;
        day.SelectedIndex = 29;
        Require(day.Items.Count == 30 && Request(view).DateText == "۱۴۴۹/۱۲/۳۰" && Request(view).Number == "۸۳",
            "Selecting leap day must update the request date and suggest the next report number.");
        year.SelectedItem = year.Items.Cast<object>().Single(option => option.ToString() == "۱۴۵۰");
        Require(day.Items.Count == 29 && Request(view).DateText == "۱۴۵۰/۱۲/۲۹",
            "The picker must include 1450 and clamp Esfand 30 when switching to a common year.");
        Tab(view, "RequestMetabisulfiteTab");
        Tab(view, "RequestRavansazTab");
        Require(Request(view).DateText == "۱۴۵۰/۱۲/۲۹" && Request(view).Number == "۸۳",
            "Category switching must restore the date and number together.");

        Box(view, "RequiredDateBox").Text = "۱۴۵۰/۱۲/۳۰";
        Click(view, "PrintRequestButton");
        Require(((TextBlock)view.FindName("RequestValidationMessage")).Text.Contains("تاریخ تحویل"),
            "An invalid requested delivery date must be rejected before opening a print dialog.");
        Box(view, "RequiredDateBox").Text = "۱۴۴۹/۱۲/۳۰";
        Box(view, "RequiredTimeBox").Text = "۲۵:۹۰";
        Click(view, "PrintRequestButton");
        Require(((TextBlock)view.FindName("RequestValidationMessage")).Text.Contains("ساعت تحویل"),
            "An invalid requested delivery time must be rejected before opening a print dialog.");
        Box(view, "RequiredTimeBox").Text = "۱۴:۳۰";

        var printRequest = Request(view);
        var sheet = MaterialRequestPage.CreateForPrint(printRequest);
        var paper = new Size(793.70, 559.37);
        var document = DeliveryVoucherPrintLayout.CreateDocument(sheet, paper, new Rect(14, 14, 765, 530));
        Require(document.Pages.Count == 1 && document.DocumentPaginator.GetPage(0).Size == paper,
            "A material request must produce one landscape A5 document without sending a physical print job.");
        return (view, printRequest);
    }

    private static TextBox Box(MaterialRequestView view, string name) => (TextBox)view.FindName(name);
    private static void Click(MaterialRequestView view, string name) => ((Button)view.FindName(name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    private static void Tab(MaterialRequestView view, string name) => ((RadioButton)view.FindName(name)).IsChecked = true;
    private static MaterialRequest Request(MaterialRequestView view) => (MaterialRequest)typeof(MaterialRequestView)
        .GetMethod("CurrentRequest", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(view, null)!;
    private static void Invoke(MaterialRequestView view, string name, MaterialRequestLine line) => typeof(MaterialRequestView)
        .GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(view, new object[] { new Button { Tag = line }, new RoutedEventArgs(Button.ClickEvent) });
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
