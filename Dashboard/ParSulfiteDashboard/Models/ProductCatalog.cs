using System.Linq;

namespace ParSulfiteDashboard.Models;

public record ShooyandeBrand(string Name, string Code);

public static class ProductCatalog
{
    // Product codes are written in capitals on the delivery form.
    public static readonly string[] RavansazCodes = { "PS234-1", "PS234-2", "PSL1", "PSL2", "PSL3" };

    public static readonly string[] BuilderCodes = { "PS234-4" };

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
        ProductCategory.Shooyande => "شوینده",
        ProductCategory.Builder => "بیلدر",
        _ => category.ToString(),
    };
}
