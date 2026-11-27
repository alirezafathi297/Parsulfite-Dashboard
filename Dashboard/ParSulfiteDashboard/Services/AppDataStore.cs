using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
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

    /// <summary>The start date for numbering before a report supplies the baseline. Stored with روانساز.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTime? DailyNumberStartDate { get; set; }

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
    private string LegacyFilePath => Path.Combine(_stateDirectory, "data.json");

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
    private readonly HashSet<ProductCategory> _unreadableCategories = new();
    private readonly string _stateDirectory;

    public AppDataStore(string? stateDirectory = null)
    {
        _stateDirectory = stateDirectory ?? StateDirectory;
        foreach (var category in Categories)
            _files[category] = Load(category);

        SplitLegacyFile();
    }

    /// <summary>The file a category is kept in — بیلدر is kept with شوینده.</summary>
    private CategoryFile FileOf(ProductCategory category) => _files[ProductCatalog.Current(category)];

    private string PathOf(ProductCategory category) => Path.Combine(_stateDirectory, category switch
    {
        ProductCategory.Ravansaz => "ravansaz.json",
        ProductCategory.Metabisulfite => "metabisulfite.json",
        _ => "shooyande.json",
    });

    /// <summary>
    /// Lab.No goes up by one after each report submitted for this category,
    /// including multiple reports on the same day. Dates and gaps between
    /// reports do not change it. A corrected number becomes the new basis
    /// when submitted; removed reports remain numbering references.
    /// First-ever use seeds a random starting number (prototype stand-in for
    /// imported history).
    /// </summary>
    public int GetNextLabNo(ProductCategory category)
    {
        if (ProductCatalog.Current(category) == ProductCategory.Metabisulfite) return 0;
        var file = FileOf(category);

        var lastLabNo = file.Reports
            .OrderBy(r => r.SubmittedAt)
            .ThenBy(r => r.ReportDate)
            .SelectMany(r => r.Lines)
            .Where(line => line.LabNo > 0)
            .Select(line => line.LabNo)
            .LastOrDefault();

        if (lastLabNo > 0) return lastLabNo + 1;

        if (file.LabNoSeed is not { } seed)
        {
            seed = new CategoryState { LabNo = _random.Next(1000, 9999), LabNoDate = DateTime.Today };
            file.LabNoSeed = seed;
            try { Save(ProductCatalog.Current(category)); }
            catch (IOException) { /* Keep the seed for this session. */ }
            catch (UnauthorizedAccessException) { /* Keep the seed for this session. */ }
        }

        return seed.LabNo;
    }

    /// <summary>
    /// The category's report filed most recently, which its next one is
    /// suggested from. Null until one has been registered on this machine.
    /// </summary>
    public DeliveryReport? LatestReport(ProductCategory category) => FileOf(category).Reports
        .Where(report => !report.IsDeleted)
        .OrderBy(r => r.ReportDate)
        .ThenBy(r => r.SubmittedAt)
        .LastOrDefault();

    /// <summary>Saved reports, newest first. History gets copies so browsing cannot change filed data.</summary>
    public IReadOnlyList<DeliveryReport> GetReports(ProductCategory? category = null)
    {
        var reports = category is { } selected
            ? FileOf(selected).Reports.AsEnumerable()
            : _files.Values.SelectMany(file => file.Reports);
        return reports.Where(report => !report.IsDeleted).OrderByDescending(report => report.ReportDate)
            .ThenByDescending(report => report.SubmittedAt)
            .Select(report => new DeliveryReport
            {
                Id = report.Id,
                Category = ProductCatalog.Current(report.Category),
                ReportDate = report.ReportDate,
                Number = report.Number,
                SubmittedAt = report.SubmittedAt,
                LabOfficerSignature = report.LabOfficerSignature,
                WarehouseReceiverSignature = report.WarehouseReceiverSignature,
                ProductionDelivererSignature = report.ProductionDelivererSignature,
                Lines = report.Lines.Select(line => new ReportLine
                {
                    Category = ProductCatalog.Current(line.Category),
                    ProductCode = line.ProductCode,
                    Quantity = line.Quantity,
                    Unit = line.Unit,
                    LabNo = line.LabNo,
                    VoucherRowIndex = line.VoucherRowIndex,
                }).ToList(),
            }).ToList();
    }

    /// <summary>
    /// Reuse the selected date's number, or advance once from the latest earlier
    /// numbered report. Removed reports remain numbering references.
    /// </summary>
    public int GetReportNumber(DateTime date)
    {
        var day = date.Date;
        var latest = _files.Values
            .SelectMany(file => file.Reports)
            .Where(report => report.Number is > 0 && report.ReportDate.Date <= day)
            .OrderBy(report => report.ReportDate.Date)
            .ThenBy(report => report.SubmittedAt)
            .LastOrDefault();
        if (latest?.Number is int number)
            return latest.ReportDate.Date == day || number == int.MaxValue ? number : number + 1;

        var seedFile = FileOf(ProductCategory.Ravansaz);
        if (seedFile.DailyNumberStartDate is null)
        {
            seedFile.DailyNumberStartDate = DateTime.Today;
            try { Save(ProductCategory.Ravansaz); }
            catch (IOException) { /* Keep the start date for this session. */ }
            catch (UnauthorizedAccessException) { /* Keep the start date for this session. */ }
        }

        return 1 + Math.Max(0, (day - seedFile.DailyNumberStartDate.Value.Date).Days);
    }

    /// <summary>
    /// Files a finished report in its category's file. Its lines' Lab.No are
    /// what the category's next report counts on from — see <see cref="GetNextLabNo"/>.
    /// </summary>
    public void RecordReport(DeliveryReport report)
    {
        var previousCategory = report.Category;
        var previousSubmittedAt = report.SubmittedAt;
        report.Category = ProductCatalog.Current(report.Category);
        report.SubmittedAt = DateTime.Now;

        var reports = FileOf(report.Category).Reports;
        var addedIndex = reports.Count;
        reports.Add(report);
        try { Save(report.Category); }
        catch
        {
            reports.RemoveAt(addedIndex);
            report.Category = previousCategory;
            report.SubmittedAt = previousSubmittedAt;
            throw;
        }
    }

    /// <summary>Updates a saved voucher while preserving its identity, headers and submission time.</summary>
    public bool UpdateReportLines(ProductCategory category, Guid id, IReadOnlyList<ReportLine> lines)
    {
        category = ProductCatalog.Current(category);
        var report = FileOf(category).Reports.FirstOrDefault(item => item.Id == id && !item.IsDeleted);
        if (report is null) return false;
        if (lines.Count is < 1 or > DeliveryReport.MaxLines
            || lines.Any(line => ProductCatalog.Current(line.Category) != category
                || string.IsNullOrWhiteSpace(line.ProductCode) || string.IsNullOrWhiteSpace(line.Unit)
                || line.Quantity <= 0 || (category != ProductCategory.Metabisulfite && line.LabNo <= 0))
            || lines.Select((line, index) => line.VoucherRowIndex ?? index).Any(row => row is < 0 or >= DeliveryReport.MaxLines)
            || lines.Select((line, index) => line.VoucherRowIndex ?? index).Distinct().Count() != lines.Count)
            throw new ArgumentException("ردیف‌های گزارش معتبر نیستند.", nameof(lines));

        var previousLines = report.Lines;
        report.Lines = lines.Select(line => new ReportLine
        {
            Category = category,
            ProductCode = line.ProductCode,
            Quantity = line.Quantity,
            Unit = line.Unit,
            LabNo = line.LabNo,
            VoucherRowIndex = line.VoucherRowIndex,
        }).ToList();
        try { Save(category); }
        catch
        {
            report.Lines = previousLines;
            throw;
        }
        return true;
    }

    /// <summary>Removes one report from history without reusing its report or Lab.No numbers.</summary>
    public bool RemoveReport(ProductCategory category, Guid id)
    {
        var report = FileOf(category).Reports.FirstOrDefault(item => item.Id == id && !item.IsDeleted);
        if (report is null) return false;
        report.IsDeleted = true;
        try { Save(ProductCatalog.Current(category)); }
        catch
        {
            report.IsDeleted = false;
            throw;
        }
        return true;
    }

    /// <summary>
    /// Moves what earlier builds kept in the one data.json into the category
    /// files: a report that mixed categories becomes one report per category,
    /// keeping its date, number and signatures. The old file is kept beside
    /// them, renamed only after all category files have been written.
    /// </summary>
    private void SplitLegacyFile()
    {
        try
        {
            if (!File.Exists(LegacyFilePath)) return;
            var json = File.ReadAllText(LegacyFilePath);
            var legacy = JsonSerializer.Deserialize<AppState>(json, JsonOptions);
            if (legacy?.Reports is not { } reports || !reports.All(IsReadableReport)
                || legacy.Submissions?.Any(submission => submission is null
                    || submission.ProductCode is null || submission.Unit is null) == true
                || legacy.CategoryState is null)
                return;

            // Generated IDs must remain stable if a write succeeds for one
            // category and the migration must be retried on the next launch.
            using var document = JsonDocument.Parse(json);
            var storedReports = document.RootElement.TryGetProperty("Reports", out var stored)
                ? stored.EnumerateArray().ToArray()
                : Array.Empty<JsonElement>();
            var sourceHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json)));
            CarryOverSubmissions(legacy);
            if (reports.SelectMany(report => report.Lines)
                .Any(line => !Categories.Contains(ProductCatalog.Current(line.Category))))
                return;

            MergeLegacyReports(reports, storedReports, sourceHash);
            foreach (var (key, seed) in legacy.CategoryState)
            {
                if (!Enum.TryParse<ProductCategory>(key, out var category)
                    || !Categories.Contains(ProductCatalog.Current(category)))
                    continue;
                FileOf(category).LabNoSeed ??= seed;
            }

            foreach (var category in Categories) Save(category);
            File.Move(LegacyFilePath, LegacyFilePath + ".migrated", overwrite: true);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            // Keep the source available when it cannot be read or fully migrated.
        }
    }

    private void MergeLegacyReports(List<DeliveryReport> reports, JsonElement[] storedReports, string sourceHash)
    {
        for (var index = 0; index < reports.Count; index++)
        {
            var report = reports[index];
            var parts = report.Lines.GroupBy(l => ProductCatalog.Current(l.Category)).ToList();

            foreach (var part in parts)
            {
                var hasStoredId = parts.Count == 1 && index < storedReports.Length
                    && storedReports[index].TryGetProperty("Id", out var idProperty)
                    && idProperty.ValueKind == JsonValueKind.String && report.Id != Guid.Empty;
                var id = hasStoredId ? report.Id : new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(
                    FormattableString.Invariant($"{sourceHash}:{index}:{(int)part.Key}"))).AsSpan(0, 16));
                var destination = FileOf(part.Key).Reports;
                if (destination.Any(existing => existing.Id == id)) continue;

                destination.Add(new DeliveryReport
                {
                    Id = id,
                    IsDeleted = report.IsDeleted,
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

    private CategoryFile Load(ProductCategory category)
    {
        var path = PathOf(category);

        try
        {
            var loaded = JsonSerializer.Deserialize<CategoryFile>(File.ReadAllText(path), JsonOptions);
            if (loaded?.Reports is { } reports && reports.All(IsReadableReport)) return loaded;
            _unreadableCategories.Add(category);
        }
        catch (FileNotFoundException) { }
        catch (DirectoryNotFoundException) { }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            _unreadableCategories.Add(category);
        }

        return new CategoryFile();
    }

    private static bool IsReadableReport(DeliveryReport? report) => report?.Lines is { } lines
        && lines.All(line => line is not null && line.ProductCode is not null && line.Unit is not null
            && (line.VoucherRowIndex is null or >= 0 and < DeliveryReport.MaxLines))
        && report.PositionedLines().Select(item => item.Row).Distinct().Count() == lines.Count;

    private void Save(ProductCategory category)
    {
        if (_unreadableCategories.Contains(category))
            throw new IOException($"فایل تاریخچه خوانده نشد و برای حفظ داده‌ها بازنویسی نشد: {PathOf(category)}");

        Directory.CreateDirectory(_stateDirectory);
        var json = JsonSerializer.Serialize(FileOf(category), JsonOptions);
        var path = PathOf(category);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, json);
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
