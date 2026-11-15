using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using ParSulfiteDashboard.Controls;
using ParSulfiteDashboard.Models;
using ParSulfiteDashboard.Services;
using ParSulfiteDashboard.Utils;

namespace ParSulfiteDashboard.Views;

public partial class DetergentIngredientsView : UserControl
{
    private const string All = "همه";
    private const string NoBrand = "بدون برند";
    private readonly DetergentRecipeCatalog _catalog;
    private readonly ObservableCollection<DetergentRecipe> _selection = [];
    private readonly string[] _brands;
    private readonly string[] _formulas;
    private readonly string[] _actives;
    private readonly string[] _weights;
    private bool _settingFilters;

    private readonly record struct RecipeFilters(string? Brand, string? Formula, string? Active, string? Weight)
    {
        public bool Matches(DetergentRecipe recipe) =>
            (Brand != NoBrand || recipe.Brands.Length == 0) &&
            recipe.MatchesProduct(Brand == NoBrand ? null : Brand, Formula) &&
            (Active is null || recipe.ActiveCodes.Contains(Active)) &&
            (Weight is null || recipe.Weights.Contains(Weight));
    }

    public DetergentIngredientsView()
    {
        InitializeComponent();
        SelectedRecipes.ItemsSource = _selection;
        try
        {
            var uri = new Uri("pack://application:,,,/ParSulfiteDashboard;component/Assets/detergent-recipes.json");
            using var stream = Application.GetResourceStream(uri)?.Stream ?? throw new FileNotFoundException();
            _catalog = JsonSerializer.Deserialize<DetergentRecipeCatalog>(stream, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
            }) ?? throw new InvalidDataException();
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            _catalog = new([], [], [], []);
            FilterGrid.IsEnabled = ResetFiltersButton.IsEnabled = false;
            EmptyResults.Text = "فهرست مواد اولیه بارگذاری نشد.";
            EmptyResults.Visibility = Visibility.Visible;
            _brands = _formulas = _actives = _weights = [];
            return;
        }

        _brands = _catalog.Recipes.SelectMany(recipe => recipe.SearchBrands)
            .Distinct().Order(StringComparer.Ordinal).Prepend(NoBrand).ToArray();
        _formulas = CodeOptions(_catalog.Recipes.SelectMany(recipe => new[] { recipe.Formula, recipe.Alias?.Formula }));
        _actives = CodeOptions(_catalog.Recipes.SelectMany(recipe => recipe.ActiveCodes));
        _weights = CodeOptions(_catalog.Recipes.SelectMany(recipe => recipe.Weights));
        RefreshResults(default);
    }

    private static string[] CodeOptions(IEnumerable<string?> codes) =>
        codes.OfType<string>().Distinct()
            .OrderBy(code => decimal.Parse(code.AsSpan(1), CultureInfo.InvariantCulture))
            .ToArray();

    private static string? SelectedCode(ComboBox filter) => filter.SelectedItem as string is { } value && value != All ? value : null;

    private void ResetFilters_Click(object sender, RoutedEventArgs e) => RefreshResults(default);

    private void Filter_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_settingFilters) return;
        RefreshResults(new(SelectedCode(BrandFilter), SelectedCode(FormulaFilter), SelectedCode(ActiveFilter), SelectedCode(WeightFilter)));
    }

    private static void SetOptions(ComboBox filter, IEnumerable<string> options, string? selected)
    {
        var items = options.Prepend(All).ToArray();
        if (!filter.Items.Cast<string>().SequenceEqual(items)) filter.ItemsSource = items;
        filter.SelectedItem = selected ?? All;
    }

    private void RefreshResults(RecipeFilters filters)
    {
        bool HasMatch(RecipeFilters candidate) => _catalog.Recipes.Any(candidate.Matches);

        _settingFilters = true;
        try
        {
            SetOptions(BrandFilter, _brands.Where(brand => HasMatch(filters with { Brand = brand })), filters.Brand);
            SetOptions(FormulaFilter, _formulas.Where(formula => HasMatch(filters with { Formula = formula })), filters.Formula);
            SetOptions(ActiveFilter, _actives.Where(active => HasMatch(filters with { Active = active })), filters.Active);
            SetOptions(WeightFilter, _weights.Where(weight => HasMatch(filters with { Weight = weight })), filters.Weight);
        }
        finally { _settingFilters = false; }

        var selected = RecipeList.SelectedItem as DetergentRecipe;
        var matches = _catalog.Recipes.Where(filters.Matches).ToList();

        RecipeList.ItemsSource = matches;
        RecipeList.SelectedItem = selected is not null && matches.Contains(selected) ? selected : matches.FirstOrDefault();
        if (RecipeList.SelectedItem is { } item) RecipeList.ScrollIntoView(item);

        ResultsCount.Text = $"{PersianDigits.ToPersian(matches.Count.ToString(CultureInfo.InvariantCulture))} فرمول";
        EmptyResults.Text = _catalog.Recipes.Length == 0
            ? "فرمولی در فهرست وجود ندارد."
            : "فرمولی با این فیلترها پیدا نشد.";
        EmptyResults.Visibility = matches.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ResetFiltersButton.IsEnabled = filters != default;
        UpdateSelectionActions();
    }

    private void RecipeList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ShowSelectedRecipes.IsChecked != true)
        {
            UpdatePreview();
            RecipeScroll.ScrollToTop();
        }
        UpdateSelectionActions();
    }

    private void AddRecipe_Click(object sender, RoutedEventArgs e)
    {
        if (RecipeList.SelectedItem is not DetergentRecipe recipe || _selection.Contains(recipe)) return;
        _selection.Add(recipe);
        UpdateSelectionActions();
        if (ShowSelectedRecipes.IsChecked == true) UpdatePreview();
        OutputStatus.Visibility = Visibility.Collapsed;
        SelectionScroll.ScrollToBottom();
    }

    private void RemoveRecipe_Click(object sender, RoutedEventArgs e)
    {
        if (((Button)sender).DataContext is not DetergentRecipe recipe || !_selection.Remove(recipe)) return;
        UpdateSelectionActions();
        if (ShowSelectedRecipes.IsChecked == true) UpdatePreview();
        OutputStatus.Visibility = Visibility.Collapsed;
    }

    private void UpdateSelectionActions()
    {
        AddRecipeButton.IsEnabled = RecipeList.SelectedItem is DetergentRecipe recipe && !_selection.Contains(recipe);
        var hasSelection = _selection.Count > 0;
        PrintRecipesButton.IsEnabled = ExportRecipesButton.IsEnabled = hasSelection;
        SelectionScroll.Visibility = hasSelection ? Visibility.Visible : Visibility.Collapsed;
        EmptySelection.Visibility = hasSelection ? Visibility.Collapsed : Visibility.Visible;
    }

    private void PrintRecipes_Click(object sender, RoutedEventArgs e)
    {
        if (_selection.Count == 0) return;
        try
        {
            if (DetergentRecipeOutput.Print(_catalog, _selection.ToArray(), ShowHiddenRows.IsChecked == true))
                SetOutputStatus("فرمول‌های انتخاب‌شده به چاپگر ارسال شدند.");
        }
        catch (Exception ex) { SetOutputStatus($"خطا در چاپ: {ex.Message}", error: true); }
    }

    private void ExportRecipes_Click(object sender, RoutedEventArgs e)
    {
        if (_selection.Count == 0) return;
        var dialog = new SaveFileDialog
        {
            Filter = "Excel Workbook (*.xlsx)|*.xlsx",
            DefaultExt = ".xlsx",
            FileName = "فرمول‌های انتخاب‌شده.xlsx",
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;

        try
        {
            DetergentRecipeExcelExport.Export(_catalog, _selection.ToArray(), ShowHiddenRows.IsChecked == true, dialog.FileName);
            SetOutputStatus($"فایل اکسل ذخیره شد: {Path.GetFileName(dialog.FileName)}");
        }
        catch (Exception ex) { SetOutputStatus($"خطا در ساخت فایل اکسل: {ex.Message}", error: true); }
    }

    private void SetOutputStatus(string message, bool error = false)
    {
        OutputStatus.Text = message;
        OutputStatus.Foreground = (Brush)FindResource(error ? "ErrorBrush" : "TextSecondaryBrush");
        OutputStatus.Visibility = Visibility.Visible;
    }

    private void HiddenRows_Changed(object sender, RoutedEventArgs e) => UpdatePreview();

    private void PreviewMode_Changed(object sender, RoutedEventArgs e)
    {
        UpdatePreview();
        RecipeScroll.ScrollToTop();
    }

    private void PreviewViewport_SizeChanged(object sender, SizeChangedEventArgs e) => FitPreview();

    private void FitPreview()
    {
        if (RecipePreviewHost.Children.Count == 0) return;

        var height = RecipeScroll.ActualHeight - RecipePreviewHost.Margin.Top - RecipePreviewHost.Margin.Bottom;
        var width = RecipeScroll.ActualWidth - RecipePreviewHost.Margin.Left - RecipePreviewHost.Margin.Right
            - SystemParameters.VerticalScrollBarWidth;
        var previews = RecipePreviewHost.Children.Cast<Canvas>();
        var scale = width > 0 ? Math.Min(1, width / previews.Max(preview => preview.Width)) : 1;
        if (ShowHiddenRows.IsChecked != true && height >= 360)
            scale = Math.Min(scale, height / previews.Max(preview => preview.Height));
        RecipePreviewHost.LayoutTransform = scale < 1 ? new ScaleTransform(scale, scale) : Transform.Identity;
    }

    private void UpdatePreview()
    {
        var showSelected = ShowSelectedRecipes.IsChecked == true;
        IEnumerable<DetergentRecipeSheet> sheets = showSelected
            ? DetergentRecipeOutput.Group(_selection)
            : RecipeList.SelectedItem is DetergentRecipe recipe ? [recipe.Preview] : [];

        RecipePreviewHost.Children.Clear();
        foreach (var sheet in sheets)
        {
            var preview = DetergentRecipePreview.Create(_catalog, sheet, ShowHiddenRows.IsChecked == true);
            if (RecipePreviewHost.Children.Count > 0) preview.Margin = new Thickness(0, 12, 0, 0);
            RecipePreviewHost.Children.Add(preview);
        }

        RecipePreviewTitle.Text = showSelected ? "پیش‌نمایش انتخاب‌ها" : "پیش‌نمایش اکسل";
        EmptySelectedPreview.Visibility = showSelected && _selection.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        RecipeCard.Visibility = showSelected || RecipePreviewHost.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        FitPreview();
    }

    private void View_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var compact = e.NewSize.Width < 654;
        IngredientsLayout.Height = Math.Max(e.NewSize.Height, compact ? 640 : 600);
        ResultsColumn.Width = compact ? new GridLength(1, GridUnitType.Star) : new GridLength(322);
        DetailsColumn.Width = compact ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        ResultsRow.Height = new GridLength(compact ? 2 : 1, GridUnitType.Star);
        ResultsRow.MinHeight = 132;
        DetailsRow.Height = compact ? new GridLength(3, GridUnitType.Star) : new GridLength(0);
        FiltersCard.Margin = compact ? new Thickness(0, 0, 0, 8) : new Thickness(0, 0, 12, 8);
        var sidebarGap = compact ? new Thickness(0, 8, 0, 0) : new Thickness(0, 8, 12, 0);
        ResultsCard.Margin = compact ? new Thickness(0) : new Thickness(0, 0, 12, 0);
        SelectedCard.Margin = OutputActions.Margin = sidebarGap;
        RecipeCard.Margin = compact ? new Thickness(0, 8, 0, 0) : new Thickness(0);
        Grid.SetColumn(RecipeCard, compact ? 0 : 1);
        Grid.SetRow(RecipeCard, compact ? 4 : 0);
        Grid.SetRowSpan(RecipeCard, compact ? 1 : 4);
    }
}
