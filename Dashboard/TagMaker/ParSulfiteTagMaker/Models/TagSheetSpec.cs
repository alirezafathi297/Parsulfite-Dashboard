using System;
using System.Collections.Generic;

namespace ParSulfiteTagMaker.Models;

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

    public const string NoFragrance = "بدون اسانس";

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
    /// Without the colour granule and without needle, the fragrance reads «با اسانس ...»;
    /// when needle is present, the «با» from «با نیدل» already opens the sentence for
    /// the fragrance. With colour granule, the «با» at the start already carries the sentence.
    /// «بدون اسانس» is never prefixed.
    /// </summary>
    private static string FragrancePart(bool colourGranule, bool needle, string fragrance) =>
        fragrance == NoFragrance ? fragrance : (colourGranule || needle) ? fragrance : $"با {fragrance}";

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
        // Repeating across a row means the row index picks the number; otherwise
        // the cell does.
        var indexOnPage = RepeatNumberAcrossRow ? cell / 2 : cell;
        var index = pageIndex * NumbersPerPage + indexOnPage;

        return index < 0 || index >= Count ? string.Empty : (FirstNumber + index).ToString();
    }
}
