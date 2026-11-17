using System;
using System.Globalization;

namespace ParSulfiteDashboard.Utils;

/// <summary>Jalali dates used by the forms and printed pages.</summary>
public static class PersianDate
{
    private static readonly PersianCalendar Calendar = new();

    /// <summary>yyyy/MM/dd in Persian digits, e.g. ۱۴۰۵/۰۵/۱۶.</summary>
    public static string Format(DateTime date) =>
        PersianDigits.ToPersian(
            $"{Calendar.GetYear(date):0000}/{Calendar.GetMonth(date):00}/{Calendar.GetDayOfMonth(date):00}");

    public static bool TryParse(string text, out DateTime date)
    {
        date = default;
        var parts = PersianDigits.ToLatin(text.Trim()).Split('/');
        if (parts.Length != 3 || !int.TryParse(parts[0], out var year)
            || !int.TryParse(parts[1], out var month) || !int.TryParse(parts[2], out var day)) return false;

        try
        {
            date = Calendar.ToDateTime(year, month, day, 0, 0, 0, 0);
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }

    /// <summary>
    /// Month/day in Latin digits with the day unpadded, e.g. "06/3" — the form
    /// the product tag uses.
    /// </summary>
    public static string FormatMonthDay(DateTime date) =>
        $"{Calendar.GetMonth(date):00}/{Calendar.GetDayOfMonth(date)}";
}
