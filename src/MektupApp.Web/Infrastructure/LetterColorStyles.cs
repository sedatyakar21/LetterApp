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

    private static bool IsPale(string hex) =>
        hex.Length == 7 && Convert.ToInt32(hex[1..3], 16) > 235 && Convert.ToInt32(hex[3..5], 16) > 235 && Convert.ToInt32(hex[5..7], 16) > 235;
}
