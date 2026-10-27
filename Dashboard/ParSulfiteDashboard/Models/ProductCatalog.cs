using System.Linq;

namespace ParSulfiteDashboard.Models;

public record ShooyandeBrand(string Name, string Code);

public static class ProductCatalog
{
    // Product codes are written in capitals on the delivery form.
    public static readonly string[] RavansazCodes = { "PS234-1", "PS234-2", "PSL-1", "PSL-2", "PSL-3", "PSL-4" };

    public static readonly string[] MetabisulfiteCodes = { "SMBS" };

    /// <summary>
    /// The weight a روانساز code ends in — «PSL-1» plus «W25» makes
    /// PSL-1-W25. A run whose weight is not one of these types its own.
    /// </summary>
    public static readonly string[] RavansazWeights = { "W25", "W500", "W1000" };

    /// <summary>What روانساز is delivered in, when it is not typed in.</summary>
    public static readonly string[] RavansazUnits =
    {
        "جامبو فله ای",
        "جامبو 45 کیسه",
        "جامبو 50 کیسه",
    };

    /// <summary>
    /// The unit a روانساز product usually goes out in at a weight: bags of 25
    /// fill a جامبو of 45 — PS234-1's of 50 — and 500 and 1000 go out loose.
    /// Null for any other weight, which keeps whatever unit is already set.
    /// </summary>
    public static string? RecommendedRavansazUnit(string code, string? weight) => weight?.ToUpperInvariant() switch
    {
        "W25" when code.Equals("PS234-1", System.StringComparison.OrdinalIgnoreCase) => "جامبو 50 کیسه",
        "W25" => "جامبو 45 کیسه",
        "W500" or "W1000" => "جامبو فله ای",
        _ => null,
    };

    /// <summary>
    /// The last entry of a picker that also lets a value be typed. Picking it
    /// opens the box beside it.
    /// </summary>
    public const string CustomOption = "سفارشی";

    public static readonly ShooyandeBrand[] ShooyandeBrands =
    {
        new("سلطان", "SL"),
        new("بلوئن", "BL"),
        new("ژیارگل", "ZH"),
        new("کارن", "KA"),
    };

    public static readonly string[] ActiveOptions = Enumerable.Range(1, 17).Select(i => $"A{i}").ToArray();

    public static readonly string[] Units =
    {
        "جامبو 20 کیسه",
        "جامبو 45 کیسه",
        "جامبو 50 کیسه",
        "جامبو یک تنی",
        "جامبو نیم تنی",
    };

    public static string DisplayName(ProductCategory category) => category switch
    {
        ProductCategory.Ravansaz => "روانساز",
        ProductCategory.Shooyande or ProductCategory.Builder => "شوینده",
        ProductCategory.Metabisulfite => "متابی سولفیت",
        _ => category.ToString(),
    };

    /// <summary>The category a line belongs to now: بیلدر has been folded into شوینده.</summary>
    public static ProductCategory Current(ProductCategory category) =>
        category == ProductCategory.Builder ? ProductCategory.Shooyande : category;
}
