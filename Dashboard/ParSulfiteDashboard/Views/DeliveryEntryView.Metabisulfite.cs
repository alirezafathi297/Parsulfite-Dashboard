using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ParSulfiteDashboard.Models;

namespace ParSulfiteDashboard.Views;

public partial class DeliveryEntryView
{
    private sealed record MetabisulfiteRow(ComboBox Code, TextBox Quantity, ComboBox Unit, Border Row, Button Remove);
    private readonly List<MetabisulfiteRow> _metabisulfiteRows = new();

    private static Grid MetabisulfiteGrid()
    {
        var grid = new Grid();
        foreach (var width in new[] { 0, 4, 54, 4, 112, 4, 24 })
            grid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = width == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(width),
            });
        return grid;
    }

    private void BuildMetabisulfiteRows()
    {
        var header = MetabisulfiteGrid();
        foreach (var (text, column) in new[] { ("کد کالا", 0), ("مقدار", 2), ("واحد", 4) })
        {
            var heading = new TextBlock { Text = text, Style = (Style)FindResource("TableHeading") };
            Grid.SetColumn(heading, column);
            if (column == 2) heading.TextAlignment = TextAlignment.Center;
            header.Children.Add(heading);
        }
        MetabisulfiteRows.Children.Add(new Border
        {
            Style = (Style)FindResource("TableHead"), Padding = new Thickness(6, 6, 6, 6), Child = header,
        });
        AddMetabisulfiteRow();
    }

    private MetabisulfiteRow? AddMetabisulfiteRow(string? code = null)
    {
        if (_metabisulfiteRows.Count >= DeliveryReport.MaxLines) return null;
        code ??= ProductCatalog.MetabisulfiteCodes.FirstOrDefault(value => !_metabisulfiteRows.Any(row => row.Code.SelectedItem as string == value))
            ?? ProductCatalog.MetabisulfiteCodes[0];
        var grid = MetabisulfiteGrid();
        var product = new ComboBox
        {
            Style = (Style)FindResource("CellComboBox"), Padding = new Thickness(3, 0, 3, 0),
            ItemTemplate = (DataTemplate)FindResource("MetabisulfiteProductItem"),
            ItemsSource = ProductCatalog.MetabisulfiteCodes.Append(code).Distinct().ToArray(), SelectedItem = code,
        };
        var quantity = new TextBox { Style = (Style)FindResource("CellTextBox"), MaxLength = 6 };
        var unit = new ComboBox
        {
            Style = (Style)FindResource("CellComboBox"), Padding = new Thickness(3, 0, 3, 0),
            ItemTemplate = (DataTemplate)FindResource("CompactUnitItem"), ItemsSource = ProductCatalog.MetabisulfiteUnits,
            SelectedItem = ProductCatalog.RecommendedMetabisulfiteUnit(code) ?? ProductCatalog.MetabisulfiteUnits[0],
        };
        var remove = new Button { Style = (Style)FindResource("RowDeleteButton"), Width = 24, Height = 28, Margin = new Thickness(0) };
        Add(product, 0); Add(quantity, 2); Add(unit, 4); Add(remove, 6);
        var border = new Border { Style = (Style)FindResource("TableRow"), Padding = new Thickness(6, 4, 6, 4), Child = grid };
        var row = new MetabisulfiteRow(product, quantity, unit, border, remove);
        _metabisulfiteRows.Add(row);
        MetabisulfiteRows.Children.Add(border);
        product.SelectionChanged += (sender, e) =>
        {
            if (ProductCatalog.RecommendedMetabisulfiteUnit(product.SelectedItem as string) is { } recommended)
                unit.SelectedItem = recommended;
            MetabisulfiteField_Changed(sender, e);
        };
        unit.SelectionChanged += MetabisulfiteField_Changed;
        quantity.TextChanged += MetabisulfiteField_Changed;
        quantity.PreviewTextInput += PersianDigitsOnly_PreviewTextInput;
        quantity.PreviewKeyDown += MetabisulfiteQuantity_PreviewKeyDown;
        remove.Click += (_, _) =>
        {
            if (_metabisulfiteRows.Count <= 1) return;
            _metabisulfiteRows.Remove(row);
            MetabisulfiteRows.Children.Remove(border);
            UpdateMetabisulfiteRows();
            RefreshPreview();
        };
        UpdateMetabisulfiteRows();
        return row;

        void Add(UIElement element, int column) { Grid.SetColumn(element, column); grid.Children.Add(element); }
    }

    private void MetabisulfiteField_Changed(object sender, RoutedEventArgs e)
    {
        UpdateMetabisulfiteRows();
        RefreshPreview();
    }

    private void UpdateMetabisulfiteRows()
    {
        for (var index = 0; index < _metabisulfiteRows.Count; index++)
        {
            var row = _metabisulfiteRows[index];
            row.Row.Background = TryParseCount(row.Quantity.Text, out _) ? (Brush)FindResource("BrandLightBrush") : Brushes.Transparent;
            row.Remove.IsEnabled = _metabisulfiteRows.Count > 1;
            System.Windows.Automation.AutomationProperties.SetName(row.Code, $"کد کالا ردیف {Persian(index + 1)}");
            System.Windows.Automation.AutomationProperties.SetName(row.Quantity, $"مقدار ردیف {Persian(index + 1)}");
            System.Windows.Automation.AutomationProperties.SetName(row.Unit, $"واحد ردیف {Persian(index + 1)}");
            System.Windows.Automation.AutomationProperties.SetName(row.Remove, $"حذف ردیف {Persian(index + 1)}");
        }
        var filled = _metabisulfiteRows.Count(row => !string.IsNullOrWhiteSpace(row.Quantity.Text));
        AddMetabisulfiteRowButton.IsEnabled = _metabisulfiteRows.Count < DeliveryReport.MaxLines;
        AddMetabisulfiteToSheetButton.IsEnabled = filled > 0 && (_selectedCategory != ProductCategory.Metabisulfite || Page.Lines.Count < DeliveryReport.MaxLines);
        AddMetabisulfiteToSheetButton.Content = filled > 1 ? $"افزودن {Persian(filled)} ردیف به برگه" : "افزودن به برگه";
    }

    private void AddMetabisulfiteRow_Click(object sender, RoutedEventArgs e)
    {
        var row = AddMetabisulfiteRow();
        if (row is null) return;
        row.Code.Focus();
        row.Code.IsDropDownOpen = true;
    }

    private List<ReportLine> MetabisulfiteRowLines() => _metabisulfiteRows
        .Where(row => !string.IsNullOrWhiteSpace(row.Quantity.Text))
        .Select(BuildMetabisulfiteLine)
        .ToList();

    private static ReportLine BuildMetabisulfiteLine(MetabisulfiteRow row) => new()
    {
        Category = ProductCategory.Metabisulfite,
        ProductCode = row.Code.SelectedItem as string ?? string.Empty,
        Quantity = TryParseCount(row.Quantity.Text, out var quantity) ? quantity : 0,
        Unit = row.Unit.SelectedItem as string ?? string.Empty,
    };

    private void AddMetabisulfiteToSheet_Click(object sender, RoutedEventArgs e)
    {
        ValidationMessage.Visibility = Visibility.Collapsed;
        var lines = MetabisulfiteRowLines();
        if (lines.Count == 0) { ShowValidationError("مقدار حداقل یک کالا را وارد کنید."); return; }
        for (var index = 0; index < lines.Count; index++)
        {
            if (MissingOn(lines[index]) is not { } missing) continue;
            ShowValidationError($"ردیف {Persian(index + 1)}: {missing} را کامل کنید.");
            return;
        }
        if (Page.Lines.Count + lines.Count > DeliveryReport.MaxLines)
        {
            ShowValidationError($"برگه {Persian(DeliveryReport.MaxLines)} ردیف جا دارد و این {Persian(lines.Count)} ردیف جا نمی‌شود.");
            return;
        }
        Page.SuggestionOffered = false;
        Page.Lines.AddRange(lines);
        foreach (var row in _metabisulfiteRows) row.Quantity.Clear();
        RefreshPage();
        _metabisulfiteRows[0].Quantity.Focus();
    }

    private bool TryLoadIntoMetabisulfiteRows(ReportLine line)
    {
        var row = _metabisulfiteRows.FirstOrDefault(row => string.IsNullOrWhiteSpace(row.Quantity.Text) && row.Code.SelectedItem as string == line.ProductCode)
            ?? _metabisulfiteRows.FirstOrDefault(row => string.IsNullOrWhiteSpace(row.Quantity.Text))
            ?? AddMetabisulfiteRow(line.ProductCode);
        if (row is null) return false;
        if (!row.Code.Items.Contains(line.ProductCode)) row.Code.ItemsSource = row.Code.Items.Cast<string>().Append(line.ProductCode).ToArray();
        row.Code.SelectedItem = line.ProductCode;
        if (!row.Unit.Items.Contains(line.Unit)) row.Unit.ItemsSource = row.Unit.Items.Cast<string>().Append(line.Unit).ToArray();
        row.Unit.SelectedItem = line.Unit;
        row.Quantity.Text = Persian(line.Quantity);
        row.Quantity.Focus();
        return true;
    }

    private void MetabisulfiteQuantity_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var index = _metabisulfiteRows.FindIndex(row => row.Quantity == sender);
        var step = e.Key switch { Key.Down or Key.Enter => 1, Key.Up => -1, _ => 0 };
        if (index < 0 || step == 0) return;
        e.Handled = true;
        var next = index + step;
        if (next >= 0 && next < _metabisulfiteRows.Count)
        {
            _metabisulfiteRows[next].Quantity.Focus();
            _metabisulfiteRows[next].Quantity.SelectAll();
        }
        else if (next == _metabisulfiteRows.Count && AddMetabisulfiteToSheetButton.IsEnabled) AddMetabisulfiteToSheetButton.Focus();
    }
}
