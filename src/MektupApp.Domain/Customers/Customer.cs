using System.Net.Mail;
using System.Text.RegularExpressions;
using MektupApp.Domain.Common;

namespace MektupApp.Domain.Customers;

/// <summary>Müşteri aggregate root'u (üyelik).</summary>
public sealed class Customer : AggregateRoot
{
    private Customer() { } // EF Core

    public string FullName { get; private set; } = string.Empty;
    public Email Email { get; private set; } = null!;
    public PhoneNumber Phone { get; private set; } = null!;
    /// <summary>Google ile oluşturulan hesaplarda boştur (şifreyle giriş yapılamaz).</summary>
    public string PasswordHash { get; private set; } = string.Empty;
    /// <summary>Bağlı Google hesabının kalıcı kimliği ("sub"). E-posta değişse de aynı kalır.</summary>
    public string? GoogleSubject { get; private set; }

    public bool HasPassword => !string.IsNullOrEmpty(PasswordHash);
    public bool IsAdmin { get; private set; }
    public bool IsActive { get; private set; } = true;
    public DateTime CreatedAt { get; private set; }

    /// <summary>İsteğe bağlı; doğum günü kampanyaları için. Üye bir kez girer, sonra yalnızca yönetici değiştirebilir.</summary>
    public DateOnly? BirthDate { get; private set; }

    /// <summary>Üyelik günü.</summary>
    public DateOnly MemberSince => DateOnly.FromDateTime(CreatedAt.ToTurkeyTime());

    /// <summary>
    /// Bu kişinin daha önce silinmiş hesabı (e-posta / telefon / Google parmak iziyle eşleşti). Kampanya kullanımları
    /// o hesabın siparişleriyle birlikte sayılır.
    /// </summary>
    public Guid? PreviousCustomerId { get; private set; }

    /// <summary>Silinmiş önceki hesap(lar)ın en eski üyelik günü.</summary>
    public DateOnly? PreviousMemberSince { get; private set; }

    public bool IsReturningMember => PreviousCustomerId is not null;

    /// <summary>Kampanyalarda bakılan üyelik günü: daha önce silinmiş hesabı varsa onun (daha eski) üyelik günü.</summary>
    public DateOnly CampaignMemberSince => PreviousMemberSince is { } previous && previous < MemberSince ? previous : MemberSince;

    /// <summary>
    /// Yeni üye, daha önce silinmiş bir hesapla eşleşti: yeni üye kampanyaları eski üyelik gününe göre hesaplanır
    /// ve davet bağı kurulmaz (davet eden, silinip yeniden açılan hesap için puan kazanmaz).
    /// </summary>
    public void LinkToDeletedAccount(Customer previous)
    {
        if (previous.Id == Id) return;
        if (!previous.IsDeleted) throw new DomainException("Yalnızca silinmiş bir hesaba bağlanılabilir.");
        PreviousCustomerId = previous.Id;
        var since = previous.CampaignMemberSince;
        PreviousMemberSince = PreviousMemberSince is { } current && current < since ? current : since;
        ReferredByCustomerId = null;
    }

    /// <summary>Üyenin bizi nereden duyduğu: seçeneğin kodu (<see cref="AcquisitionChannelOption.Key"/>); eski / sistem hesaplarında boş olabilir.</summary>
    public string? AcquisitionChannel { get; private set; }

    /// <summary>Bu üyenin arkadaşlarıyla paylaştığı benzersiz referans numarası.</summary>
    public string ReferralCode { get; private set; } = string.Empty;

    /// <summary>Bu üyeyi davet eden üye (referans no ile kayıt olduysa).</summary>
    public Guid? ReferredByCustomerId { get; private set; }

    /// <param name="referrer">"Arkadaş" seçilip geçerli bir referans no girildiyse, davet eden üye.</param>
    public static Customer Register(string fullName, Email email, PhoneNumber phone, string passwordHash,
        bool isAdmin = false, string? channel = null, Customer? referrer = null)
    {
        var c = Create(fullName, email, phone, isAdmin, channel, referrer);
        c.PasswordHash = Guard.Required(passwordHash, "Şifre", 500);
        return c;
    }

    /// <summary>Google hesabıyla üyelik: şifre yoktur, giriş Google ile yapılır.</summary>
    public static Customer RegisterWithGoogle(string fullName, Email email, PhoneNumber phone, string googleSubject,
        string? channel = null, Customer? referrer = null)
    {
        var c = Create(fullName, email, phone, isAdmin: false, channel, referrer);
        c.GoogleSubject = Guard.Required(googleSubject, "Google hesabı", 100);
        return c;
    }

    private static Customer Create(string fullName, Email email, PhoneNumber phone, bool isAdmin,
        string? channel, Customer? referrer)
    {
        ValidateChannel(channel, referrer);
        var name = Guard.Required(fullName, "Ad soyad", 100);
        var now = DateTime.UtcNow;
        return new Customer
        {
            FullName = name,
            Email = email,
            Phone = phone,
            IsAdmin = isAdmin,
            IsActive = true,
            CreatedAt = now,
            EmailConfirmedAt = now,
            AcquisitionChannel = channel,
            ReferredByCustomerId = referrer?.Id,
            ReferralCode = Customers.ReferralCode.Generate(name)
        };
    }

    /// <summary>Kodun biçimi burada; listede (aktif) olup olmadığı kayıt servisinde denetlenir.</summary>
    private static void ValidateChannel(string? channel, Customer? referrer)
    {
        if (channel is not null && !AcquisitionChannelOption.IsValidKey(channel))
            throw new DomainException("Geçersiz seçim: bizi nereden duydunuz?");
        if (referrer is not null)
        {
            if (channel != Customers.AcquisitionChannel.Friend)
                throw new DomainException("Referans no sadece 'Arkadaş' seçildiğinde kullanılabilir.");
            if (!referrer.IsActive)
                throw new DomainException("Bu referans no artık geçerli değil.");
        }
    }

    // ---------------- E-posta onayı ----------------

    /// <summary>
    /// E-postasının onaylandığı an. Boşsa üye kayıt formunu doldurup onay kodu ekranına gelmiş ama kodu girmemiştir:
    /// giriş yapamaz, yönetimde "onaylanmadı" olarak görünür.
    /// </summary>
    public DateTime? EmailConfirmedAt { get; private set; }
    public bool IsEmailConfirmed => EmailConfirmedAt is not null;

    /// <summary>Yeni oluşturulan üyeyi onay kodu bekleyen (onaysız) duruma alır.</summary>
    public void RequireEmailConfirmation()
    {
        if (IsAdmin) throw new DomainException("Yönetici hesabı onaysız olamaz.");
        EmailConfirmedAt = null;
    }

    /// <summary>Onaysız üye aynı e-postayla formu yeniden doldurdu: bilgileri son girilenlerle değiştirilir.</summary>
    /// <param name="passwordHash">Şifreyle kayıtta dolu; Google ile kayıtta boş.</param>
    /// <param name="googleSubject">Google ile kayıtta dolu; şifreyle kayıtta boş.</param>
    public void UpdateUnconfirmedRegistration(string fullName, PhoneNumber phone, string? passwordHash, string? googleSubject,
        string? channel, Customer? referrer, DateOnly? birthDate)
    {
        if (IsEmailConfirmed) throw new DomainException("Onaylanmış üyeliğin kayıt bilgileri bu yolla değiştirilemez.");
        if (string.IsNullOrEmpty(passwordHash) && string.IsNullOrEmpty(googleSubject))
            throw new DomainException("Şifre zorunludur.");
        ValidateChannel(channel, referrer);
        FullName = Guard.Required(fullName, "Ad soyad", 100);
        Phone = phone ?? throw new DomainException("Cep telefonu zorunludur.");
        PasswordHash = passwordHash ?? string.Empty;
        GoogleSubject = string.IsNullOrEmpty(googleSubject) ? null : Guard.Required(googleSubject, "Google hesabı", 100);
        AcquisitionChannel = channel;
        ReferredByCustomerId = referrer?.Id;
        BirthDate = null;
        if (birthDate is { } birth) SetBirthDate(birth);
    }

    /// <summary>Onaysız kaydın Google bağlantısı, aynı Google hesabıyla açılan yeni kayda geçer.</summary>
    public void ReleaseUnconfirmedGoogle()
    {
        if (IsEmailConfirmed) throw new DomainException("Onaylanmış üyeliğin Google bağlantısı bu yolla kaldırılamaz.");
        GoogleSubject = null;
    }

    /// <summary>Onay kodu girildi (veya e-postayı Google doğruladı): üyelik tamamlanır.</summary>
    public void ConfirmEmail(DateTime now)
    {
        if (IsEmailConfirmed) return;
        EmailConfirmedAt = now;
    }

    /// <summary>Üyelik oluşturulduktan sonra (kayıt kaydedildiğinde) yayınlanır: hoş geldin bildirimi vb.</summary>
    public void AnnounceRegistered() => Raise(new CustomerRegistered(Id));

    /// <summary>Üretilen kod başka bir üyede varsa (aynı baş harfler + aynı sayı) yenisi atanır.</summary>
    public void RegenerateReferralCode() => ReferralCode = Customers.ReferralCode.Generate(FullName);

    /// <param name="byAdmin">Yönetici düzeltmesi: kayıtlı tarihi değiştirebilir.</param>
    public void SetBirthDate(DateOnly birthDate, bool byAdmin = false)
    {
        if (BirthDate is not null && !byAdmin)
        {
            if (BirthDate == birthDate) return;
            throw new DomainException("Doğum tarihi bir kez girildikten sonra değiştirilemez. Hatalıysa destek ekibimize yazın.");
        }
        var today = DateOnly.FromDateTime(TurkeyTime.Now);
        if (birthDate > today) throw new DomainException("Doğum tarihi bugünden sonra olamaz.");
        if (birthDate < today.AddYears(-120)) throw new DomainException("Geçerli bir doğum tarihi girin.");
        BirthDate = birthDate;
    }

    /// <summary>Onay koduyla doğrulanan yeni e-posta (aynı zamanda giriş adı); benzersizliği uygulama katmanı denetler.</summary>
    public void ChangeEmail(Email email) => Email = email ?? throw new DomainException("E-posta zorunludur.");

    /// <summary>SMS koduyla doğrulanan yeni cep telefonu.</summary>
    public void ChangePhone(PhoneNumber phone) => Phone = phone ?? throw new DomainException("Cep telefonu zorunludur.");

    /// <summary>Ad soyad düzeltmesi (yönetici). Referans no değişmez: paylaşılmış bağlantılar çalışmaya devam eder.</summary>
    public void ChangeFullName(string fullName)
    {
        if (IsDeleted) throw new DomainException("Silinmiş hesabın bilgileri değiştirilemez.");
        FullName = Guard.Required(fullName, "Ad soyad", 100);
    }

    /// <summary>Yönetici, hatalı girilen doğum tarihini silebilir.</summary>
    public void ClearBirthDate() => BirthDate = null;

    public void LinkGoogle(string googleSubject)
    {
        var subject = Guard.Required(googleSubject, "Google hesabı", 100);
        if (GoogleSubject is not null && GoogleSubject != subject)
            throw new DomainException("Hesabınıza zaten başka bir Google hesabı bağlı. Önce onu kaldırın.");
        GoogleSubject = subject;
    }

    /// <summary>Şifresi olmayan hesaptan Google kaldırılamaz; aksi halde üye giriş yapamaz hale gelir.</summary>
    public void UnlinkGoogle()
    {
        if (!HasPassword)
            throw new DomainException("Hesabınız Google ile oluşturulduğu için Google bağlantısı kaldırılamaz.");
        GoogleSubject = null;
    }

    /// <summary>Şifre en son ne zaman değiştirildi; bundan önce açılmış oturumlar geçersiz sayılır.</summary>
    public DateTime? PasswordChangedAt { get; private set; }

    /// <summary>Yeni şifre (Google ile açılmış hesaba da şifre eklenebilir). Açık oturumların kapanması için zaman damgası güncellenir.</summary>
    public void ChangePasswordHash(string passwordHash)
    {
        PasswordHash = Guard.Required(passwordHash, "Şifre", 500);
        // Milisaniyeye yuvarlanır: oturumun açılış anı milisaniye hassasiyetinde tutulduğu için, şifre değişiminin hemen
        // ardından yeniden açılan oturum (Hesabım → şifre değiştir) değişimden "önce" sayılmasın.
        var now = DateTime.UtcNow;
        PasswordChangedAt = new DateTime(now.Ticks - now.Ticks % TimeSpan.TicksPerMillisecond, DateTimeKind.Utc);
    }

    /// <summary>Hesabı askıya alır; kullanıcı giriş yapamaz ve açık oturumu sonlanır.</summary>
    public void Block()
    {
        if (IsAdmin) throw new DomainException("Yönetici hesabı engellenemez. Önce yönetici yetkisini kaldırın.");
        IsActive = false;
    }

    public void Unblock()
    {
        if (IsDeleted) throw new DomainException("Silinmiş hesap yeniden açılamaz.");
        IsActive = true;
    }

    public const string DeletedName = "Silinmiş üye";

    /// <summary>Üyenin hesabını sildiği an; dolu ise kişisel bilgiler silinmiştir.</summary>
    public DateTime? DeletedAt { get; private set; }
    public bool IsDeleted => DeletedAt is not null;

    /// <summary>
    /// Hesabı siler: kişisel bilgiler geri döndürülemez biçimde temizlenir, giriş yapılamaz. Kayıt, sipariş geçmişinin
    /// bağı kopmasın diye adsız olarak kalır; e-posta ve Google hesabı yeni üyelikte yeniden kullanılabilir.
    /// </summary>
    public void DeleteAccount(DateTime now)
    {
        if (IsDeleted) return;
        if (IsAdmin) throw new DomainException("Yönetici hesabı silinemez. Önce yönetici yetkisini kaldırın.");
        FullName = DeletedName;
        Email = new Email($"silindi-{Id:N}@silinmis.invalid");
        Phone = new PhoneNumber("5000000000");
        PasswordHash = string.Empty;
        GoogleSubject = null;
        BirthDate = null;
        ReferredByCustomerId = null;
        ReferralCode = Customers.ReferralCode.Generate(DeletedName);
        // Yönetim notu da kişisel bilgi içerebilir: hesapla birlikte silinir.
        AdminNote = null;
        PasswordChangedAt = now;
        IsActive = false;
        DeletedAt = now;
    }

    public const int AdminNoteMaxLength = 2000;

    /// <summary>Yalnızca yönetimin gördüğü özel açıklama (ör. "telefonla aradı, adresi teyit edildi").</summary>
    public string? AdminNote { get; private set; }

    public void SetAdminNote(string? note)
    {
        var text = note?.Trim();
        if (text?.Length > AdminNoteMaxLength)
            throw new DomainException($"Açıklama en fazla {AdminNoteMaxLength} karakter olabilir.");
        AdminNote = string.IsNullOrEmpty(text) ? null : text;
    }

    public void GrantAdmin()
    {
        if (!IsActive) throw new DomainException("Engellenmiş bir hesaba yönetici yetkisi verilemez.");
        IsAdmin = true;
    }

    public void RevokeAdmin() => IsAdmin = false;
}

public sealed record CustomerRegistered(Guid CustomerId) : DomainEvent;

public sealed record Email
{
    public string Value { get; }

    public Email(string value)
    {
        var v = Guard.Required(value, "E-posta", 200).ToLowerInvariant();
        if (!MailAddress.TryCreate(v, out var parsed) || parsed.Address != v)
            throw new DomainException("Geçerli bir e-posta adresi girin.");
        Value = v;
    }

    public override string ToString() => Value;
}

/// <summary>Türkiye cep telefonu numarası; 5XXXXXXXXX biçiminde saklanır.</summary>
public sealed partial record PhoneNumber
{
    public string Value { get; }

    public PhoneNumber(string value)
    {
        var digits = NonDigits().Replace(value ?? string.Empty, "");
        if (digits.StartsWith("90")) digits = digits[2..];
        if (digits.StartsWith('0')) digits = digits[1..];
        if (digits.Length != 10 || digits[0] != '5')
            throw new DomainException("Geçerli bir cep telefonu numarası girin (5XX XXX XX XX).");
        Value = digits;
    }

    public override string ToString() => $"0{Value[..3]} {Value[3..6]} {Value[6..8]} {Value[8..]}";

    [GeneratedRegex(@"\D")]
    private static partial Regex NonDigits();
}

public interface ICustomerRepository
{
    Task<Customer?> GetAsync(Guid id, CancellationToken ct = default);
    Task<Customer?> GetByEmailAsync(Email email, CancellationToken ct = default);
    Task<Customer?> GetByGoogleSubjectAsync(string googleSubject, CancellationToken ct = default);
    Task<bool> EmailExistsAsync(Email email, CancellationToken ct = default);
    /// <summary>
    /// Numara silinmemiş, e-postası onaylı başka bir üyelikte kayıtlı mı? <paramref name="exceptCustomerId"/> hariç tutulur.
    /// Onaysız üyeler numarayı tutmaz (e-postayı yanlış yazıp başka adresle yeniden kayıt olabilsinler).
    /// </summary>
    Task<bool> PhoneExistsAsync(PhoneNumber phone, Guid? exceptCustomerId = null, CancellationToken ct = default);
    /// <summary>
    /// Bu numarayla kayıtlı, silinmemiş üyeler (telefonla giriş için); e-postası onaylı olanlar önce, sonra en yeni kayıt.
    /// Numara yalnızca onaylı üyeler arasında tekildir; onaysız kayıtlarda birden fazla eşleşme olabilir.
    /// </summary>
    Task<IReadOnlyList<Customer>> ListByPhoneAsync(PhoneNumber phone, CancellationToken ct = default);
    Task<Customer?> GetByReferralCodeAsync(string referralCode, CancellationToken ct = default);
    Task<bool> ReferralCodeExistsAsync(string referralCode, CancellationToken ct = default);
    Task<int> CountReferredAsync(Guid referrerId, CancellationToken ct = default);
    /// <summary>Verilen aralıkta [from, to) kayıt olup hâlâ onay kodunu girmemiş, silinmemiş üyeler (kayıt sırasına göre).</summary>
    Task<IReadOnlyList<Customer>> ListUnconfirmedRegisteredAsync(DateTime fromUtc, DateTime toUtc, CancellationToken ct = default);
    void Add(Customer customer);
}
