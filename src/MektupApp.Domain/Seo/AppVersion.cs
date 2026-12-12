using MektupApp.Domain.Common;

namespace MektupApp.Domain.Seo;

/// <summary>Mobil uygulama sürüm numarası ("1.1.1" gibi, en fazla 4 parça) doğrulama ve karşılaştırma.</summary>
public static class AppVersion
{
    /// <summary>Boşsa null; değilse boşlukları atılmış, geçerli sürüm. Geçersizse <see cref="DomainException"/>.</summary>
    public static string? Normalize(string? value, string name)
    {
        value = value?.Trim();
        if (string.IsNullOrEmpty(value)) return null;
        if (value.StartsWith('v') || value.StartsWith('V')) value = value[1..];
        // "1.1.1+5" yazılırsa yapı numarası atılır (mağazada görünen sürüm adı karşılaştırılır).
        var plus = value.IndexOf('+');
        if (plus >= 0) value = value[..plus];
        if (value.Length > SeoSettings.AppVersionMax || Parse(value) is null)
            throw new DomainException($"{name} geçersiz. Sürümü 1.1.1 biçiminde girin.");
        return value;
    }

    /// <summary>a &lt; b ise negatif, eşitse 0, büyükse pozitif ("1.2" ile "1.2.0" eşittir).</summary>
    public static int Compare(string a, string b)
    {
        var x = Parse(a) ?? throw new ArgumentException("Geçersiz sürüm.", nameof(a));
        var y = Parse(b) ?? throw new ArgumentException("Geçersiz sürüm.", nameof(b));
        for (var i = 0; i < Math.Max(x.Length, y.Length); i++)
        {
            var c = (i < x.Length ? x[i] : 0).CompareTo(i < y.Length ? y[i] : 0);
            if (c != 0) return c;
        }
        return 0;
    }

    private static int[]? Parse(string value)
    {
        var parts = value.Split('.');
        if (parts.Length is < 1 or > 4) return null;
        var result = new int[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            if (parts[i].Length is 0 or > 5 || !parts[i].All(char.IsAsciiDigit)) return null;
            result[i] = int.Parse(parts[i]);
        }
        return result;
    }
}
