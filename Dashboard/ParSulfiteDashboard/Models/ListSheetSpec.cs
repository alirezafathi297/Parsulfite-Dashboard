using System;
using System.Collections.Generic;
using System.Linq;

namespace ParSulfiteDashboard.Models;

/// <summary>Which of the two tags a run is making.</summary>
public enum TagKind
{
    /// <summary>The jumbo-number tag off اتیکت.docx — six to a sheet.</summary>
    JumboNumber,

    /// <summary>The plain list tag — a short label, repeated down the sheet.</summary>
    List,
}

/// <summary>
/// One run of list tags. A label is one to three typed lines — «برگشتی F21» on
/// its own, or «سولفات سدیم / سبک / 1405/05/23» — repeated down the sheet, every
/// one identical. Nothing on it varies from row to row, so there is no numbering
/// to work out.
/// </summary>
public class ListSheetSpec
{
    /// <summary>How many text lines an A5 sheet may be split into.</summary>
    public const int MinLinesPerSheet = 2;

    public const int MaxLinesPerSheet = 10;

    /// <summary>A label is at most three lines.</summary>
    public const int MaxLinesPerTag = 3;

    /// <summary>
    /// The opening split. Six is the one count in range that divides by one,
    /// two and three alike, so changing the label's height never has to move
    /// it to something the operator did not pick.
    /// </summary>
    public const int DefaultLinesPerSheet = 6;

    /// <summary>A guard against a typo in the count turning into a ream of paper.</summary>
    public const int HighestSheetCount = 99;

    /// <summary>The label, one entry per line. One to three of them.</summary>
    public IReadOnlyList<string> Lines { get; set; } = new[] { string.Empty };

    /// <summary>Text lines on a sheet — a whole number of labels' worth.</summary>
    public int LinesPerSheet { get; set; } = DefaultLinesPerSheet;

    public int SheetCount { get; set; } = 1;

    /// <summary>
    /// Whether the sheet prints the dashed rules to cut the labels apart on.
    /// </summary>
    public bool CutGuides { get; set; } = true;

    public int LinesPerTag => Math.Max(1, Lines.Count);

    /// <summary>
    /// A label may not be split across the fold, so the sheet holds as many
    /// whole labels as its line count allows.
    /// </summary>
    public int TagsPerPage => Math.Max(1, LinesPerSheet / LinesPerTag);

    public int PageCount => Math.Max(1, SheetCount);

    public int TotalTags => PageCount * TagsPerPage;

    /// <summary>True once at least one line has been typed.</summary>
    public bool HasText => Lines.Any(line => !string.IsNullOrWhiteSpace(line));

    /// <summary>
    /// The line counts a sheet may be split into for a label of this height.
    /// A three-line label only fits a sheet split into a multiple of three, so
    /// the picker offers 3, 6 and 9 rather than letting a run be set up that
    /// would leave a label hanging off the bottom.
    /// </summary>
    public static IReadOnlyList<int> LineCountsFor(int linesPerTag)
    {
        var step = Math.Max(1, linesPerTag);

        return Enumerable
            .Range(MinLinesPerSheet, MaxLinesPerSheet - MinLinesPerSheet + 1)
            .Where(lines => lines % step == 0)
            .ToList();
    }

    /// <summary>
    /// The nearest line count that still divides evenly, for when the label
    /// grows or shrinks under a count that no longer fits it.
    /// </summary>
    public static int NearestLineCount(int wanted, int linesPerTag)
    {
        var options = LineCountsFor(linesPerTag);

        return options
            .OrderBy(lines => Math.Abs(lines - wanted))
            .ThenByDescending(lines => lines)
            .First();
    }
}
