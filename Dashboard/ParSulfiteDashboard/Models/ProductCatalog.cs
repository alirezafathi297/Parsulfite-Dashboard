using System.Linq;

namespace ParSulfiteDashboard.Models;

public record ShooyandeBrand(string Name, string Code);

public static class ProductCatalog
{
    private const string Jumbo25BagUnit = "جامبو 25 کیسه";

    // Product codes are written in capitals on the delivery form.
    public static readonly string[] RavansazCodes = { "PS234-1", "PS234-2", "PSL-1", "PSL-2", "PSL-3", "PSL-4" };

    public static readonly string[] MetabisulfiteCodes =
    {
        "متابی سولفیت سدیم گرید یک",
        "متابی سولفیت سدیم گرید سه",
        "سولفیت سدیم گرید یک",
        "سولفیت سدیم گرید سه",
        "بی سولفیت مایع",
        "سولفات سدیم سبک(فروش)",
    };

    public const string MetabisulfiteJumboUnit = "جامبو یک تنی";

    public static readonly string[] MetabisulfiteUnits =
    {
        "کیلوگرم",
        "کیسه 20kg",
        "بشکه 200 کیلویی",
        MetabisulfiteJumboUnit,
        Jumbo25BagUnit,
    };

    public static string? RecommendedMetabisulfiteUnit(string? code) => code switch
    {
        "متابی سولفیت سدیم گرید یک" or "متابی سولفیت سدیم گرید سه"
            or "سولفیت سدیم گرید یک" or "سولفیت سدیم گرید سه" => "کیسه 20kg",
        "بی سولفیت مایع" => "بشکه 200 کیلویی",
        "سولفات سدیم سبک(فروش)" => "کیلوگرم",
        _ => null,
    };

    /// <summary>
    /// The weight a روانساز code ends in — «PSL-1» plus «W25» makes
    /// PSL-1-W25. A run whose weight is not one of these types its own.
    /// </summary>
    public static readonly string[] RavansazWeights = { "W25", "W500", "W1000" };

    /// <summary>What روانساز is delivered in, when it is not typed in.</summary>
    public static readonly string[] RavansazUnits =
    {
        "جامبو فله ای",
        Jumbo25BagUnit,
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
    public const string ShooyandeDefaultUnit = "جامبو 20 کیسه";

    public static readonly string[] ShooyandeUnits =
    {
        "کیسه ای",
        ShooyandeDefaultUnit,
        Jumbo25BagUnit,
        "جامبو 30 کیسه",
        "جامبو 50 کیسه",
        "جامبو فله ای",
        "کیلوگرم",
    };

    public static bool IsShooyandePs234(string formula) => formula is "PS234" or "PS234-1" or "PS234-2";

    public static string RecommendedShooyandeUnit(string formula, int weight) => weight switch
    {
        > 100 => "جامبو فله ای",
        _ when IsShooyandePs234(formula) => "جامبو 30 کیسه",
        3 or 5 => "کیسه ای",
        20 or 25 => Jumbo25BagUnit,
        10 => "جامبو 50 کیسه",
        _ => ShooyandeDefaultUnit,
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
