namespace Resp2FavEditor;

/// <summary>好感度数值的允许范围与解析。</summary>
public static class FavValue
{
    public const int Min = -999;
    public const int Max = 999;

    public static bool TryParse(string text, out int value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        return int.TryParse(text.Trim(), System.Globalization.NumberStyles.AllowLeadingSign,
            System.Globalization.CultureInfo.InvariantCulture, out value);
    }

    public static bool InRange(int value) => value >= Min && value <= Max;

    public static string RangeText => Min + " ~ " + Max;
}
