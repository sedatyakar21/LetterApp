using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Caching.Memory;

namespace MektupApp.Web.Infrastructure;

/// <summary>
/// Formlar için resimli güvenlik kodu (CAPTCHA). Harici servis ve anahtar gerektirmez.
/// Kod sunucuda tutulmaz: forma gizli alan olarak konan, Data Protection ile şifrelenmiş ve süreli bir anahtarın içindedir.
/// Görsel her istekte farklı bozulmalarla çizilen bir SVG'dir; rakamlar metin değil çizgi olarak çizilir.
/// Doğru girilen anahtar bir daha kullanılamaz (yeniden gönderim / tekrar saldırısı).
/// </summary>
public sealed class SecurityCodeService(IDataProtectionProvider dataProtection, IMemoryCache cache)
{
    public const int Length = 5;
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(30);
    /// <summary>Okunması kolay rakamlar (0 / 1 harflerle karışmasın diye yok).</summary>
    private const string Digits = "23456789";

    private ITimeLimitedDataProtector Protector =>
        dataProtection.CreateProtector("MektupApp.SecurityCode.v1").ToTimeLimitedDataProtector();

    /// <summary>Yeni kod üretir; forma gizli alan olarak konacak anahtarı döndürür.</summary>
    public string CreateToken()
    {
        var code = new StringBuilder(Length);
        for (var i = 0; i < Length; i++) code.Append(Digits[RandomNumberGenerator.GetInt32(Digits.Length)]);
        // Rastgele ek: aynı kod iki kez üretilse de anahtarlar farklı olur (kullanılmış anahtar listesi için).
        var nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(8));
        return Protector.Protect($"{code}|{nonce}", Lifetime);
    }

    /// <summary>Anahtardaki kod; anahtar bozuk ya da süresi dolmuşsa null.</summary>
    public string? CodeOf(string? token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 1000) return null;
        try
        {
            var payload = Protector.Unprotect(token, out _);
            var code = payload.Split('|')[0];
            return code.Length == Length ? code : null;
        }
        catch (CryptographicException) { return null; }
    }

    /// <summary>
    /// Girilen kod anahtardaki kodla aynı mı. Boşluk ve tireler yok sayılır. Doğruysa anahtar "kullanıldı" olarak
    /// işaretlenir; aynı anahtarla ikinci gönderim reddedilir.
    /// </summary>
    public bool Verify(string? token, string? input)
    {
        if (CodeOf(token) is not { } code) return false;
        var typed = new string((input ?? "").Where(char.IsDigit).ToArray());
        if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(typed), Encoding.ASCII.GetBytes(code))) return false;

        var key = "security-code:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token!)));
        if (cache.TryGetValue(key, out _)) return false;
        cache.Set(key, true, Lifetime);
        return true;
    }

    // ---------------- Görsel ----------------

    public const int Width = 180, Height = 60;

    /// <summary>Rakamların çizgi şablonları (10 × 16 kutu içinde, her biri bir veya daha fazla çoklu çizgi).</summary>
    private static readonly Dictionary<char, (float X, float Y)[][]> Glyphs = new()
    {
        ['2'] = [[(1, 4), (3, 1), (7, 1), (9, 4), (9, 6), (1, 15), (9, 15)]],
        ['3'] = [[(1, 2), (9, 2), (5, 7), (8, 8), (9, 11), (8, 14), (5, 15), (1, 14)]],
        ['4'] = [[(7, 15), (7, 1), (1, 11), (9, 11)]],
        ['5'] = [[(9, 1), (2, 1), (1, 7), (6, 6), (9, 9), (9, 12), (6, 15), (1, 14)]],
        ['6'] = [[(8, 1), (4, 1), (1, 6), (1, 12), (3, 15), (7, 15), (9, 12), (9, 10), (7, 8), (3, 8), (1, 10)]],
        ['7'] = [[(1, 1), (9, 1), (4, 15)]],
        ['8'] = [[(5, 8), (2, 6), (2, 3), (4, 1), (6, 1), (8, 3), (8, 6), (5, 8), (1, 11), (1, 13), (3, 15), (7, 15), (9, 13), (9, 11), (5, 8)]],
        ['9'] = [[(9, 6), (7, 8), (3, 8), (1, 6), (1, 3), (3, 1), (7, 1), (9, 3), (9, 10), (6, 15), (2, 15)]],
    };

    private static readonly string[] Inks = ["#1f2a44", "#6b1e2e", "#24485c", "#3b2f63", "#2f4a2a"];

    /// <summary>Kodun SVG görseli: her rakam farklı açı, boyut ve konumda; üstünde gürültü çizgileri ve noktalar.</summary>
    public static string RenderSvg(string code)
    {
        var inv = CultureInfo.InvariantCulture;
        string F(double v) => v.ToString("0.#", inv);
        double R(double min, double max) => min + RandomNumberGenerator.GetInt32(1000) / 1000.0 * (max - min);

        var svg = new StringBuilder();
        svg.Append(CultureInfo.InvariantCulture,
            $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{Width}\" height=\"{Height}\" viewBox=\"0 0 {Width} {Height}\">");
        svg.Append($"<rect width=\"{Width}\" height=\"{Height}\" rx=\"6\" fill=\"#f7f1e3\"/>");

        // Arka plan gürültüsü: soluk eğriler.
        for (var i = 0; i < 4; i++)
            svg.Append($"<path d=\"M{F(R(-10, 20))} {F(R(5, 55))} Q{F(R(40, 140))} {F(R(-20, 80))} {F(R(160, 190))} {F(R(5, 55))}\" " +
                       $"fill=\"none\" stroke=\"#c9b79a\" stroke-width=\"{F(R(1, 2))}\"/>");

        var slot = (Width - 20.0) / code.Length;
        for (var i = 0; i < code.Length; i++)
        {
            if (!Glyphs.TryGetValue(code[i], out var strokes)) continue;
            var scale = R(2.3, 2.9);
            var cx = 10 + slot * i + slot / 2 + R(-4, 4);
            var cy = Height / 2.0 + R(-5, 5);
            var angle = R(-22, 22);
            var ink = Inks[RandomNumberGenerator.GetInt32(Inks.Length)];
            svg.Append($"<g transform=\"translate({F(cx)} {F(cy)}) rotate({F(angle)}) scale({F(scale)}) translate(-5 -8)\" " +
                       $"fill=\"none\" stroke=\"{ink}\" stroke-width=\"{F(R(1.0, 1.35))}\" stroke-linecap=\"round\" stroke-linejoin=\"round\">");
            foreach (var stroke in strokes)
            {
                // Her noktayı biraz oynat: aynı rakam her seferinde farklı görünsün.
                var points = string.Join(' ', stroke.Select(p => $"{F(p.X + R(-0.35, 0.35))},{F(p.Y + R(-0.35, 0.35))}"));
                svg.Append($"<polyline points=\"{points}\"/>");
            }
            svg.Append("</g>");
        }

        // Ön plan gürültüsü: rakamların üstünden geçen ince çizgiler ve noktalar.
        for (var i = 0; i < 3; i++)
            svg.Append($"<path d=\"M{F(R(0, 30))} {F(R(10, 50))} C{F(R(30, 80))} {F(R(0, 60))} {F(R(100, 150))} {F(R(0, 60))} {F(R(150, 180))} {F(R(10, 50))}\" " +
                       $"fill=\"none\" stroke=\"{Inks[RandomNumberGenerator.GetInt32(Inks.Length)]}\" stroke-opacity=\"0.55\" stroke-width=\"{F(R(0.8, 1.4))}\"/>");
        for (var i = 0; i < 40; i++)
            svg.Append($"<circle cx=\"{F(R(0, Width))}\" cy=\"{F(R(0, Height))}\" r=\"{F(R(0.5, 1.4))}\" fill=\"#7a6a55\" fill-opacity=\"0.5\"/>");

        svg.Append("</svg>");
        return svg.ToString();
    }
}
