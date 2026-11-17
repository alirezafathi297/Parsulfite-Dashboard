using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using ParSulfiteDashboard.Services;
using ParSulfiteDashboard.Views;

namespace ParSulfiteDashboard;

/// <summary>
/// Application shell: the banner, the right-hand drawer, and the page being
/// shown. All the actual work lives in the views under Views/.
/// </summary>
public partial class MainWindow : Window
{
    private enum AppPage { DeliveryEntry, MaterialRequest, PackagingRequest, DetergentIngredients, TagMaker }

    private const double ScrimOpacity = 0.35;

    private static readonly Duration SlideDuration = new(TimeSpan.FromMilliseconds(160));

    private readonly AppDataStore _dataStore = new();

    private readonly DeliveryEntryView _deliveryEntryView;
    private MaterialRequestView? _materialRequestView;
    private PackagingRequestView? _packagingRequestView;
    private DetergentIngredientsView? _detergentIngredientsView;
    private readonly TagMakerView _tagMakerView;

    public MainWindow()
    {
        InitializeComponent();
        FitToScreen();

        _deliveryEntryView = new DeliveryEntryView(_dataStore);
        _tagMakerView = new TagMakerView();

        Navigate(AppPage.DeliveryEntry);
    }

    /// <summary>
    /// Opens filling the screen. The size in the XAML is only what a restored
    /// window returns to, and it is kept inside the work area: on a scaled
    /// display (1920×1080 at 125% is 1536×816) the design size is taller than
    /// the screen, and centring it pushed the title bar and the action bar off.
    /// </summary>
    private void FitToScreen()
    {
        var area = SystemParameters.WorkArea;

        Width = Math.Min(Width, area.Width * 0.9);
        Height = Math.Min(Height, area.Height * 0.9);
        WindowState = WindowState.Maximized;
    }

    private void Navigate(AppPage page)
    {
        // Pages are kept alive rather than rebuilt, so a half-filled form
        // survives a trip to the other page.
        PageHost.Content = page switch
        {
            AppPage.DeliveryEntry => _deliveryEntryView,
            AppPage.MaterialRequest => _materialRequestView ??= new MaterialRequestView(_dataStore),
            AppPage.PackagingRequest => _packagingRequestView ??= new PackagingRequestView(),
            AppPage.DetergentIngredients => _detergentIngredientsView ??= new DetergentIngredientsView(),
            _ => _tagMakerView,
        };

        var subtitle = page switch
        {
            AppPage.DeliveryEntry => "فرم ثبت تحویل روزانه",
            AppPage.MaterialRequest => "فرم ثبت درخواست مواد اولیه از انبار",
            AppPage.PackagingRequest => PackagingRequestView.PageTitle,
            AppPage.DetergentIngredients => "مقادیر مواد اولیه شوینده",
            _ => "ساخت اتیکت محصول",
        };
        HeaderSubtitle.Text = subtitle;
        Title = $"پارس سولفیت - {subtitle}";

        DeliveryEntryNavItem.Tag = page == AppPage.DeliveryEntry ? "active" : null;
        MaterialRequestNavItem.Tag = page == AppPage.MaterialRequest ? "active" : null;
        PackagingRequestNavItem.Tag = page == AppPage.PackagingRequest ? "active" : null;
        DetergentIngredientsNavItem.Tag = page == AppPage.DetergentIngredients ? "active" : null;
        TagMakerNavItem.Tag = page == AppPage.TagMaker ? "active" : null;

        CloseDrawer();
    }

    private void DeliveryEntryNavItem_Click(object sender, RoutedEventArgs e) => Navigate(AppPage.DeliveryEntry);

    private void TagMakerNavItem_Click(object sender, RoutedEventArgs e) => Navigate(AppPage.TagMaker);

    private void MaterialRequestNavItem_Click(object sender, RoutedEventArgs e) => Navigate(AppPage.MaterialRequest);
    private void PackagingRequestNavItem_Click(object sender, RoutedEventArgs e) => Navigate(AppPage.PackagingRequest);

    private void DetergentIngredientsNavItem_Click(object sender, RoutedEventArgs e) => Navigate(AppPage.DetergentIngredients);

    private void MenuButton_Click(object sender, RoutedEventArgs e)
    {
        if (NavDrawer.Visibility == Visibility.Visible) CloseDrawer();
        else OpenDrawer();
    }

    private void CloseDrawerButton_Click(object sender, RoutedEventArgs e) => CloseDrawer();

    private void Scrim_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => CloseDrawer();

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || NavDrawer.Visibility != Visibility.Visible) return;

        CloseDrawer();
        e.Handled = true;
    }

    private void OpenDrawer()
    {
        if (NavDrawer.Visibility == Visibility.Visible) return;

        NavDrawer.Visibility = Visibility.Visible;
        Scrim.Visibility = Visibility.Visible;

        DrawerTransform.BeginAnimation(TranslateTransform.XProperty, Slide(NavDrawer.Width, 0));
        Scrim.BeginAnimation(OpacityProperty, Slide(0, ScrimOpacity));

        NavDrawer.Focus();
    }

    private void CloseDrawer()
    {
        if (NavDrawer.Visibility != Visibility.Visible) return;

        // Collapse only once the panel is off-screen, otherwise it vanishes
        // mid-slide instead of sliding out.
        var slideOut = Slide(0, NavDrawer.Width);
        slideOut.Completed += (_, _) =>
        {
            NavDrawer.Visibility = Visibility.Collapsed;
            Scrim.Visibility = Visibility.Collapsed;
        };

        DrawerTransform.BeginAnimation(TranslateTransform.XProperty, slideOut);
        Scrim.BeginAnimation(OpacityProperty, Slide(ScrimOpacity, 0));
    }

    private static DoubleAnimation Slide(double from, double to) =>
        new(from, to, SlideDuration) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
}
