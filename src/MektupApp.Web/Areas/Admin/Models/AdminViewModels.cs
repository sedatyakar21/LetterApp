using System.ComponentModel.DataAnnotations;
using MektupApp.Application.Admin;
using MektupApp.Application.Letters;
using MektupApp.Domain.Letters;

namespace MektupApp.Web.Areas.Admin.Models;

/// <summary>Sayfalama bileşeni modeli. UrlFor sayfa numarasından bağlantı üretir.</summary>
public sealed record PagerModel(int Page, int TotalPages, int TotalCount, Func<int, string?> UrlFor);

public sealed class OrdersIndexViewModel
{
    public required PagedResult<AdminLetterRowDto> Result { get; init; }
    public required IReadOnlyDictionary<LetterStatus, int> Counts { get; init; }
    public LetterStatus? Status { get; init; }
    public string? Query { get; init; }
}

public sealed class OrderDetailsViewModel
{
    public required LetterDetailsDto Letter { get; init; }
    public CustomerRowDto? Customer { get; init; }
    public IReadOnlyList<MektupApp.Application.Payments.PaymentRowDto> Payments { get; init; } = [];
    /// <summary>Sipariş havale / EFT bekliyorsa bilgileri (onay / ret paneli için).</summary>
    public MektupApp.Application.Payments.BankTransferInstructionsDto? BankTransfer { get; init; }
}

public sealed class CustomersIndexViewModel
{
    public required PagedResult<CustomerRowDto> Result { get; init; }
    public string? Query { get; init; }
    public string? Channel { get; init; }
    public Guid? ReferredBy { get; init; }
    public string? ReferredByName { get; init; }
    public MektupApp.Application.Admin.CustomerListTab Tab { get; init; }
    public IReadOnlyDictionary<MektupApp.Application.Admin.CustomerListTab, int> TabCounts { get; init; } =
        new Dictionary<MektupApp.Application.Admin.CustomerListTab, int>();
}

public sealed class CustomerDetailsViewModel
{
    public required CustomerRowDto Customer { get; init; }
    public required PagedResult<AdminLetterRowDto> Letters { get; init; }
    public required MektupApp.Application.Loyalty.LoyaltyAccountDto Points { get; init; }
    public bool IsSelf { get; init; }
    public DateOnly? BirthDate { get; init; }
    /// <summary>Mobil uygulamada bildirim izni verip kaydettiği cihaz sayısı.</summary>
    public int PushDeviceCount { get; init; }
}

/// <summary>Zarfa basılan tahmini ağırlık için birim ağırlıklar (gram).</summary>
public sealed class WeightFormViewModel
{
    [Range(0, 1000, ErrorMessage = "0 ile 1000 gram arasında bir değer girin.")]
    [Display(Name = "A4 mektup kağıdı (yaprak başı)")]
    public decimal LetterSheet { get; set; }

    [Range(0, 1000, ErrorMessage = "0 ile 1000 gram arasında bir değer girin.")]
    [Display(Name = "Fotoğraf kağıdı (fotoğraf başı)")]
    public decimal Photo { get; set; }

    [Range(0, 1000, ErrorMessage = "0 ile 1000 gram arasında bir değer girin.")]
    [Display(Name = "Kartpostal (adet başı)")]
    public decimal Postcard { get; set; }

    [Range(0, 1000, ErrorMessage = "0 ile 1000 gram arasında bir değer girin.")]
    [Display(Name = "Normal belge kağıdı (yaprak başı)")]
    public decimal DocumentSheet { get; set; }

    [Range(0, 1000, ErrorMessage = "0 ile 1000 gram arasında bir değer girin.")]
    [Display(Name = "Zarf (boş)")]
    public decimal Envelope { get; set; }

    public DateTime? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }

    public PaperWeights ToWeights() => new()
    {
        LetterSheet = LetterSheet,
        Photo = Photo,
        Postcard = Postcard,
        DocumentSheet = DocumentSheet,
        Envelope = Envelope
    };

    public static WeightFormViewModel From(PaperWeights w, DateTime? updatedAt, string? updatedBy) => new()
    {
        LetterSheet = w.LetterSheet,
        Photo = w.Photo,
        Postcard = w.Postcard,
        DocumentSheet = w.DocumentSheet,
        Envelope = w.Envelope,
        UpdatedAt = updatedAt,
        UpdatedBy = updatedBy
    };
}

public sealed class PricingFormViewModel
{
    [Range(1, 100000, ErrorMessage = "Geçerli bir tutar girin.")]
    [Display(Name = "Temel fiyat (1 sayfa + zarf + posta)")]
    public decimal BasePrice { get; set; }

    [Range(0, 100000, ErrorMessage = "Geçerli bir tutar girin.")]
    [Display(Name = "Ek sayfa (adet başı)")]
    public decimal ExtraPage { get; set; }

    [Range(0, 100000, ErrorMessage = "Geçerli bir tutar girin.")]
    [Display(Name = "Fotoğraf (adet başı)")]
    public decimal Photo { get; set; }

    [Range(0, 100000, ErrorMessage = "Geçerli bir tutar girin.")]
    [Display(Name = "Belge (sayfa başı)")]
    public decimal Document { get; set; }

    [Range(0, 100000, ErrorMessage = "Geçerli bir tutar girin.")]
    [Display(Name = "Kartpostal")]
    public decimal Postcard { get; set; }

    [Range(0, 100000, ErrorMessage = "Geçerli bir tutar girin.")]
    [Display(Name = "Renkli kağıt")]
    public decimal ColoredPaper { get; set; }

    [Range(0, 100000, ErrorMessage = "Geçerli bir tutar girin.")]
    [Display(Name = "Renkli zarf")]
    public decimal ColoredEnvelope { get; set; }

    [Range(0, 100000, ErrorMessage = "Geçerli bir tutar girin.")]
    [Display(Name = "Koku")]
    public decimal Scent { get; set; }

    [Range(0, 100000, ErrorMessage = "Geçerli bir tutar girin.")]
    [Display(Name = "Radyo istek parça")]
    public decimal SongRequest { get; set; }

    [Display(Name = "Kart ile ödeme")]
    public bool CardPaymentEnabled { get; set; } = true;

    [Range(0, 100, ErrorMessage = "0 ile 100 arasında bir oran girin.")]
    [Display(Name = "Mobil ödeme farkı (%)")]
    public decimal MobileSurchargePercent { get; set; }

    [Range(0, 100, ErrorMessage = "0 ile 100 arasında bir oran girin.")]
    [Display(Name = "KDV oranı (%)")]
    public decimal VatPercent { get; set; }

    public DateTime? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }

    /// <param name="current">Geçerli liste: bu formda olmayan alanlar (takvim) korunur.</param>
    public PriceList ToPriceList(PriceList? current = null) => (current ?? new PriceList()) with
    {
        BasePrice = BasePrice,
        ExtraPage = ExtraPage,
        Photo = Photo,
        Document = Document,
        Postcard = Postcard,
        ColoredPaper = ColoredPaper,
        ColoredEnvelope = ColoredEnvelope,
        Scent = Scent,
        SongRequest = SongRequest,
        CardPaymentEnabled = CardPaymentEnabled,
        MobilePaymentSurchargeRate = MobileSurchargePercent / 100m,
        VatRate = VatPercent / 100m
    };

    public static PricingFormViewModel From(PriceList p, DateTime updatedAt, string? updatedBy) => new()
    {
        BasePrice = p.BasePrice,
        ExtraPage = p.ExtraPage,
        Photo = p.Photo,
        Document = p.Document,
        Postcard = p.Postcard,
        ColoredPaper = p.ColoredPaper,
        ColoredEnvelope = p.ColoredEnvelope,
        Scent = p.Scent,
        SongRequest = p.SongRequest,
        CardPaymentEnabled = p.CardPaymentEnabled,
        MobileSurchargePercent = p.MobilePaymentSurchargeRate * 100m,
        VatPercent = p.VatRate * 100m,
        UpdatedAt = updatedAt == DateTime.MinValue ? null : updatedAt,
        UpdatedBy = updatedBy
    };
}
