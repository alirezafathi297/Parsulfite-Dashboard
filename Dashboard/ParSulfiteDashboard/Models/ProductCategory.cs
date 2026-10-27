namespace ParSulfiteDashboard.Models;

public enum ProductCategory
{
    Ravansaz,
    Shooyande,

    /// <summary>
    /// Merged into شوینده and no longer offered; kept so reports already on
    /// file still read. See <see cref="ProductCatalog.Current"/>.
    /// </summary>
    Builder,

    Metabisulfite,
}
