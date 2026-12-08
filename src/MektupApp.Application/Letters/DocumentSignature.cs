namespace MektupApp.Application.Letters;

/// <summary>
/// Yüklenen belgenin içeriğinin uzantısıyla uyuştuğunu dosya imzasından (ilk baytlar) kontrol eder.
/// Böylece ör. adı ".pdf" yapılmış bir çalıştırılabilir dosya veya HTML kabul edilmez.
/// </summary>
public static class DocumentSignature
{
    private static readonly byte[] Pdf = "%PDF-"u8.ToArray();
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF];

    public static bool Matches(ReadOnlySpan<byte> content, string extension) => extension.ToLowerInvariant() switch
    {
        // PDF başlığı dosyanın ilk 1 KB'ı içinde olabilir (spesifikasyon buna izin verir).
        ".pdf" => content[..Math.Min(content.Length, 1024)].IndexOf(Pdf) >= 0,
        ".png" => content.StartsWith(Png),
        ".jpg" or ".jpeg" => content.StartsWith(Jpeg),
        _ => false
    };

    /// <summary>
    /// Fatura için HTML / XML: metin dosyası olmalı (NUL baytı yok) ve (BOM ve boşluklardan sonra) "&lt;" ile başlamalı.
    /// XML ayrıca bir XML bildirimi ya da kök öğe, HTML ise bir HTML etiketi içermelidir.
    /// </summary>
    public static bool MatchesMarkup(ReadOnlySpan<byte> content, string extension)
    {
        if (content.IsEmpty || content.IndexOf((byte)0) >= 0) return false;
        var start = content.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]) ? content[3..] : content;
        var i = 0;
        while (i < start.Length && start[i] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n') i++;
        if (i >= start.Length || start[i] != (byte)'<') return false;

        var head = System.Text.Encoding.Latin1.GetString(start[i..Math.Min(start.Length, i + 4096)]).ToLowerInvariant();
        return extension.ToLowerInvariant() switch
        {
            ".xml" => head.StartsWith("<?xml") || char.IsLetter(head.ElementAtOrDefault(1)),
            ".html" or ".htm" => head.Contains("<html") || head.StartsWith("<!doctype html") || head.Contains("<body") || head.Contains("<table"),
            _ => false
        };
    }
}
