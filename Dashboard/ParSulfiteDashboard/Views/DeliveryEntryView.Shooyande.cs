using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ParSulfiteDashboard.Models;
using ParSulfiteDashboard.Utils;

namespace ParSulfiteDashboard.Views;

public partial class DeliveryEntryView
{
    private sealed record ShooyandeRow(TextBox Formula, TextBox Weight, TextBox Quantity,
        ComboBox Unit, FrameworkElement Row, Button Remove);
    private sealed record ShooyandeEntry(string Formula, string Weight, string Quantity, string Unit);
    private readonly List<ShooyandeRow> _shooyandeRows = new();
    private ShooyandeEntry? _shooyandeFirstDraft;

    private void BuildShooyandeRows()
    {
        _shooyandeRows.Add(new(FormulaBox, WeightBox, QuantityBox, UnitBox, ProductEntryGrid, FirstShooyandeRemoveButton));
        UpdateShooyandeRows();
    }

    private static Grid ShooyandeGrid()
    {
        var grid = new Grid();
        foreach (var width in new[] { 2.7, -4, 1, -4, 1, -4, 2, -4, -24 })
            grid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = width > 0 ? new GridLength(width, GridUnitType.Star) : new GridLength(-width),
            });
        return grid;
    }

    private ShooyandeRow? AddShooyandeRow()
    {
        if (_shooyandeRows.Count >= DeliveryReport.MaxLines) return null;
        var grid = ShooyandeGrid();
        var formula = new TextBox
        {
            Style = (Style)FindResource("CellTextBox"), FontFamily = LatinFont, FontSize = 15,
            FontWeight = FontWeights.Normal, FlowDirection = FlowDirection.LeftToRight,
            CharacterCasing = CharacterCasing.Upper, MaxLength = 20,
        };
        var weight = new TextBox
        {
            Style = (Style)FindResource("CellTextBox"), FontFamily = LatinFont,
            FlowDirection = FlowDirection.LeftToRight, MaxLength = 11,
        };
        var quantity = new TextBox { Style = (Style)FindResource("CellTextBox"), MaxLength = 6 };
        var unit = new ComboBox
        {
            Style = (Style)FindResource("CellComboBox"), ItemTemplate = (DataTemplate)FindResource("CompactUnitItem"),
            Padding = new Thickness(3, 0, 3, 0), ItemsSource = ProductCatalog.ShooyandeUnits,
            SelectedItem = ProductCatalog.ShooyandeDefaultUnit,
        };
        var remove = new Button
        {
            Style = (Style)FindResource("RowDeleteButton"), Width = 24, Height = 28, Margin = new Thickness(0),
        };
        Add(formula, 0);
        Add(weight, 2);
        Add(quantity, 4);
        Add(unit, 6);
        Add(remove, 8);
        var border = new Border { Style = (Style)FindResource("TableRow"), Padding = new Thickness(4, 4, 4, 6), Child = grid };
        var row = new ShooyandeRow(formula, weight, quantity, unit, border, remove);
        _shooyandeRows.Add(row);
        ShooyandeExtraRows.Children.Add(border);
        formula.PreviewKeyDown += EnterMovesOn_PreviewKeyDown;
        weight.PreviewKeyDown += EnterMovesOn_PreviewKeyDown;
        weight.PreviewTextInput += ShooyandeWeight_PreviewTextInput;
        quantity.PreviewTextInput += PersianDigitsOnly_PreviewTextInput;
        quantity.PreviewKeyDown += ShooyandeQuantity_PreviewKeyDown;
        foreach (var input in new[] { formula, weight, quantity })
            input.TextChanged += ShooyandeField_Changed;
        unit.SelectionChanged += ShooyandeField_Changed;
        remove.Click += (_, _) => RemoveShooyandeRow(row);
        UpdateShooyandeRows();
        return row;

        void Add(UIElement element, int column)
        {
            Grid.SetColumn(element, column);
            grid.Children.Add(element);
        }
    }

    private void AddShooyandeRow_Click(object sender, RoutedEventArgs e)
    {
        var row = AddShooyandeRow();
        row?.Formula.Focus();
    }

    private void ApplyShooyandeUnitRecommendation(object input)
    {
        if (_isLoadingLine) return;
        var row = _shooyandeRows.FirstOrDefault(row => ReferenceEquals(input, row.Formula) || ReferenceEquals(input, row.Weight));
        if (row is null) return;
        TryParseShooyandeWeight(row.Weight.Text, out var weight);
        row.Unit.SelectedItem = ProductCatalog.RecommendedShooyandeUnit(NormalizeShooyandeFormula(row.Formula.Text), weight);
    }

    private void ShooyandeWeight_PreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        var box = (TextBox)sender;
        var text = box.Text.Remove(box.SelectionStart, box.SelectionLength).Insert(box.SelectionStart, e.Text);
        var digits = NormaliseWeight(text);
        e.Handled = digits is not null && !digits[1..].All(character => character is >= '0' and <= '9');
    }

    private void FirstShooyandeRemove_Click(object sender, RoutedEventArgs e) => RemoveShooyandeRow(_shooyandeRows[0]);

    private static ShooyandeEntry ReadShooyandeRow(ShooyandeRow row) => new(
        row.Formula.Text, row.Weight.Text, row.Quantity.Text, row.Unit.SelectedItem as string ?? string.Empty);

    private static void WriteShooyandeRow(ShooyandeRow row, ShooyandeEntry entry)
    {
        row.Formula.Text = entry.Formula;
        row.Weight.Text = entry.Weight;
        if (!row.Unit.Items.Contains(entry.Unit))
            row.Unit.ItemsSource = row.Unit.Items.Cast<string>().Append(entry.Unit).Distinct().ToArray();
        row.Unit.SelectedItem = entry.Unit;
        row.Quantity.Text = entry.Quantity;
    }

    private void RemoveShooyandeRow(ShooyandeRow row)
    {
        if (_shooyandeRows.Count <= 1) return;
        if (row == _shooyandeRows[0])
        {
            // The shared first controls also serve متابی سولفیت; keep them in
            // place and shift the next editable entry into the first row.
            WriteShooyandeRow(row, ReadShooyandeRow(_shooyandeRows[1]));
            row = _shooyandeRows[1];
        }
        _shooyandeRows.Remove(row);
        ShooyandeExtraRows.Children.Remove(row.Row);
        UpdateShooyandeRows();
        RefreshPreview();
    }

    private void UpdateShooyandeRows()
    {
        for (var index = 0; index < _shooyandeRows.Count; index++)
        {
            var row = _shooyandeRows[index];
            var fill = TryParseCount(row.Quantity.Text, out _) ? (Brush)FindResource("BrandLightBrush") : Brushes.Transparent;
            if (row.Row is Panel panel) panel.Background = fill;
            else if (row.Row is Border border) border.Background = fill;
            row.Remove.IsEnabled = _shooyandeRows.Count > 1;
            System.Windows.Automation.AutomationProperties.SetName(row.Formula, $"فرمول ردیف {Persian(index + 1)}");
            System.Windows.Automation.AutomationProperties.SetName(row.Weight, $"وزن ردیف {Persian(index + 1)}");
            System.Windows.Automation.AutomationProperties.SetName(row.Quantity, $"مقدار ردیف {Persian(index + 1)}");
            System.Windows.Automation.AutomationProperties.SetName(row.Unit, $"واحد ردیف {Persian(index + 1)}");
            System.Windows.Automation.AutomationProperties.SetName(row.Remove, $"حذف ردیف {Persian(index + 1)}");
        }
        AddShooyandeRowButton.IsEnabled = _shooyandeRows.Count < DeliveryReport.MaxLines;
        if (_selectedCategory != ProductCategory.Shooyande) return;
        var filled = _shooyandeRows.Count(row => !string.IsNullOrWhiteSpace(row.Quantity.Text));
        AddLineButton.Content = filled > 1 ? $"افزودن {Persian(filled)} ردیف به برگه" : "افزودن به برگه";
        AddLineButton.IsEnabled = filled > 0 && Page.Lines.Count < DeliveryReport.MaxLines;
    }

    private List<ReportLine> ShooyandeRowLines() => _shooyandeRows
        .Where(row => !string.IsNullOrWhiteSpace(row.Quantity.Text))
        .Select(BuildShooyandeLine)
        .ToList();

    private ReportLine BuildShooyandeLine(ShooyandeRow row) => new()
    {
        Category = ProductCategory.Shooyande,
        ProductCode = ComposeShooyandeCode(row.Formula.Text, row.Weight.Text) ?? string.Empty,
        Quantity = TryParseCount(row.Quantity.Text, out var quantity) ? quantity : 0,
        Unit = row.Unit.SelectedItem as string ?? string.Empty,
        LabNo = CurrentLabNo,
    };

    private void AddShooyandeToSheet()
    {
        ValidationMessage.Visibility = Visibility.Collapsed;
        var lines = ShooyandeRowLines();
        if (lines.Count == 0) { ShowValidationError("مقدار حداقل یک کالا را وارد کنید."); return; }
        var occupied = _shooyandeRows.Where(row => !string.IsNullOrWhiteSpace(row.Quantity.Text)).ToList();
        for (var index = 0; index < lines.Count; index++)
        {
            if (MissingOn(lines[index]) is not { } missing) continue;
            var row = _shooyandeRows.IndexOf(occupied[index]) + 1;
            ShowValidationError($"ردیف {Persian(row)}: {missing} را کامل کنید.");
            return;
        }
        if (Page.Lines.Count + lines.Count > DeliveryReport.MaxLines)
        {
            ShowValidationError($"برگه {Persian(DeliveryReport.MaxLines)} ردیف جا دارد و این {Persian(lines.Count)} ردیف جا نمی‌شود.");
            return;
        }
        Page.SuggestionOffered = false;
        Page.Lines.AddRange(lines);
        foreach (var row in _shooyandeRows) row.Quantity.Clear();
        RefreshPage();
        QuantityBox.Focus();
    }

    private bool TryLoadIntoShooyandeRows(ReportLine line)
    {
        var split = line.ProductCode.LastIndexOf("-W", StringComparison.OrdinalIgnoreCase);
        var formula = split < 0 ? line.ProductCode : line.ProductCode[..split];
        var row = _shooyandeRows.FirstOrDefault(row => string.IsNullOrWhiteSpace(row.Quantity.Text)
                && row.Formula.Text.Equals(formula, StringComparison.OrdinalIgnoreCase))
            ?? _shooyandeRows.FirstOrDefault(row => string.IsNullOrWhiteSpace(row.Quantity.Text))
            ?? AddShooyandeRow();
        if (row is null) return false;
        WriteShooyandeRow(row, new(formula, split < 0 ? string.Empty : line.ProductCode[(split + 2)..],
            Persian(line.Quantity), line.Unit));
        LabNoBox.Text = Persian(line.LabNo);
        row.Quantity.Focus();
        return true;
    }

    private void ShooyandeQuantity_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var index = _shooyandeRows.FindIndex(row => row.Quantity == sender);
        var step = e.Key switch { Key.Down or Key.Enter => 1, Key.Up => -1, _ => 0 };
        if (index < 0 || step == 0) return;
        e.Handled = true;
        var next = index + step;
        if (next >= 0 && next < _shooyandeRows.Count)
        {
            _shooyandeRows[next].Quantity.Focus();
            _shooyandeRows[next].Quantity.SelectAll();
        }
        else if (next == _shooyandeRows.Count && AddLineButton.IsEnabled) AddLineButton.Focus();
    }
}
