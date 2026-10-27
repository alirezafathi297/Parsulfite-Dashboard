using System.Windows;
using System.Windows.Controls;

namespace ParSulfiteDashboard.Controls;

/// <summary>
/// One tag off the sheet. Everything on it is a plain string: the sheet decides
/// what the running number is, the tag only prints it.
/// </summary>
public partial class ProductTag : UserControl
{
    public ProductTag()
    {
        InitializeComponent();
    }

    /// <summary>Between the date/shift and the weight. Set from code, so WPF keeps all three spaces.</summary>
    private const string WeightGap = "   ";

    public void Apply(string productCode, string labNo, string number, string dateShift, string weight, string comment)
    {
        ProductCodeText.Text = productCode;
        LabNoText.Text = labNo;
        NumberText.Text = number;

        // The gap only opens when there is something either side of it, so a
        // run with no date or no weight does not print off-centre.
        DateShiftRun.Text = dateShift;
        WeightGapRun.Text = dateShift.Length > 0 && weight.Length > 0 ? WeightGap : string.Empty;
        WeightRun.Text = weight;

        // A run with no comment collapses the line rather than leaving a blank
        // one, which would push the rest of the tag off centre.
        CommentText.Text = comment;
        CommentText.Visibility = string.IsNullOrEmpty(comment) ? Visibility.Collapsed : Visibility.Visible;

        // Unused cells on the last sheet stay blank rather than printing a frame
        // around nothing.
        Visibility = string.IsNullOrEmpty(number) ? Visibility.Hidden : Visibility.Visible;
    }
}
