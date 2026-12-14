using System.Text.RegularExpressions;

namespace MawaidiClinics.Api.Services;

public static partial class PhoneNormalizer
{
    public static string NormalizeJordanPhone(string? raw)
    {
        var p = Regex.Replace((raw ?? string.Empty).Trim(), @"[\s\-()]", "");
        if (p.StartsWith("+962", StringComparison.Ordinal))
            p = "0" + p[4..];
        else if (p.StartsWith("00962", StringComparison.Ordinal))
            p = "0" + p[5..];
        else if (p.StartsWith("962", StringComparison.Ordinal) && p.Length >= 12)
            p = "0" + p[3..];
        return p;
    }

    public static bool IsValidJordanPhone(string? normalizedOrRaw)
    {
        var normalized = NormalizeJordanPhone(normalizedOrRaw);
        return Regex.IsMatch(normalized, @"^07[789]\d{7}$");
    }
}
