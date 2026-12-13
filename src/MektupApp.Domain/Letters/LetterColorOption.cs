using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.RegularExpressions;
using MektupApp.Domain.Common;

namespace MektupApp.Domain.Letters;

/// <summary>Renk seçeneğinin kullanıldığı yer.</summary>
public enum LetterColorKind
{
    [Display(Name = "Kağıt")] Paper = 0,
    [Display(Name = "Zarf")] Envelope = 1
}

/// <summary>
/// Kağıt veya zarf rengi (yönetim panelinden eklenip silinir). Mektup seçilen rengin kodunu saklar;
/// silinen renk müşteriye gösterilmez ama onu seçmiş siparişlerin görünümü ve baskısı bozulmasın diye kaydı tutulur.
/// "Beyaz" (<see cref="BaseCode"/>) standart renktir: ücretsizdir ve silinemez; diğerlerine "renkli" ücreti uygulanır.
/// </summary>
public sealed partial class LetterColorOption : AggregateRoot
{
    public const int CodeMax = 20;
    public const int NameMax = 30;
    /// <summary>Standart (ücretsiz, silinemez) rengin kodu; kağıt ve zarf için aynıdır.</summary>
    public const string BaseCode = "White";

    private LetterColorOption() { } // EF Core

    public LetterColorKind Kind { get; private set; }
    /// <summary>Mektupta saklanan kalıcı kod (başlangıç renklerinde "Cream", "Kraft" gibi; yenilerinde üretilir).</summary>
    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    /// <summary>"#rrggbb" biçiminde renk.</summary>
    public string Hex { get; private set; } = "#ffffff";
    /// <summary>Küçük sayı önce gösterilir.</summary>
    public int SortOrder { get; private set; }
    /// <summary>Silinen renk müşteriye ve yönetim listesine gelmez; eski siparişler için saklanır.</summary>
    public bool IsDeleted { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    public bool IsBase => Code == BaseCode;

    public static LetterColorOption Create(LetterColorKind kind, string name, string hex, int sortOrder = 0, string? code = null)
    {
        if (!Enum.IsDefined(kind)) throw new DomainException("Geçersiz renk türü.");
        var c = new LetterColorOption
        {
            Kind = kind,
            Code = code ?? "c" + Guid.NewGuid().ToString("N")[..12],
            CreatedAt = DateTime.UtcNow
        };
        c.Update(name, hex, sortOrder);
        return c;
    }

    public void Update(string name, string hex, int sortOrder)
    {
        Name = Guard.Required(name, "Renk adı", NameMax);
        Hex = NormalizeHex(hex);
        if (sortOrder is < 0 or > 9999) throw new DomainException("Sıra 0 ile 9999 arasında olmalıdır.");
        SortOrder = sortOrder;
        UpdatedAt = DateTime.UtcNow;
    }

    public void Delete()
    {
        if (IsBase) throw new DomainException("Standart renk (Beyaz) silinemez.");
        IsDeleted = true;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>"#RGB", "#RRGGBB" veya başında # olmadan; küçük harfli "#rrggbb" döner.</summary>
    public static string NormalizeHex(string? hex)
    {
        var h = (hex ?? string.Empty).Trim().TrimStart('#').ToLowerInvariant();
        if (h.Length == 3) h = string.Concat(h.Select(ch => $"{ch}{ch}"));
        if (!HexPattern().IsMatch(h)) throw new DomainException("Renk kodu #RRGGBB biçiminde olmalıdır (ör. #f4b6c6).");
        return "#" + h;
    }

    /// <summary>Koyu renk mi (üstündeki yazı beyaz olmalı). Göreli parlaklığa göre.</summary>
    public static bool IsDark(string hex) => Luminance(hex) < 0.18;

    /// <summary>Göreli parlaklık (WCAG): 0 siyah, 1 beyaz.</summary>
    public static double Luminance(string hex)
    {
        var h = NormalizeHex(hex);
        double Channel(int i)
        {
            var v = int.Parse(h.AsSpan(1 + i * 2, 2), NumberStyles.HexNumber) / 255.0;
            return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(0) + 0.7152 * Channel(1) + 0.0722 * Channel(2);
    }

    [GeneratedRegex("^[0-9a-f]{6}$")]
    private static partial Regex HexPattern();
}

public interface ILetterColorRepository
{
    Task<LetterColorOption?> GetAsync(Guid id, CancellationToken ct = default);
    /// <summary>Silinenler dahil hepsi (eski siparişlerdeki renkleri çözmek için), türe, sıraya, ada göre.</summary>
    Task<IReadOnlyList<LetterColorOption>> ListAllAsync(CancellationToken ct = default);
    /// <summary>Aynı türde, silinmemiş ve aynı adda (büyük/küçük harf farkı gözetmeden) başka renk var mı.</summary>
    Task<bool> NameExistsAsync(LetterColorKind kind, string name, Guid? exceptId, CancellationToken ct = default);
    void Add(LetterColorOption color);
}
