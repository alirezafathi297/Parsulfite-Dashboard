using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using ParSulfiteDashboard.Models;

namespace ParSulfiteDashboard.Services;

/// <summary>Where a run's sheets went.</summary>
public enum RunOutput
{
    Printer,
    Pdf,
}

/// <summary>
/// One print run as it was sent to paper: the four lines every tag in it shared,
/// plus the number range, so the next run can carry on where this one stopped.
/// </summary>
public class TagRunRecord
{
    public DateTime PrintedAt { get; set; }

    /// <summary>
    /// Whether the run went to a printer or to a PDF. Records written before the
    /// app kept a history predate the choice and read as having been printed.
    /// </summary>
    public RunOutput Output { get; set; } = RunOutput.Printer;

    /// <summary>How many sheets the run came to.</summary>
    public int Sheets { get; set; }

    /// <summary>Which of the two tags the run was making.</summary>
    public TagKind Kind { get; set; } = TagKind.JumboNumber;

    /// <summary>The list tag's label, one entry per line, and how it was laid out.</summary>
    public List<string> ListLines { get; set; } = new();

    public int LinesPerSheet { get; set; } = ListSheetSpec.DefaultLinesPerSheet;

    public int SheetCount { get; set; } = 1;

    public string ProductCode { get; set; } = string.Empty;
    public string LabNo { get; set; } = string.Empty;

    /// <summary>Production date, month/day, e.g. "06/3".</summary>
    public string Date { get; set; } = string.Empty;

    public string Shift { get; set; } = string.Empty;

    /// <summary>
    /// The bag weight after the date/shift line, e.g. "5KG". Older records
    /// predate it and read as having had none.
    /// </summary>
    public string Weight { get; set; } = string.Empty;

    /// <summary>Whether the run printed a comment under the date/shift line.</summary>
    public bool IncludeComment { get; set; }

    /// <summary>
    /// Whether the sheets printed the dashed rules to cut them apart on. Older
    /// records predate the switch and are read as having had them.
    /// </summary>
    public bool CutGuides { get; set; } = true;

    public bool ColourGranule { get; set; }

    /// <summary>Only meaningful alongside <see cref="ColourGranule"/>.</summary>
    public bool Needle { get; set; }

    public string Fragrance { get; set; } = string.Empty;

    public int FirstNumber { get; set; } = 1;
    public int Count { get; set; }
    public bool RepeatNumberAcrossRow { get; set; } = true;

    /// <summary>
    /// Whether the run's numbers were laid out for the cut, so the tags came off
    /// the guillotine in order. Older records predate the choice and read as not
    /// having.
    /// </summary>
    public bool OrderForCutting { get; set; }

    [JsonIgnore]
    public int LastNumber => FirstNumber + Count - 1;
}

/// <summary>
/// The runs this machine has sent out, newest first, in a JSON file under
/// %AppData%. The app opens on the newest one instead of on an empty form, and
/// the history panel offers the rest back — a batch continued the next day, or a
/// tag reprinted exactly as it went out the first time.
/// <para>
/// Only the last <see cref="Capacity"/> are kept: this is a convenience for the
/// operator, not a production record, and the dashboard is where a delivery is
/// actually filed.
/// </para>
/// </summary>
public class RunHistoryStore
{
    /// <summary>How many runs back the panel can reach.</summary>
    public const int Capacity = 20;

    private static readonly string StateDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ParSulfiteTagMaker");

    private static readonly string HistoryFilePath = Path.Combine(StateDirectory, "history.json");

    /// <summary>
    /// What the app wrote before it kept more than one run. Read once, to carry
    /// the last run over into the history the first time a new build opens.
    /// </summary>
    private static readonly string LegacyFilePath = Path.Combine(StateDirectory, "last-run.json");

    private readonly List<TagRunRecord> _runs;

    public RunHistoryStore()
    {
        _runs = Load();
    }

    /// <summary>The runs, newest first. Empty until something has been printed.</summary>
    public IReadOnlyList<TagRunRecord> Runs => _runs;

    /// <summary>Null until something has been printed on this machine.</summary>
    public TagRunRecord? Last => _runs.Count > 0 ? _runs[0] : null;

    public void Record(TagRunRecord run)
    {
        run.PrintedAt = DateTime.Now;

        _runs.Insert(0, run);
        if (_runs.Count > Capacity) _runs.RemoveRange(Capacity, _runs.Count - Capacity);

        Save();
    }

    public void Clear()
    {
        _runs.Clear();
        Save();
    }

    private static List<TagRunRecord> Load()
    {
        try
        {
            if (File.Exists(HistoryFilePath))
            {
                var runs = JsonSerializer.Deserialize<List<TagRunRecord>>(File.ReadAllText(HistoryFilePath));
                if (runs is not null) return runs.Take(Capacity).ToList();
            }
            else if (File.Exists(LegacyFilePath))
            {
                var last = JsonSerializer.Deserialize<TagRunRecord>(File.ReadAllText(LegacyFilePath));
                if (last is not null) return new List<TagRunRecord> { last };
            }
        }
        catch (Exception)
        {
            // Corrupt or unreadable state: open on an empty form rather than
            // refuse to start. Nothing here is the record of truth.
        }

        return new List<TagRunRecord>();
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(StateDirectory);
            var json = JsonSerializer.Serialize(_runs, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(HistoryFilePath, json);
        }
        catch (Exception)
        {
            // A read-only profile must not cost the operator the sheets they just
            // printed; this is a convenience, not part of the output.
        }
    }
}
