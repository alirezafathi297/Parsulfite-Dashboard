namespace ParSulfiteDashboard.Models;

public sealed record DetergentRecipeCatalog(
    double[] RowHeights,
    int[] HiddenRows,
    DetergentCellStyle[] Styles,
    DetergentRecipe[] Recipes);

public sealed record DetergentRecipe(
    string Name,
    string[] Brands,
    string? Formula,
    DetergentRecipeAlias? Alias,
    string[] ActiveCodes,
    string[] Weights,
    string? Date,
    string[] Notes,
    string[] SourceColumns,
    DetergentRecipeSheet Preview)
{
    public IEnumerable<string> SearchBrands => Alias is null ? Brands : Brands.Append(Alias.Brand);
    public string ColumnsText => string.Join(", ", SourceColumns);
    public string NotesText => string.Join(" • ", Notes);

    public bool MatchesProduct(string? brand, string? formula) =>
        ((brand is null || Brands.Contains(brand)) && (formula is null || Formula == formula)) ||
        (Alias is not null && (brand is null || Alias.Brand == brand) && (formula is null || Alias.Formula == formula));
}

public sealed record DetergentRecipeAlias(string Brand, string Formula);

public sealed record DetergentRecipeSheet(double[] Widths, DetergentSheetCell[] Cells);

public sealed record DetergentCellStyle(string Font, double Size, bool Bold, string Ink, string Fill, bool Left, bool Wrap);

[Flags]
public enum DetergentCellEdges
{
    Left = 1,
    Top = 2,
    Right = 4,
    Bottom = 8,
}

public sealed record DetergentSheetCell(
    int Row, int Column, int RowSpan, int ColumnSpan, int Style, DetergentCellEdges Edges,
    string Text, string? Raw, bool Indicator);
