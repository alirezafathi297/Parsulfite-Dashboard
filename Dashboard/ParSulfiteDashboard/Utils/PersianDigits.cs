using System;
using System.Linq;
using System.Text;

namespace ParSulfiteDashboard.Utils;

/// <summary>
/// The Persian UI reads its counts and page numbers in Persian digits, while
/// everything printed on a tag — product code, Lab.No, the running number —
/// stays Latin, as the template has it. This converts between the two.
/// </summary>
public static class PersianDigits
{
    private static readonly char[] Persian = { '۰', '۱', '۲', '۳', '۴', '۵', '۶', '۷', '۸', '۹' };

    public static string ToPersian(string input) =>
        new(input.Select(c => c is >= '0' and <= '9' ? Persian[c - '0'] : c).ToArray());

    public static string ToLatin(string input)
    {
        var sb = new StringBuilder(input.Length);
        foreach (var c in input)
        {
            var index = Array.IndexOf(Persian, c);
            sb.Append(index >= 0 ? (char)('0' + index) : c);
        }
        return sb.ToString();
    }
}
