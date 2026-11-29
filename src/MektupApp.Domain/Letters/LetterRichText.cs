using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace MektupApp.Domain.Letters;

/// <summary>
/// Mektup metnindeki biçimlendirme (kalın, italik, altı çizili, mürekkep rengi).
/// <para>
/// Saklanan biçim küçük ve güvenli bir HTML alt kümesidir: yalnızca <c>&lt;b&gt;</c>, <c>&lt;i&gt;</c>, <c>&lt;u&gt;</c> ve
/// <c>&lt;span class="rt-ink-…"&gt;</c>; satır sonları "\n" olarak kalır (sayfada <c>white-space: pre-wrap</c>).
/// Gelen her metin buradan geçirilir: başka etiketler ve öznitelikler atılır, metin yeniden kodlanır.
/// Böylece saklanan / gösterilen HTML her zaman bu dar biçimdedir (betik, bağlantı, stil eklenemez).
/// </para>
/// </summary>
public static partial class LetterRichText
{
    /// <summary>Biçimli metnin (etiketlerle) en fazla uzunluğu.</summary>
    public const int MaxFormattedLength = 200_000;

    public readonly record struct Style(bool Bold, bool Italic, bool Underline, InkColor? Ink)
    {
        public bool IsPlain => !Bold && !Italic && !Underline && Ink is null;
    }

    public sealed record Result(string Html, string Text, bool HasFormatting);

    private static readonly HashSet<string> BlockTags = ["div", "p", "li", "h1", "h2", "h3", "h4", "h5", "h6", "blockquote", "pre"];
    private static readonly HashSet<string> VoidTags = ["br", "img", "hr", "input", "meta", "link", "wbr", "col", "area", "source"];
    /// <summary>İçeriği metin olarak alınmayan etiketler (yapıştırılan sayfa parçalarında olabilir).</summary>
    private static readonly HashSet<string> SkipContentTags = ["script", "style", "template", "head", "title"];

    [GeneratedRegex(@"<(/?)([a-zA-Z][a-zA-Z0-9]*)\b([^>]*)>|<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"\bclass\s*=\s*[""']?([^""'>]*)", RegexOptions.IgnoreCase)]
    private static partial Regex ClassRegex();

    [GeneratedRegex(@"\bcolor\s*=\s*[""']?([^""'\s>]+)|color\s*:\s*([^;""'>]+)", RegexOptions.IgnoreCase)]
    private static partial Regex ColorRegex();

    /// <summary>Biçimli metni temizler; düz metni ve standart (güvenli) HTML'i döndürür.</summary>
    public static Result Parse(string? html)
    {
        var runs = new List<(StringBuilder Text, Style Style)>();
        var stack = new List<(string Tag, Func<Style, Style> Apply)>();
        var text = new StringBuilder();
        var skipDepth = 0;
        html ??= string.Empty;

        Style Current() => stack.Aggregate(new Style(), (s, e) => e.Apply(s));

        void Append(string value)
        {
            if (value.Length == 0) return;
            var style = Current();
            if (runs.Count > 0 && runs[^1].Style == style) runs[^1].Text.Append(value);
            else runs.Add((new StringBuilder(value), style));
            text.Append(value);
        }

        var pos = 0;
        foreach (Match m in TagRegex().Matches(html))
        {
            if (skipDepth == 0) Append(DecodeText(html[pos..m.Index]));
            pos = m.Index + m.Length;
            if (!m.Groups[2].Success) continue; // yorum

            var closing = m.Groups[1].Value == "/";
            var tag = m.Groups[2].Value.ToLowerInvariant();
            var attrs = m.Groups[3].Value;

            if (SkipContentTags.Contains(tag))
            {
                skipDepth = closing ? Math.Max(0, skipDepth - 1) : skipDepth + 1;
                continue;
            }
            if (skipDepth > 0) continue;

            if (tag == "br") { if (!closing) Append("\n"); continue; }
            if (VoidTags.Contains(tag)) continue;

            if (closing)
            {
                var at = stack.FindLastIndex(e => e.Tag == tag);
                if (at >= 0) stack.RemoveRange(at, stack.Count - at);
                continue;
            }

            // Blok etiketi yeni satırda başlar (tarayıcı editörü satırları <div> ile kurabilir).
            if (BlockTags.Contains(tag) && text.Length > 0 && text[^1] != '\n') Append("\n");
            if (attrs.TrimEnd().EndsWith('/')) continue; // <span/> gibi kendiliğinden kapanan

            stack.Add((tag, StyleFor(tag, attrs)));
        }
        if (skipDepth == 0) Append(DecodeText(html[pos..]));

        var plain = text.ToString();
        var output = new StringBuilder(plain.Length + 32);
        var formatted = false;
        foreach (var (runText, style) in runs)
        {
            formatted |= !style.IsPlain;
            if (style.Bold) output.Append("<b>");
            if (style.Italic) output.Append("<i>");
            if (style.Underline) output.Append("<u>");
            if (style.Ink is { } ink) output.Append("<span class=\"rt-ink-").Append(ink).Append("\">");
            output.Append(Encode(runText.ToString()));
            if (style.Ink is not null) output.Append("</span>");
            if (style.Underline) output.Append("</u>");
            if (style.Italic) output.Append("</i>");
            if (style.Bold) output.Append("</b>");
        }
        return new Result(output.ToString(), plain, formatted);
    }

    /// <summary>Sayfada gösterilecek güvenli HTML: biçimli metin varsa yeniden temizlenir, yoksa düz metin kodlanır.</summary>
    public static string ToHtml(string? formatted, string? plain) =>
        string.IsNullOrEmpty(formatted) ? Encode(plain ?? string.Empty) : Parse(formatted).Html;

    public static string Encode(string text) =>
        text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");

    private static string DecodeText(string raw) =>
        raw.Length == 0 ? raw : WebUtility.HtmlDecode(raw).Replace(' ', ' ').Replace("\r\n", "\n").Replace('\r', '\n');

    private static Func<Style, Style> StyleFor(string tag, string attrs)
    {
        switch (tag)
        {
            case "b" or "strong": return s => s with { Bold = true };
            case "i" or "em": return s => s with { Italic = true };
            case "u" or "ins": return s => s with { Underline = true };
            case "span" or "font":
                var ink = InkFrom(attrs);
                return ink is null ? s => s : s => s with { Ink = ink };
            default: return s => s;
        }
    }

    /// <summary>Renk yalnızca mürekkep seçeneklerinden biri olabilir: sınıf (rt-ink-Navy) ya da editörün yazdığı renk kodu.</summary>
    private static InkColor? InkFrom(string attrs)
    {
        if (ClassRegex().Match(attrs) is { Success: true } c)
        {
            foreach (var name in c.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                if (name.StartsWith("rt-ink-", StringComparison.Ordinal) && Enum.TryParse<InkColor>(name[7..], out var byClass)
                    && Enum.IsDefined(byClass))
                    return byClass;
        }
        if (ColorRegex().Match(attrs) is { Success: true } m)
            return InkFromColor((m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value).Trim());
        return null;
    }

    public static InkColor? InkFromColor(string color)
    {
        var c = color.Replace(" ", "").ToLowerInvariant();
        return c switch
        {
            "#222" or "#222222" or "rgb(34,34,34)" => InkColor.Black,
            "#1f3a68" or "rgb(31,58,104)" => InkColor.Navy,
            "#7a1f33" or "rgb(122,31,51)" => InkColor.Burgundy,
            _ => null
        };
    }
}
