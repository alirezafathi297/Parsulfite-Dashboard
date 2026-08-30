using System;
using System.Globalization;

namespace ParSulfiteDashboard.Utils;

/// <summary>Jalali date formatting for anything printed on paper.</summary>
public static class PersianDate
{
    private static readonly PersianCalendar Calendar = new();

    /// <summary>yyyy/MM/dd in Persian digits, e.g. ۱۴۰۵/۰۵/۱۶.</summary>
    public static string Format(DateTime date) =>
        PersianDigits.ToPersian(
            $"{Calendar.GetYear(date):0000}/{Calendar.GetMonth(date):00}/{Calendar.GetDayOfMonth(date):00}");

    /// <summary>
    /// Month/day in Latin digits with the day unpadded, e.g. "06/3" — the form
    /// the product tag uses.
    /// </summary>
    public static string FormatMonthDay(DateTime date) =>
        $"{Calendar.GetMonth(date):00}/{Calendar.GetDayOfMonth(date)}";
}
