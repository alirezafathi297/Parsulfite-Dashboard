using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using ParSulfiteDashboard.Utils;

namespace ParSulfiteDashboard.Models;

internal sealed record PackagingSupply(string Name, string Code)
{
    public string Category { get; init; } = string.Empty;
    public string CategoryForeground { get; init; } = "#000000";
    public string DescriptionFill { get; init; } = "Transparent";
    public double DescriptionPointSize { get; init; } = 10;
    public double CodePointSize { get; init; } = 10;
    public bool UseRoyaDescriptionFont { get; init; }
    public double DescriptionFontSize => DescriptionPointSize * 96 / 72;
    public double CodeFontSize => CodePointSize * 96 / 72;

    public override string ToString() => Name;
}

internal sealed record PackagingRequestHeader(
    DateTime Date, string Number,
    ImageSource? ProductionSupervisor, ImageSource? ApprovedBy,
    ImageSource? DeliveredBy, ImageSource? ReceivedBy, ImageSource? WarehouseSupervisor);

internal sealed class PackagingRequestLine(int number) : INotifyPropertyChanged
{
    public const int SlotCount = 5;
    private PackagingSupply? _item;
    private string _packageCount = string.Empty;
    private string _quantity = string.Empty;
    private string _category = string.Empty;
    private string _rowLabel = PersianDigits.ToPersian(number.ToString());

    public string RowLabel => _rowLabel;
    public PackagingSupply? Item { get => _item; set => Update(ref _item, value); }
    public string PackageCount { get => _packageCount; set => Update(ref _packageCount, value); }
    public string Quantity { get => _quantity; set => Update(ref _quantity, value); }
    public string Category { get => _category; set => Update(ref _category, value); }

    public event PropertyChangedEventHandler? PropertyChanged;

    public void SetRowNumber(int rowNumber) => Update(ref _rowLabel, PersianDigits.ToPersian(rowNumber.ToString()), nameof(RowLabel));

    private void Update<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
