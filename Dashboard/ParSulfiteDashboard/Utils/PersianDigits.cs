namespace ParSulfiteDashboard.Utils;

/// <summary>
/// The Persian UI reads its counts and page numbers in Persian digits, while
/// everything printed on a tag — product code, Lab.No, the running number —
/// stays Latin, as the template has it. This converts between the two.
/// </summary>
public static class PersianDigits
{
    public static string ToPersian(string input) => string.Create(input.Length, input, (result, source) =>
    {
        for (var i = 0; i < source.Length; i++)
        {
            var digit = ToLatinDigit(source[i]);
            result[i] = digit is >= '0' and <= '9' ? (char)('۰' + digit - '0') : digit;
        }
    });

    public static string ToLatin(string input) => string.Create(input.Length, input, (result, source) =>
    {
        for (var i = 0; i < source.Length; i++) result[i] = ToLatinDigit(source[i]);
    });

    private static char ToLatinDigit(char value) => value switch
    {
        >= '۰' and <= '۹' => (char)('0' + value - '۰'),
        >= '٠' and <= '٩' => (char)('0' + value - '٠'),
        _ => value,
    };
}
