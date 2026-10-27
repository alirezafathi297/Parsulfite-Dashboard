using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using ParSulfiteDashboard.Models;

namespace ParSulfiteDashboard.Services;

/// <summary>
/// A category's starting Lab.No, used only until one of its lines is filed.
/// </summary>
public class CategoryState
{
    public int LabNo { get; set; }
    public DateTime LabNoDate { get; set; }

    /// <summary>No longer used; read so older files still load.</summary>
    public DateTime? LastDeliveryDate { get; set; }
}

/// <summary>
/// One line as earlier builds filed it, each registered on its own. Read only
/// to carry old data over into <see cref="DeliveryReport"/>s — see
/// <see cref="AppDataStore"/>.
/// </summary>
public class SubmissionRecord
{
    public DateTime EntryDate { get; set; }
    public ProductCategory Category { get; set; }
    public string ProductCode { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public string Unit { get; set; } = string.Empty;
    public int LabNo { get; set; }
    public byte[]? LabOfficerSignaturePng { get; set; }
    public byte[]? WarehouseReceiverSignaturePng { get; set; }
    public byte[]? ProductionDelivererSignaturePng { get; set; }
}

/// <summary>
/// The single data.json earlier builds kept every category in. Read only to
/// split it into the category files — see <see cref="AppDataStore"/>.
/// </summary>
public class AppState
{
    public Dictionary<string, CategoryState> CategoryState { get; set; } = new();

    public List<DeliveryReport> Reports { get; set; } = new();

    public List<SubmissionRecord>? Submissions { get; set; }
}

/// <summary>One category's file: its filed reports and its Lab.No seed.</summary>
public class CategoryFile
{
    /// <summary>Where Lab.No starts until the category's first line is filed.</summary>
    public CategoryState? LabNoSeed { get; set; }

    public List<DeliveryReport> Reports { get; set; } = new();
}

/// <summary>
/// Local prototype persistence: one JSON file per product category under
/// %AppData% — روانساز, شوینده and متابی سولفیت are kept apart, as the company
/// keeps them. Swap this for the real dashboard's data store once the
/// submission target is decided.
/// </summary>
public class AppDataStore
{
    private static readonly string StateDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ParSulfiteDashboard");

    /// <summary>Where earlier builds kept everything; split up on first run.</summary>
    private static readonly string LegacyFilePath = Path.Combine(StateDirectory, "data.json");

    /// <summary>The categories reported on, each in its own file.</summary>
    public static readonly ProductCategory[] Categories =
    {
        ProductCategory.Ravansaz,
        ProductCategory.Shooyande,
        ProductCategory.Metabisulfite,
    };

    /// <summary>
    /// Categories are written by name, so reordering the enum can never
    /// relabel what is already on file. Reading still accepts the numbers
    /// earlier builds wrote.
    /// </summary>
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly Random _random = new();
    private readonly Dictionary<ProductCategory, CategoryFile> _files = new();

    public AppDataStore()
    {
        foreach (var category in Categories)
            _files[category] = Load(category);

        if (SplitLegacyFile())
            foreach (var category in Categories) Save(category);
    }

    /// <summary>The file a category is kept in — بیلدر is kept with شوینده.</summary>
    private CategoryFile FileOf(ProductCategory category) => _files[ProductCatalog.Current(category)];

    private static string PathOf(ProductCategory category) => Path.Combine(StateDirectory, category switch
    {
        ProductCategory.Ravansaz => "ravansaz.json",
        ProductCategory.Metabisulfite => "metabisulfite.json",
        _ => "shooyande.json",
    });

    /// <summary>
    /// Lab.No is shared by every line of a category on a given day, and goes up
    /// by one every working day. It is counted from the category's filed line
    /// nearest the date — so a number corrected by hand and filed is the one
    /// later days count on from — and only from the seed until one is filed.
    /// First-ever use seeds a random starting number (prototype stand-in for
    /// imported history).
    /// </summary>
    public int GetLabNoForToday(ProductCategory category, DateTime date)
    {
        var day = date.Date;
        var file = FileOf(category);

        var filed = file.Reports
            .SelectMany(r => r.Lines
                .Where(l => l.LabNo > 0)
                .Select(l => (Date: r.ReportDate.Date, r.SubmittedAt, l.LabNo)))
            .OrderBy(a => a.Date)
            .ThenBy(a => a.SubmittedAt)
            .ToList();

        if (filed.Count > 0)
        {
            var before = filed.LastOrDefault(a => a.Date <= day);
            if (before != default) return before.LabNo + WorkingDaysBetween(before.Date, day);

            // Only later reports: count back from the first of them.
            var after = filed[0];
            return Math.Max(1, after.LabNo - WorkingDaysBetween(day, after.Date));
        }

        if (file.LabNoSeed is not { } seed)
        {
            seed = new CategoryState { LabNo = _random.Next(1000, 9999), LabNoDate = day };
            file.LabNoSeed = seed;
            Save(ProductCatalog.Current(category));
        }

        return seed.LabNoDate.Date <= day
            ? seed.LabNo + WorkingDaysBetween(seed.LabNoDate.Date, day)
            : Math.Max(1, seed.LabNo - WorkingDaysBetween(day, seed.LabNoDate.Date));
    }

    /// <summary>Fridays are the factory's day off; every other day moves Lab.No on.</summary>
    private static bool IsWorkingDay(DateTime day) => day.DayOfWeek != DayOfWeek.Friday;

    /// <summary>Working days after <paramref name="from"/>, up to and including <paramref name="to"/>.</summary>
    private static int WorkingDaysBetween(DateTime from, DateTime to)
    {
        var count = 0;
        for (var day = from.AddDays(1); day <= to; day = day.AddDays(1))
            if (IsWorkingDay(day)) count++;

        return count;
    }

    /// <summary>
    /// The category's report filed most recently, which its next one is
    /// suggested from. Null until one has been registered on this machine.
    /// </summary>
    public DeliveryReport? LatestReport(ProductCategory category) => FileOf(category).Reports
        .OrderBy(r => r.ReportDate)
        .ThenBy(r => r.SubmittedAt)
        .LastOrDefault();

    /// <summary>
    /// The شماره a report for <paramref name="date"/> should carry. The count is
    /// shared by every category: a day that already has a numbered report keeps
    /// that number, so every page of it matches; otherwise it is one past the
    /// last earlier day that had one — the count goes up once per working day,
    /// however many days lie between. Null until some report has been given a
    /// number to count on from.
    /// </summary>
    /// <returns>
    /// The number, and the report it was worked out from — which the form uses
    /// to say where the number came from. Both null when there is none yet.
    /// </returns>
    public (int? Number, DeliveryReport? Basis) SuggestReportNumber(DateTime date)
    {
        var day = date.Date;
        var numbered = _files.Values
            .SelectMany(f => f.Reports)
            .Where(r => r.Number is > 0)
            .OrderBy(r => r.ReportDate)
            .ThenBy(r => r.SubmittedAt)
            .ToList();

        var sameDay = numbered.LastOrDefault(r => r.ReportDate.Date == day);
        if (sameDay is not null) return (sameDay.Number, sameDay);

        var previous = numbered.LastOrDefault(r => r.ReportDate.Date < day);

        return previous is null ? (null, null) : (previous.Number + 1, previous);
    }

    /// <summary>
    /// Files a finished report in its category's file. Its lines' Lab.No are
    /// what later days count on from — see <see cref="GetLabNoForToday"/>.
    /// </summary>
    public void RecordReport(DeliveryReport report)
    {
        report.Category = ProductCatalog.Current(report.Category);
        report.SubmittedAt = DateTime.Now;

        FileOf(report.Category).Reports.Add(report);
        Save(report.Category);
    }

    /// <summary>
    /// Moves what earlier builds kept in the one data.json into the category
    /// files: a report that mixed categories becomes one report per category,
    /// keeping its date, number and signatures. The old file is kept beside
    /// them, renamed, rather than deleted. Returns whether there was anything
    /// to move.
    /// </summary>
    private bool SplitLegacyFile()
    {
        if (!File.Exists(LegacyFilePath)) return false;

        AppState? legacy;
        try
        {
            legacy = JsonSerializer.Deserialize<AppState>(File.ReadAllText(LegacyFilePath), JsonOptions);
        }
        catch (Exception)
        {
            // Unreadable: leave it where it is rather than lose it.
            return false;
        }

        if (legacy is null) return false;

        CarryOverSubmissions(legacy);

        foreach (var report in legacy.Reports)
        {
            var parts = report.Lines.GroupBy(l => ProductCatalog.Current(l.Category)).ToList();

            foreach (var part in parts)
            {
                FileOf(part.Key).Reports.Add(new DeliveryReport
                {
                    // A report that was of one category keeps its identity.
                    Id = parts.Count == 1 ? report.Id : Guid.NewGuid(),
                    Category = part.Key,
                    ReportDate = report.ReportDate,
                    Number = report.Number,
                    SubmittedAt = report.SubmittedAt,
                    Lines = part.ToList(),
                    LabOfficerSignature = report.LabOfficerSignature,
                    WarehouseReceiverSignature = report.WarehouseReceiverSignature,
                    ProductionDelivererSignature = report.ProductionDelivererSignature,
                });
            }
        }

        foreach (var (key, seed) in legacy.CategoryState)
        {
            if (!Enum.TryParse<ProductCategory>(key, out var category)) continue;

            var file = FileOf(category);
            file.LabNoSeed ??= seed;
        }

        File.Move(LegacyFilePath, LegacyFilePath + ".migrated", overwrite: true);
        return true;
    }

    /// <summary>
    /// Turns lines filed one at a time by the earliest builds into reports —
    /// one per date, in the order they were entered — so nothing already
    /// registered is lost.
    /// </summary>
    private static void CarryOverSubmissions(AppState state)
    {
        if (state.Submissions is not { Count: > 0 } submissions) return;

        foreach (var day in submissions.GroupBy(s => s.EntryDate.Date))
        {
            // A form only has room for so many rows, so a busy day becomes
            // as many reports as it takes.
            foreach (var chunk in day.Chunk(DeliveryReport.MaxLines))
            {
                var first = chunk[0];

                state.Reports.Add(new DeliveryReport
                {
                    ReportDate = day.Key,
                    SubmittedAt = day.Key,
                    Lines = chunk.Select(s => new ReportLine
                    {
                        Category = s.Category,
                        ProductCode = s.ProductCode,
                        Quantity = s.Quantity,
                        Unit = s.Unit,
                        LabNo = s.LabNo,
                    }).ToList(),
                    LabOfficerSignature = first.LabOfficerSignaturePng is { Length: > 0 },
                    WarehouseReceiverSignature = first.WarehouseReceiverSignaturePng is { Length: > 0 },
                    ProductionDelivererSignature = first.ProductionDelivererSignaturePng is { Length: > 0 },
                });
            }
        }

        state.Submissions = null;
    }

    private static CategoryFile Load(ProductCategory category)
    {
        var path = PathOf(category);

        try
        {
            if (File.Exists(path))
            {
                var loaded = JsonSerializer.Deserialize<CategoryFile>(File.ReadAllText(path), JsonOptions);
                if (loaded is not null) return loaded;
            }
        }
        catch (Exception)
        {
            // Corrupt or unreadable file: start the category fresh rather than
            // crash the form.
        }

        return new CategoryFile();
    }

    private void Save(ProductCategory category)
    {
        Directory.CreateDirectory(StateDirectory);
        var json = JsonSerializer.Serialize(FileOf(category), JsonOptions);
        File.WriteAllText(PathOf(category), json);
    }
}
