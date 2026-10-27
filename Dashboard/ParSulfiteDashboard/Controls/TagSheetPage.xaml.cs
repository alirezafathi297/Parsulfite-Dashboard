using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ParSulfiteDashboard.Models;

namespace ParSulfiteDashboard.Controls;

/// <summary>
/// One A5 sheet of tags. The preview, the printer and the PDF all render this
/// same control, so a sheet can only ever come out one way.
/// </summary>
public partial class TagSheetPage : UserControl
{
    public TagSheetPage()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Believable tints for the coloured stock, not saturated ink — the point is
    /// to look like the paper the operator is about to load.
    /// </summary>
    private static readonly Brush BluePaper = Frozen("#CFE2F7");
    private static readonly Brush PinkPaper = Frozen("#F9D6E5");
    private static readonly Brush YellowPaper = Frozen("#FBEFB4");

    public static Brush PaperBrush(PaperColour paper) => paper switch
    {
        PaperColour.Blue => BluePaper,
        PaperColour.Pink => PinkPaper,
        PaperColour.Yellow => YellowPaper,
        _ => Brushes.White,
    };

    private static Brush Frozen(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    /// <summary>
    /// Paints the sheet as the paper it is meant to go on. Only the on-screen
    /// preview ever calls this: the sheets built for the printer and the PDF are
    /// left at the White their XAML gives them, because the colour has to come
    /// from the stock in the tray and not from ink.
    /// </summary>
    public void ShowPaper(PaperColour paper) => Background = PaperBrush(paper);

    /// <param name="pageIndex">Zero-based sheet within the run.</param>
    public void Apply(TagSheetSpec spec, int pageIndex)
    {
        var tags = new[] { Tag0, Tag1, Tag2, Tag3, Tag4, Tag5 };

        for (var cell = 0; cell < tags.Length; cell++)
            tags[cell].Apply(
                spec.ProductCode, spec.LabNo, spec.NumberForCell(pageIndex, cell), spec.DateShift,
                spec.Weight, spec.Comment);

        // The guides are ink like everything else here, so they follow the run
        // rather than the preview: a sheet built for the printer or the PDF
        // leaves them off just the same.
        var guides = spec.CutGuides ? Visibility.Visible : Visibility.Collapsed;
        ColumnCutGuide.Visibility = guides;
        FirstRowCutGuide.Visibility = guides;
        SecondRowCutGuide.Visibility = guides;
    }
}
