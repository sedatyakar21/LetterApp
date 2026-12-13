using MektupApp.Application.Letters;

namespace MektupApp.Web.Infrastructure;

/// <summary>
/// Yönetim → Renkler'den gelen kağıt / zarf renklerinin görünümü (sabit CSS sınıfları yerine satır içi stil).
/// Kağıt rengi değişkenle de verilir: editör odaklanınca Bootstrap'ın odak stili zemini sayfa rengine çevirmesin.
/// </summary>
public static class LetterColorStyles
{
    public static string Paper(LetterColorDto c) => $"--paper-color:{c.Hex};background-color:{c.Hex}";

    public static string Envelope(LetterColorDto c) => $"background:{c.Hex}";

    /// <summary>Koyu zarfta yazı beyaz (env-dark); beyaza yakın zarfta ince çerçeve (env-pale).</summary>
    public static string EnvelopeClass(LetterColorDto c) => c.IsDark ? "env-dark" : IsPale(c.Hex) ? "env-pale" : "";

    /// <summary>
    /// Zarf çıktısında yazı / logo rengi, zarfın rengine göre: logo renkleri (bordo / lacivert) zarf üstünde
    /// yeterince seçilmiyorsa (kırmızı, lacivert gibi koyu zarflar) her şey tek renk siyah (env-ink-dark);
    /// açık zarfta logo renkleri olduğu gibi (boş). Beyaz basılmaz: sıradan yazıcılar beyaz mürekkep basamaz.
    /// </summary>
    public static string EnvelopeInkClass(LetterColorDto c)
    {
        var l = MektupApp.Domain.Letters.LetterColorOption.Luminance(c.Hex);
        // Bordo (#8E2235, parlaklık ≈ 0,062) ile kontrast oranı 4,5'in altındaysa siyaha geç.
        const double burgundy = 0.062;
        return (l + 0.05) / (burgundy + 0.05) < 4.5 ? "env-ink-dark" : "";
    }

    private static bool IsPale(string hex) =>
        hex.Length == 7 && Convert.ToInt32(hex[1..3], 16) > 235 && Convert.ToInt32(hex[3..5], 16) > 235 && Convert.ToInt32(hex[5..7], 16) > 235;
}
