using System;
using System.Collections.Generic;
using System.Linq;
using ParSulfiteDashboard.Services;
using ParSulfiteDashboard.Utils;

namespace ParSulfiteDashboard.Models;

/// <summary>
/// One row of the history panel: a run said back in the operator's own terms —
/// what it was, how much of it there was, and when it went out — with the record
/// itself carried along so the row can put the run back in the form.
/// </summary>
public class RunHistoryEntry
{
    private RunHistoryEntry(TagRunRecord run)
    {
        Run = run;
    }

    public TagRunRecord Run { get; }

    /// <summary>Which tag the run was making — the badge at the head of the row.</summary>
    public string KindLabel { get; private init; } = string.Empty;

    /// <summary>
    /// Whether it was a list run. The row reads its title in the Persian font
    /// when it was, and in the Latin one when the title is a product code.
    /// </summary>
    public bool IsList { get; private init; }

    /// <summary>The one thing that names the run: its product code, or its label.</summary>
    public string Title { get; private init; } = string.Empty;

    /// <summary>What the run came to — numbers, sheets, the lines it shared.</summary>
    public string Detail { get; private init; } = string.Empty;

    /// <summary>When it went out, in Jalali, with the hour.</summary>
    public string When { get; private init; } = string.Empty;

    /// <summary>Whether it went to the printer or to a PDF.</summary>
    public string OutputLabel { get; private init; } = string.Empty;

    /// <summary>Segoe MDL2 glyph for that destination — a page, or a printer.</summary>
    public string OutputGlyph { get; private init; } = string.Empty;

    public static RunHistoryEntry From(TagRunRecord run)
    {
        var pdf = run.Output == RunOutput.Pdf;

        return new RunHistoryEntry(run)
        {
            IsList = run.Kind == TagKind.List,
            KindLabel = run.Kind == TagKind.List ? "لیست" : "شماره جامبو",
            Title = TitleOf(run),
            Detail = DetailOf(run),
            When = $"{PersianDate.Format(run.PrintedAt)} — {Persian(run.PrintedAt.ToString("HH:mm"))}",
            OutputLabel = pdf ? "PDF" : "چاپ",
            // Segoe MDL2 Assets: Document, then Print.
            OutputGlyph = pdf ? "" : "",
        };
    }

    private static string TitleOf(TagRunRecord run)
    {
        if (run.Kind == TagKind.List)
        {
            var label = string.Join(" / ", run.ListLines.Where(line => line.Length > 0));
            return label.Length > 0 ? label : "بدون متن";
        }

        return run.ProductCode.Length > 0 ? run.ProductCode : "بدون کد کالا";
    }

    private static string DetailOf(TagRunRecord run)
    {
        var parts = new List<string>();

        if (run.Kind == TagKind.List)
        {
            parts.Add($"{Persian(run.LinesPerSheet)} خط در برگ");
        }
        else
        {
            // A single-number run reads as the one number rather than as a range
            // from it to itself.
            parts.Add(run.Count > 1
                ? $"شماره {Persian(run.FirstNumber)} تا {Persian(run.LastNumber)}"
                : $"شماره {Persian(run.FirstNumber)}");

            if (run.Date.Length > 0)
                parts.Add(run.Shift.Length > 0 ? $"{run.Date}-{run.Shift}" : run.Date);

            if (run.Weight.Length > 0) parts.Add(run.Weight);

            if (run.LabNo.Length > 0) parts.Add($"Lab.No {run.LabNo}");

            if (run.IncludeComment)
                parts.Add(TagSheetSpec.BuildComment(run.ColourGranule, run.Needle, run.Fragrance));
        }

        // Sheets last: it is the size of the run, and it reads as the total once
        // everything the run was made of has been said. Older records were saved
        // without a count and simply leave it out.
        if (run.Sheets > 0) parts.Add($"{Persian(run.Sheets)} برگ");

        // A dash and not a middle dot: the parts either side of it are numbers as
        // often as not, and between two of them a dot reads as part of one —
        // «۶ خط در برگ · ۲ برگ» comes out looking like twenty sheets.
        return string.Join(" — ", parts);
    }

    private static string Persian(int value) => PersianDigits.ToPersian(value.ToString());

    private static string Persian(string value) => PersianDigits.ToPersian(value);
}
