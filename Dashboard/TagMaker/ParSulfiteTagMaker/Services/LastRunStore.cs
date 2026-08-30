using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using ParSulfiteTagMaker.Models;

namespace ParSulfiteTagMaker.Services;

/// <summary>
/// One print run as it was sent to paper: the four lines every tag in it shared,
/// plus the number range, so the next run can carry on where this one stopped.
/// </summary>
public class TagRunRecord
{
    public DateTime PrintedAt { get; set; }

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

    /// <summary>Whether the run printed a comment under the date/shift line.</summary>
    public bool IncludeComment { get; set; }

    public bool ColourGranule { get; set; }

    /// <summary>Only meaningful alongside <see cref="ColourGranule"/>.</summary>
    public bool Needle { get; set; }

    public string Fragrance { get; set; } = string.Empty;

    public int FirstNumber { get; set; } = 1;
    public int Count { get; set; }
    public bool RepeatNumberAcrossRow { get; set; } = true;

    [JsonIgnore]
    public int LastNumber => FirstNumber + Count - 1;
}

/// <summary>
/// Remembers the run that was printed last, in a JSON file under %AppData%, so
/// the app opens on it instead of on an empty form. The dashboard could prefill
/// a tag from a recorded delivery; standing on its own, this is all the app
/// knows about what came before.
/// </summary>
public class LastRunStore
{
    private static readonly string StateDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ParSulfiteTagMaker");

    private static readonly string StateFilePath = Path.Combine(StateDirectory, "last-run.json");

    public LastRunStore()
    {
        Last = Load();
    }

    /// <summary>Null until something has been printed on this machine.</summary>
    public TagRunRecord? Last { get; private set; }

    public void Record(TagRunRecord run)
    {
        run.PrintedAt = DateTime.Now;
        Last = run;
        Save();
    }

    private static TagRunRecord? Load()
    {
        try
        {
            if (File.Exists(StateFilePath))
                return JsonSerializer.Deserialize<TagRunRecord>(File.ReadAllText(StateFilePath));
        }
        catch (Exception)
        {
            // Corrupt or unreadable state: open on an empty form rather than
            // refuse to start. Nothing here is the record of truth.
        }

        return null;
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(StateDirectory);
            var json = JsonSerializer.Serialize(Last, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(StateFilePath, json);
        }
        catch (Exception)
        {
            // A read-only profile must not cost the operator the sheets they just
            // printed; this is a convenience, not part of the output.
        }
    }
}
