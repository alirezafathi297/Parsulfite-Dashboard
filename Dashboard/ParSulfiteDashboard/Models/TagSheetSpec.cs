using System;
using System.Collections.Generic;

namespace ParSulfiteDashboard.Models;

/// <summary>
/// Which tray of pre-cut paper a run is printed on. The colour is the paper's,
/// never the printer's — the app only ever lays down black.
/// </summary>
public enum TagPaper
{
    White,
    Blue,
    Pink,
    Yellow,
}

/// <summary>
/// The colour of the paper a run is meant to go on. Nothing is ever printed in
/// these colours — the sheets leave the printer white and the colour comes from
/// the stock in the tray — so this only ever reaches the screen.
/// </summary>
public enum PaperColour
{
    White,
    Blue,
    Pink,
    Yellow,
}

/// <summary>
/// One print run of product tags: the three lines every tag shares, plus the
/// range the running number covers and how it is laid out on the sheet.
/// </summary>
public class TagSheetSpec
{
    /// <summary>Six tag cells to an A5 sheet, two columns of three.</summary>
    public const int CellsPerPage = 6;

    /// <summary>
    /// The number is a two-digit position within a batch, so a run may not
    /// cross 99.
    /// </summary>
    public const int HighestNumber = 99;

    public string ProductCode { get; set; } = string.Empty;
    public string LabNo { get; set; } = string.Empty;

    public const string WithColourGranule = "با دانه رنگی";

    public const string WithoutColourGranule = "بدون دانه رنگی";

    public const string Needle = "نیدل";

    /// <summary>
    /// The bare word, for the one line that leaves the «بدون» to the opening
    /// part rather than saying it twice. See <see cref="FragrancePart"/>.
    /// </summary>
    public const string FragranceWord = "اسانس";

    public const string NoFragrance = $"بدون {FragranceWord}";

    /// <summary>The comment reads as one sentence, so its parts are joined by «و».</summary>
    private const string CommentSeparator = " و ";

    /// <summary>
    /// What the fragrance part may say. The first entry is the default, and it
    /// prints as an explicit "no fragrance" note rather than as nothing at all —
    /// a tag that says nothing about fragrance is a tag with the comment turned
    /// off altogether.
    /// </summary>
    public const string Karnak = "اسانس کارناک";
    public const string Rose = "اسانس رز";
    public const string LoshValley = "اسانس لوش والی";
    public const string Lemon = "اسانس لیمویی";

    public static readonly string[] FragranceOptions =
    {
        NoFragrance,
        Karnak,
        Rose,
        LoshValley,
        Lemon,
    };

    /// <summary>
    /// Which paper a fragrance goes on. Two of them share the blue stock; a run
    /// with no fragrance goes on plain white.
    /// </summary>
    public static PaperColour PaperFor(string fragrance) => fragrance switch
    {
        Karnak or LoshValley => PaperColour.Blue,
        Rose => PaperColour.Pink,
        Lemon => PaperColour.Yellow,
        _ => PaperColour.White,
    };

    /// <summary>What to call that paper when asking for it to be loaded.</summary>
    public static string PaperName(PaperColour paper) => paper switch
    {
        PaperColour.Blue => "آبی",
        PaperColour.Pink => "صورتی",
        PaperColour.Yellow => "زرد",
        _ => "سفید",
    };

    /// <summary>The date/shift line, e.g. "06/3-1".</summary>
    public string DateShift { get; set; } = string.Empty;

    /// <summary>The two bag weights a tag can carry, as they print.</summary>
    public const string ThreeKilograms = "3KG";
    public const string FiveKilograms = "5KG";

    /// <summary>
    /// The bag weight printed after the date/shift line, a little larger than
    /// it — <see cref="ThreeKilograms"/>, <see cref="FiveKilograms"/>, or empty
    /// for a run that states none.
    /// </summary>
    public string Weight { get; set; } = string.Empty;

    /// <summary>
    /// The comment under the date/shift line, already joined — for example
    /// «با دانه رنگی و نیدل و اسانس رز». Empty when the run carries no comment.
    /// </summary>
    public string Comment { get; set; } = string.Empty;

    /// <summary>
    /// The paper this run belongs on. It reaches the preview and the note under
    /// it; the sheets themselves are printed white whatever this says.
    /// </summary>
    public PaperColour Paper { get; set; } = PaperColour.White;

    /// <summary>
    /// Whether the sheet prints the dashed rules to cut the six tags apart on.
    /// </summary>
    public bool CutGuides { get; set; } = true;

    /// <summary>
    /// How the colour granule and نیدل read together — the four ways the picker
    /// offers, in its order:
    /// <code>
    /// بدون دانه رنگی
    /// بدون دانه رنگی و با نیدل
    /// با دانه رنگی
    /// با دانه رنگی و نیدل
    /// </code>
    /// The picker labels itself from this, so a button can never offer a wording
    /// the tag would not print.
    /// </summary>
    public static string GranuleAndNeedle(bool colourGranule, bool needle)
    {
        var granule = colourGranule ? WithColourGranule : WithoutColourGranule;

        if (!needle) return granule;

        // The «با» opening «با دانه رنگی» carries on to نیدل; «بدون دانه رنگی»
        // leaves it needing its own.
        return colourGranule
            ? $"{granule}{CommentSeparator}{Needle}"
            : $"{granule}{CommentSeparator}با {Needle}";
    }

    /// <summary>
    /// Reads the three settings out as one line: the colour granule and نیدل,
    /// then the fragrance, joined by «و».
    /// </summary>
    public static string BuildComment(bool colourGranule, bool needle, string fragrance)
    {
        var parts = new List<string> { GranuleAndNeedle(colourGranule, needle) };

        if (!string.IsNullOrEmpty(fragrance)) parts.Add(FragrancePart(colourGranule, needle, fragrance));

        return string.Join(CommentSeparator, parts);
    }

    /// <summary>
    /// How the fragrance joins the part before it.
    /// <para>
    /// Once a «با» has been said — «با دانه رنگی», or the «با» of «با نیدل» — it
    /// carries across the «و», so a fragrance is named as it stands and only
    /// «بدون اسانس» says a «بدون» of its own, to turn the sentence back around:
    /// «با دانه رنگی و بدون اسانس».
    /// </para>
    /// <para>
    /// With neither, the line has opened «بدون دانه رنگی» and it is that «بدون»
    /// which carries: a fragrance needs its own «با», and «بدون اسانس» drops to
    /// the bare word rather than repeating a «بدون» that is already there —
    /// «بدون دانه رنگی و اسانس», not «بدون دانه رنگی و بدون اسانس».
    /// </para>
    /// </summary>
    private static string FragrancePart(bool colourGranule, bool needle, string fragrance)
    {
        if (colourGranule || needle) return fragrance;

        return fragrance == NoFragrance ? FragranceWord : $"با {fragrance}";
    }

    public int FirstNumber { get; set; } = 1;

    /// <summary>How many numbers the run covers — not how many tags it prints.</summary>
    public int Count { get; set; } = CellsPerPage;

    /// <summary>
    /// When set, both cells in a row carry the same number, so every number is
    /// printed twice and a sheet holds three numbers:
    /// <code>1 1 / 2 2 / 3 3</code>
    /// When clear, each cell gets its own number, six to a sheet:
    /// <code>1 2 / 3 4 / 5 6</code>
    /// </summary>
    public bool RepeatNumberAcrossRow { get; set; } = true;

    /// <summary>
    /// Lays the numbers out for the way the run is cut, so the tags come off the
    /// guillotine already in order and nobody has to sort them by hand.
    /// <para>
    /// The whole run is cut as one block: the sheets go on the stack in order,
    /// the stack is cut down the gutter, the left half is put back on top of the
    /// right half, and the two horizontal cuts go through everything. That
    /// leaves three piles, and putting them top-row-first gives the finished
    /// deck. Where a number has to be printed to land at a given place in that
    /// deck is <see cref="CutOrderIndex"/>, and it depends on how many sheets
    /// the run is — a two-sheet run and a five-sheet one number differently.
    /// </para>
    /// <para>
    /// With <see cref="RepeatNumberAcrossRow"/> set there are two tags to a
    /// number, so the deck wanted is <c>1 1 2 2 3 3</c> and two neighbouring
    /// places in it share a number. Past one sheet those two places are no
    /// longer the two halves of a row, so the sheet stops reading
    /// <c>1 1 / 2 2</c> — the pair is put back together by the cut instead.
    /// </para>
    /// <para>A one-sheet run comes out the same either way.</para>
    /// </summary>
    public bool OrderForCutting { get; set; }

    public int TagsPerNumber => RepeatNumberAcrossRow ? 2 : 1;

    public int NumbersPerPage => CellsPerPage / TagsPerNumber;

    public int LastNumber => FirstNumber + Count - 1;

    public int TotalTags => Count * TagsPerNumber;

    public int PageCount => Math.Max(1, (int)Math.Ceiling(Count / (double)NumbersPerPage));

    /// <summary>
    /// The number printed in one cell of one sheet, or an empty string for the
    /// unused cells that pad out the last sheet.
    /// </summary>
    /// <param name="pageIndex">Zero-based sheet within the run.</param>
    /// <param name="cell">Zero-based cell, left to right along each row.</param>
    public string NumberForCell(int pageIndex, int cell)
    {
        var index = NumberIndex(pageIndex, cell);

        return index < 0 || index >= Count ? string.Empty : (FirstNumber + index).ToString();
    }

    /// <summary>Which of the run's numbers a cell carries, counted from the first.</summary>
    private int NumberIndex(int pageIndex, int cell)
    {
        // Laid out for the cut, a cell's number is the one wanted at the place
        // the cut sends it. Where every number is printed twice, each number
        // takes two neighbouring places in that deck — 1 1 2 2 3 3 — which is
        // the whole of what TagsPerNumber changes here.
        if (OrderForCutting) return CutOrderIndex(pageIndex, cell) / TagsPerNumber;

        // Laid out to read off the sheet, repeating across a row means the row
        // index picks the number; otherwise the cell does.
        var indexOnPage = RepeatNumberAcrossRow ? cell / 2 : cell;
        return pageIndex * NumbersPerPage + indexOnPage;
    }

    /// <summary>
    /// Where a cell ends up in the finished deck once the stacked run has been
    /// cut, which is the number it therefore has to be printed with.
    /// <para>
    /// Reading the cut backwards: the last thing done is stacking the three row
    /// piles, so the row is the coarsest term. Within a row pile, the left half
    /// of the stack sits above the right, so the column comes next — a whole
    /// run's worth of sheets deep, hence <see cref="PageCount"/>. The sheets
    /// themselves are only ever shuffled together, never apart, so the sheet
    /// index is the finest term. That is <c>row, column, sheet</c>, most
    /// significant first.
    /// </para>
    /// <para>
    /// Every cell of the run maps to its own place in the deck, so a run that
    /// does not fill its last sheet leaves the highest places empty: the blank
    /// tags are the bottom of the deck rather than gaps inside it.
    /// </para>
    /// </summary>
    private int CutOrderIndex(int pageIndex, int cell)
    {
        // Cells run left to right along each row, so the column is the low bit
        // of the cell index and the row is the rest.
        var column = cell % 2;
        var row = cell / 2;

        return row * 2 * PageCount + column * PageCount + pageIndex;
    }
}
