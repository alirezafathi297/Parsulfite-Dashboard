using System.Reflection;
using System.Runtime.CompilerServices;
using ParSulfiteDashboard.Models;
using ParSulfiteDashboard.Services;

internal static class DeliveryTestData
{
    public static AppDataStore Store(params DeliveryReport[] reports)
    {
        // Bypass file-loading/migration. No test records a report to disk.
        var store = (AppDataStore)RuntimeHelpers.GetUninitializedObject(typeof(AppDataStore));
        var files = AppDataStore.Categories.ToDictionary(category => category, category => new CategoryFile
        {
            LabNoSeed = new CategoryState { LabNo = 100, LabNoDate = DateTime.Today },
            DailyNumberStartDate = DateTime.Today,
            Reports = reports.Where(report => ProductCatalog.Current(report.Category) == category).ToList(),
        });
        typeof(AppDataStore).GetField("_files", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(store, files);
        return store;
    }
}
