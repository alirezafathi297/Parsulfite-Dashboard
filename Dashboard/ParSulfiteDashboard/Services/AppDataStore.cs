using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using ParSulfiteDashboard.Models;

namespace ParSulfiteDashboard.Services;

public class CategoryState
{
    public int LabNo { get; set; }
    public DateTime LabNoDate { get; set; }
    public DateTime? LastDeliveryDate { get; set; }
}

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

public class AppState
{
    public Dictionary<string, CategoryState> CategoryState { get; set; } = new();
    public List<SubmissionRecord> Submissions { get; set; } = new();
}

/// <summary>
/// Local prototype persistence: a single JSON file under %AppData%. Swap this
/// for the real dashboard's data store once the submission target is decided.
/// </summary>
public class AppDataStore
{
    private static readonly string StateDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ParSulfiteDashboard");

    private static readonly string StateFilePath = Path.Combine(StateDirectory, "data.json");

    private readonly Random _random = new();
    private readonly AppState _state;

    public AppDataStore()
    {
        _state = Load();
    }

    /// <summary>
    /// Lab.No is shared by every submission of a category on a given day. It
    /// increments once per day only if that category had a delivery the day
    /// before; otherwise it carries over unchanged. First-ever run seeds a
    /// random starting number (prototype stand-in for imported history).
    /// </summary>
    public int GetLabNoForToday(ProductCategory category, DateTime date)
    {
        var key = category.ToString();
        var today = date.Date;

        if (!_state.CategoryState.TryGetValue(key, out var state))
        {
            state = new CategoryState { LabNo = _random.Next(1000, 9999), LabNoDate = today };
            _state.CategoryState[key] = state;
            Save();
            return state.LabNo;
        }

        if (state.LabNoDate.Date != today)
        {
            var yesterday = today.AddDays(-1);
            if (state.LastDeliveryDate?.Date == yesterday)
                state.LabNo += 1;

            state.LabNoDate = today;
            Save();
        }

        return state.LabNo;
    }

    /// <summary>
    /// Adopts a hand-corrected Lab.No for a category, so later days carry on
    /// from the corrected number instead of the one this app worked out.
    /// </summary>
    public void SetLabNo(ProductCategory category, DateTime date, int labNo)
    {
        var key = category.ToString();

        if (!_state.CategoryState.TryGetValue(key, out var state))
        {
            state = new CategoryState();
            _state.CategoryState[key] = state;
        }

        if (state.LabNo == labNo && state.LabNoDate.Date == date.Date) return;

        state.LabNo = labNo;
        state.LabNoDate = date.Date;
        Save();
    }

    /// <summary>Registered entries for one report date.</summary>
    public List<SubmissionRecord> GetSubmissions(DateTime date) =>
        _state.Submissions
            .Where(s => s.EntryDate.Date == date.Date)
            .ToList();

    /// <summary>Entries for one report date, grouped into a voucher per category.</summary>
    public List<IGrouping<ProductCategory, SubmissionRecord>> GetSubmissionsByCategory(DateTime date) =>
        GetSubmissions(date)
            .GroupBy(s => s.Category)
            .ToList();

    public void RecordSubmission(SubmissionRecord record)
    {
        var key = record.Category.ToString();
        if (!_state.CategoryState.TryGetValue(key, out var state))
        {
            GetLabNoForToday(record.Category, record.EntryDate);
            state = _state.CategoryState[key];
        }

        state.LastDeliveryDate = record.EntryDate.Date;
        _state.Submissions.Add(record);
        Save();
    }

    private static AppState Load()
    {
        try
        {
            if (File.Exists(StateFilePath))
            {
                var json = File.ReadAllText(StateFilePath);
                var loaded = JsonSerializer.Deserialize<AppState>(json);
                if (loaded is not null) return loaded;
            }
        }
        catch (Exception)
        {
            // Corrupt or unreadable state file: start fresh rather than crash the form.
        }

        return new AppState();
    }

    private void Save()
    {
        Directory.CreateDirectory(StateDirectory);
        var json = JsonSerializer.Serialize(_state, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(StateFilePath, json);
    }
}
