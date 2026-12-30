using System.ComponentModel.DataAnnotations;
using MektupApp.Application.Letters;
using MektupApp.Domain.Common;
using MektupApp.Domain.Letters;

namespace MektupApp.Web.Models;

/// <summary>Tek mektubun yorum sayfası: mektup, varsa yorumu, yorum puanı ve yorum bekleyen diğer mektup sayısı.</summary>
public sealed record ReviewWriteViewModel(LetterDetailsDto Letter, MektupApp.Application.Reviews.ReviewDto? Review,
    decimal Reward, int OtherAwaiting);

/// <summary>Şifremi unuttum: e-posta adresi ve gönderim yöntemi.</summary>
public sealed class ForgotPasswordViewModel
{
    /// <summary>Üyelikteki e-posta adresi ya da kayıtlı cep telefonu (alan adı eski bağlantılar için "Email" kaldı).</summary>
    [Required(ErrorMessage = "E-posta veya cep telefonu zorunludur."), StringLength(200)]
    [Display(Name = "E-posta veya cep telefonu")]
    public string Email { get; set; } = string.Empty;

    public MektupApp.Domain.Customers.PasswordResetMethod Method { get; set; }

    public bool EmailEnabled { get; set; }
    public bool SmsEnabled { get; set; }
    public bool WhatsAppEnabled { get; set; }
    public int EnabledCount => (EmailEnabled ? 1 : 0) + (SmsEnabled ? 1 : 0) + (WhatsAppEnabled ? 1 : 0);
}

/// <summary>Yeni şifre formu (e-posta bağlantısıyla veya SMS koduyla).</summary>
public sealed class ResetPasswordViewModel
{
    /// <summary>E-posta bağlantısındaki anahtar (SMS akışında boş).</summary>
    public string? Token { get; set; }

    /// <summary>Kod akışında: kod istenirken girilen e-posta adresi ya da cep telefonu.</summary>
    public string? Email { get; set; }

    /// <summary>Kod akışında: kodun gönderildiği yer (SMS / WhatsApp), "yeniden gönder" için.</summary>
    public MektupApp.Domain.Customers.PasswordResetMethod Method { get; set; } = MektupApp.Domain.Customers.PasswordResetMethod.Sms;

    [Display(Name = "Size gelen kod")]
    public string? Code { get; set; }

    [Required(ErrorMessage = "Yeni şifre zorunludur."), DataType(DataType.Password)]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Şifre en az 8 karakter olmalıdır.")]
    [Display(Name = "Yeni şifre")]
    public string Password { get; set; } = string.Empty;

    [Required(ErrorMessage = "Şifre tekrarı zorunludur."), DataType(DataType.Password)]
    [Compare(nameof(Password), ErrorMessage = "Şifreler eşleşmiyor.")]
    [Display(Name = "Yeni şifre (tekrar)")]
    public string ConfirmPassword { get; set; } = string.Empty;
}

public sealed class LoginViewModel
{
    /// <summary>E-posta adresi ya da üyelikte kayıtlı cep telefonu.</summary>
    [Required(ErrorMessage = "E-posta veya cep telefonu zorunludur."), StringLength(200)]
    [Display(Name = "E-posta veya cep telefonu")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Şifre zorunludur."), DataType(DataType.Password)]
    [Display(Name = "Şifre")]
    public string Password { get; set; } = string.Empty;

    public string? ReturnUrl { get; set; }
}

public sealed class RegisterViewModel
{
    [Required(ErrorMessage = "Ad soyad zorunludur."), StringLength(100)]
    [Display(Name = "Ad Soyad")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "E-posta zorunludur."), EmailAddress(ErrorMessage = "Geçerli bir e-posta girin.")]
    [Display(Name = "E-posta")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Cep telefonu zorunludur.")]
    [Display(Name = "Cep Telefonu"), DataType(DataType.PhoneNumber)]
    public string Phone { get; set; } = string.Empty;

    [Required(ErrorMessage = "Şifre zorunludur."), MinLength(8, ErrorMessage = "Şifre en az 8 karakter olmalıdır.")]
    [DataType(DataType.Password), Display(Name = "Şifre")]
    public string Password { get; set; } = string.Empty;

    [Required(ErrorMessage = "Şifrenizi tekrar girin."), Compare(nameof(Password), ErrorMessage = "Şifreler eşleşmiyor.")]
    [DataType(DataType.Password), Display(Name = "Şifre (tekrar)")]
    public string ConfirmPassword { get; set; } = string.Empty;

    [MektupApp.Web.Infrastructure.MustBeChecked(MektupApp.Web.Infrastructure.RegistrationConsents.TermsMessage)]
    public bool AcceptTerms { get; set; }

    /// <summary>Gizlilik ve Çerez Politikası'nı okudum.</summary>
    [MektupApp.Web.Infrastructure.MustBeChecked(MektupApp.Web.Infrastructure.RegistrationConsents.PrivacyPolicyMessage)]
    public bool AcceptPrivacyPolicy { get; set; }

    [Display(Name = "Bizi nereden duydunuz?")]
    public string? Channel { get; set; }

    [StringLength(20), Display(Name = "Arkadaşınızın referans no'su")]
    public string? ReferralCode { get; set; }

    [Display(Name = "Doğum tarihi")]
    public DateOnly? BirthDate { get; set; }
}

/// <summary>Üyelikte e-posta onay kodu ekranı.</summary>
public sealed class ConfirmEmailViewModel
{
    public required MektupApp.Application.Customers.PendingRegistrationDto Pending { get; init; }
    public string? ReturnUrl { get; init; }
}

public sealed class AddressInput
{
    [Required(ErrorMessage = "Adres zorunludur."), StringLength(250), Display(Name = "Adres")]
    public string Line { get; set; } = string.Empty;

    [Required(ErrorMessage = "İlçe zorunludur."), StringLength(60), Display(Name = "İlçe")]
    public string District { get; set; } = string.Empty;

    [Required(ErrorMessage = "İl zorunludur."), StringLength(60), Display(Name = "İl")]
    public string City { get; set; } = string.Empty;

    /// <summary>İsteğe bağlı; formda şimdilik gizli (kayıtlı değer gizli alanda korunur).</summary>
    [RegularExpression(@"^\d{5}$", ErrorMessage = "Posta kodu 5 haneli olmalıdır.")]
    [Display(Name = "Posta Kodu")]
    public string? PostalCode { get; set; }

    public AddressDto ToDto() => new(Line, District, City, PostalCode ?? string.Empty);

    public static AddressInput From(AddressDto a) =>
        new() { Line = a.Line, District = a.District, City = a.City, PostalCode = a.PostalCode };
}

/// <summary>_AddressFields parçasının modeli.</summary>
/// <param name="Prison">Alıcı adresinde cezaevi seçimi (yalnızca alıcı adresi için; gönderende null).</param>
public sealed record AddressFieldsModel(string Prefix, AddressInput Address, PrisonPickerOptions? Prison = null);

/// <param name="TypeSelector">Alıcı türü açılır listesinin CSS seçicisi (değişince cezaevi listesi gösterilir / gizlenir); yoksa IsInmate sabittir.</param>
/// <param name="InmateValue">"Cezaevi" seçeneğinin değeri.</param>
/// <param name="DetailSelector">Kurum adının yazılacağı "Kurum ve koğuş bilgisi" alanı (boşsa doldurulur).</param>
public sealed record PrisonPickerOptions(bool IsInmate, string? TypeSelector = null, string? DetailSelector = null)
{
    public string InmateValue => ((int)RecipientType.Inmate).ToString();
}

/// <summary>Mektuptaki bir kartpostal (formda gizli alanlarla taşınır).</summary>
public sealed class PostcardChoice
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
}

/// <summary>"Mektup Yaz" formu. Hem yeni taslak hem düzenleme için kullanılır.</summary>
public sealed class LetterFormViewModel
{
    public Guid? Id { get; set; }

    [Required(ErrorMessage = "Gönderen adı zorunludur."), StringLength(100), Display(Name = "Gönderen Ad Soyad")]
    public string SenderName { get; set; } = string.Empty;

    public AddressInput SenderAddress { get; set; } = new();

    [Required(ErrorMessage = "Alıcı adı zorunludur."), StringLength(100), Display(Name = "Alıcı Ad Soyad")]
    public string RecipientName { get; set; } = string.Empty;

    /// <summary>Yeni mektupta varsayılan alıcı türü cezaevidir (müşterilerin çoğu cezaevine yazıyor).</summary>
    [Display(Name = "Alıcı Türü")]
    public RecipientType RecipientType { get; set; } = RecipientType.Inmate;

    /// <summary>Asker: birlik bilgisi (formda görünür). Cezaevi: kurum adı (seçilen cezaevinden gelir, gizli alan).</summary>
    [StringLength(200), Display(Name = "Ek Bilgi")]
    public string? RecipientDetail { get; set; }

    [StringLength(Recipient.FatherNameMax), Display(Name = "Alıcının baba adı")]
    public string? RecipientFatherName { get; set; }

    [StringLength(Recipient.WardMax), Display(Name = "Koğuş numarası")]
    public string? RecipientWard { get; set; }

    public AddressInput RecipientAddress { get; set; } = new();

    [StringLength(Letter.MaxContentLength), Display(Name = "Mektubunuz")]
    public string? Content { get; set; }

    /// <summary>Editörün ürettiği biçimli metin (sunucuda LetterRichText ile yeniden temizlenir).</summary>
    [StringLength(LetterRichText.MaxFormattedLength)]
    public string? ContentFormatted { get; set; }

    /// <summary>Kağıt / zarf rengi kodu (Yönetim → Renkler).</summary>
    [Display(Name = "Kağıt Rengi")] public string Paper { get; set; } = LetterColorOption.BaseCode;
    [Display(Name = "Zarf Rengi")] public string Envelope { get; set; } = LetterColorOption.BaseCode;
    [Display(Name = "Yazı Stili")] public LetterFont Font { get; set; }
    [Display(Name = "Mürekkep")] public InkColor Ink { get; set; }
    [Display(Name = "Yazı Boyutu")] public TextSize Size { get; set; } = TextSize.Medium;
    /// <summary>Yönetim panelinden girilen kokulardan seçilen (boş: kokusuz).</summary>
    [Display(Name = "Koku")] public Guid? ScentId { get; set; }
    /// <summary>Mektuptaki kokunun adı: koku sonradan pasife alındıysa listede yine gösterilir.</summary>
    public string? ScentName { get; set; }
    /// <summary>Katalogdan seçilen kartpostallar (boş: kartpostal istenmiyor).</summary>
    [Display(Name = "Kartpostal")] public List<Guid> PostcardIds { get; set; } = [];
    /// <summary>Mektupta kayıtlı kartpostallar: katalogda pasife alınmış olsalar da formda gösterilir (seçim kaybolmasın).</summary>
    public List<PostcardChoice> CurrentPostcards { get; set; } = [];
    /// <summary>Zarfta gönderen kutusunun altına yazılış tarihi basılsın mı (yeni mektupta açık gelir).</summary>
    [Display(Name = "Zarfa tarih")] public bool DateOnEnvelope { get; set; } = true;
    /// <summary>Ekstralar sekmesinde gösterilen yazılış tarihi (yeni mektupta bugün).</summary>
    public DateOnly WrittenOn { get; set; } = DateOnly.FromDateTime(TurkeyTime.FromUtc(DateTime.UtcNow));
    /// <summary>Mektupla aynı zarfa takvim konsun mu (Yönetim → Takvim açıksa sunulur).</summary>
    [Display(Name = "Takvim")] public bool WithCalendar { get; set; }

    /// <summary>İstek parça bölümü formda gösterildi mi (gösterilmediyse kayıtta istek değiştirilmez).</summary>
    public bool SongRequestOffered { get; set; }
    [Display(Name = "Radyo istek parça")] public bool WithSongRequest { get; set; }
    public Guid? SongRadioId { get; set; }
    /// <summary>Seçilen yayın saati (UTC, ISO 8601).</summary>
    public string? SongAirAt { get; set; }
    [StringLength(LetterSongRequest.SongMax), Display(Name = "Şarkı")] public string? SongTitle { get; set; }
    [StringLength(LetterSongRequest.ArtistMax), Display(Name = "Sanatçı")] public string? SongArtist { get; set; }
    [StringLength(LetterSongRequest.MessageMax), Display(Name = "Radyoda okunacak mesaj")] public string? SongMessage { get; set; }
    /// <summary>İstek parça uyarısı onaylandı mı (kayıtlı istek önceden onaylanmıştır).</summary>
    public bool SongTermsAccepted { get; set; }
    /// <summary>Mektuptaki istek (radyo artık listede olmasa da formda gösterilir).</summary>
    public SongRequestDto? CurrentSongRequest { get; set; }

    public SongRequestInput? ToSongRequestInput()
    {
        if (!SongRequestOffered) return null;
        DateTime? air = DateTime.TryParse(SongAirAt, System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var a)
            ? DateTime.SpecifyKind(a, DateTimeKind.Utc) : null;
        return new SongRequestInput(WithSongRequest, SongRadioId, air, SongTitle, SongArtist, SongMessage, SongTermsAccepted);
    }

    public int PhotoCount { get; set; }

    public int DocumentCount { get; set; }

    /// <summary>Ekstralar sekmesinde listelenen fotoğraf ve belgeler (yalnızca gösterim; sayfa içinde yüklenir / silinir).</summary>
    public IReadOnlyList<LetterPhotoDto> Photos { get; set; } = [];
    public IReadOnlyList<LetterDocumentDto> Documents { get; set; } = [];

    public SaveLetterCommand ToCommand(Guid customerId) => new(
        Id, customerId, SenderName, SenderAddress.ToDto(),
        RecipientName, RecipientType, RecipientDetail, RecipientAddress.ToDto(),
        Content, Paper, Envelope, Font, Ink, ScentId, PostcardIds,
        RecipientFatherName, RecipientWard, Size, ContentFormatted, DateOnEnvelope, WithCalendar, ToSongRequestInput());

    /// <summary>Aynı türdeki son mektubun alıcı / gönderen bilgilerini forma yazar (yeni mektupta).</summary>
    public void ApplyPrefill(LetterPrefillDto p)
    {
        RecipientType = p.RecipientType;
        RecipientName = p.RecipientName;
        RecipientDetail = p.RecipientDetail;
        RecipientFatherName = p.RecipientFatherName;
        RecipientWard = p.RecipientWard;
        RecipientAddress = AddressInput.From(p.RecipientAddress);
        SenderName = p.SenderName;
        SenderAddress = AddressInput.From(p.SenderAddress);
    }

    public static LetterFormViewModel From(LetterDetailsDto d) => new()
    {
        Id = d.Id,
        SenderName = d.SenderName,
        SenderAddress = AddressInput.From(d.SenderAddress),
        RecipientName = d.RecipientName,
        RecipientType = d.RecipientType,
        RecipientDetail = d.RecipientDetail,
        RecipientFatherName = d.RecipientFatherName,
        RecipientWard = d.RecipientWard,
        RecipientAddress = AddressInput.From(d.RecipientAddress),
        Content = d.Content,
        ContentFormatted = d.ContentHtml,
        Paper = d.Style.Paper,
        Envelope = d.Style.Envelope,
        Font = d.Style.Font,
        Ink = d.Style.Ink,
        Size = d.Style.Size,
        ScentId = d.Scent?.ScentId,
        ScentName = d.Scent?.Name,
        PostcardIds = d.Postcards.Where(p => p.DesignId is not null).Select(p => p.DesignId!.Value).ToList(),
        CurrentPostcards = d.Postcards.Where(p => p.DesignId is not null)
            .Select(p => new PostcardChoice { Id = p.DesignId!.Value, Title = p.Title, Category = p.Category }).ToList(),
        DateOnEnvelope = d.DateOnEnvelope,
        WrittenOn = d.WrittenOn,
        WithCalendar = d.WithCalendar,
        WithSongRequest = d.SongRequest is not null,
        SongRadioId = d.SongRequest?.RadioId,
        SongAirAt = d.SongRequest?.AirAtUtc.ToString("o"),
        SongTitle = d.SongRequest?.Song,
        SongArtist = d.SongRequest?.Artist,
        SongMessage = d.SongRequest?.Message,
        CurrentSongRequest = d.SongRequest,
        SongTermsAccepted = d.SongRequest is not null,
        PhotoCount = d.Photos.Count,
        DocumentCount = d.Documents.Count,
        Photos = d.Photos,
        Documents = d.Documents
    };
}

public sealed class CheckoutViewModel
{
    public required LetterDetailsDto Letter { get; init; }
    public required QuoteDto Quote { get; init; }
}

/// <summary>Hesabım'da e-posta veya cep telefonu satırı: değiştir formu ve onay kodu alanı.</summary>
public sealed class ContactFieldModel
{
    public MektupApp.Domain.Customers.ContactChangeKind Kind { get; init; }
    public string Current { get; init; } = "";
    public bool HasPassword { get; init; }
    /// <summary>Kodu gönderilmiş, onay bekleyen değişiklik.</summary>
    public MektupApp.Application.Customers.PendingContactChangeDto? Pending { get; init; }
    /// <summary>Hatalı bir denemeden dönüldü: form açık gelir.</summary>
    public bool Open { get; init; }
    public string? Entered { get; init; }
    public bool IsEmail => Kind == MektupApp.Domain.Customers.ContactChangeKind.Email;
}

public sealed class PendingPaymentViewModel
{
    public required LetterDetailsDto Letter { get; init; }
    public MektupApp.Application.Payments.PaymentStatusDto? Payment { get; init; }
    /// <summary>Havale / EFT bekleniyorsa müşterinin göndereceği hesap ve tutar.</summary>
    public MektupApp.Application.Payments.BankTransferInstructionsDto? BankTransfer { get; init; }
}

public sealed class ShipInput
{
    [Required(ErrorMessage = "Takip kodu zorunludur.")]
    public string TrackingCode { get; set; } = string.Empty;
}
