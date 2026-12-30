using MektupApp.Domain.Notifications;

namespace MektupApp.Application.Notifications;

/// <summary>Şablonda kullanılabilen yer tutucu: {Ad} gibi. Örnek değer önizlemede kullanılır.</summary>
/// <param name="Highlight">E-postada öne çıkarılır (ör. onay kodu büyük, eşit aralıklı yazılır).</param>
public sealed record EmailPlaceholder(string Name, string Description, string Sample, bool Highlight = false);

/// <summary>Düzenlenebilir alanlar (konu, başlık, metin, buton yazısı).</summary>
public sealed record EmailTemplateText(string Subject, string Heading, string Body, string ButtonText);

/// <summary>Bir e-posta şablonunun tanımı: ne zaman gider, hangi yer tutucular var, varsayılan metin.</summary>
public sealed record EmailTemplateDefinition(
    EmailTemplateKey Key,
    string Group,
    string Name,
    string Description,
    IReadOnlyList<EmailPlaceholder> Placeholders,
    EmailTemplateText Default);

/// <summary>
/// E-posta şablonlarının listesi ve varsayılan metinleri. Metinlerde:
/// {YerTutucu} → değeri; **kalın** → kalın yazı; boş satır → yeni paragraf; tek satır sonu → alt satır.
/// {Marka} ve {Site} her şablonda kullanılabilir.
/// </summary>
public static class EmailTemplateCatalog
{
    public const string CustomerGroup = "Müşteriye giden";
    public const string AccountGroup = "Hesap ve güvenlik";
    public const string AdminGroup = "Yöneticiye giden";

    public static readonly IReadOnlyList<EmailPlaceholder> Common =
    [
        new("Marka", "Marka adı", "BiMektubum"),
        new("Site", "Sitenin adresi", "https://bimektubum.com")
    ];

    private static readonly EmailPlaceholder Ad = new("Ad", "Üyenin adı", "Ayşe");
    private static readonly EmailPlaceholder Alici = new("Alici", "Mektubun alıcısı", "Mehmet Yılmaz");
    private static readonly EmailPlaceholder Sure = new("Sure", "Geçerlilik süresi (dakika)", "15");
    private static readonly EmailPlaceholder Kod = new("Kod", "6 haneli onay kodu", "482913", Highlight: true);
    private static readonly EmailPlaceholder Puan = new("Puan", "Kazanılan puan", "14,50");
    private static readonly EmailPlaceholder Bakiye = new("Bakiye", "Güncel puan bakiyesi", "52,00");
    private static readonly EmailPlaceholder Tarih = new("Tarih", "İşlem zamanı", "02.12.2026 14:30");

    public static readonly IReadOnlyList<EmailTemplateDefinition> All =
    [
        new(EmailTemplateKey.Welcome, CustomerGroup, "Hoş geldiniz",
            "Üyelik onaylandığında (bildirim ayarlarında açıksa).",
            [Ad, new("ReferansNo", "Üyenin referans numarası", "AY4821")],
            new("{Marka}'a hoş geldiniz 💌", "Hoş geldiniz, {Ad}!",
                "Üyeliğiniz oluşturuldu. Artık sevdiklerinize kağıt kokan mektuplar gönderebilirsiniz: siz yazın, biz basıp zarflayalım ve kayıtlı posta ile gönderelim.\n\n" +
                "Referans numaranız: **{ReferansNo}**. Arkadaşlarınız bu numarayla üye olup mektup gönderdikçe siz MektupPuan kazanırsınız.",
                "İlk Mektubumu Yaz")),

        new(EmailTemplateKey.OrderPaid, CustomerGroup, "Sipariş alındı",
            "Ödeme alındığında (havalede ödeme onaylanınca).",
            [Ad, Alici, new("Tutar", "Ödenen tutar", "305,00 ₺")],
            new("Siparişiniz alındı – {Alici}", "Siparişiniz alındı",
                "Merhaba {Ad}, **{Alici}** adlı alıcıya yazdığınız mektubun siparişi alındı. Ödenen tutar: {Tutar}.\n\n" +
                "Mektubunuz ilk iş gününde basılıp zarflanacak ve kayıtlı posta ile gönderilecek. Postaya verildiğinde takip kodunuzu ayrıca ileteceğiz.",
                "Siparişi Görüntüle")),

        new(EmailTemplateKey.BankTransferInstructions, CustomerGroup, "Havale bilgileri",
            "Müşteri havale / EFT ile sipariş oluşturduğunda: gönderilecek hesap, tutar, açıklamaya yazılacak sipariş no ve son gün.",
            [Ad, Alici, new("Tutar", "Gönderilecek tutar", "289,75 ₺"),
             new("Banka", "Banka adı", "Ziraat Bankası"), new("HesapSahibi", "Hesap sahibi", "BiMektubum Ltd. Şti."),
             new("Iban", "IBAN", "TR33 0006 1005 1978 6457 8413 26"),
             new("SiparisNo", "Havale açıklamasına yazılacak sipariş no", "SY548640", Highlight: true),
             new("SonGun", "Havalenin son günü", "11.12.2026 14:30")],
            new("Havale bilgileriniz – sipariş {SiparisNo}", "Havale bilgileriniz 🏦",
                "Merhaba {Ad}, **{Alici}** adlı alıcıya mektubunuzun siparişi oluşturuldu. Ödemeniz hesabımıza geçince mektubunuz basıma alınacak.\n\n" +
                "Banka: {Banka}\nHesap sahibi: {HesapSahibi}\nIBAN: **{Iban}**\nTutar: **{Tutar}**\n\n" +
                "Havale açıklamasına yalnızca sipariş numaranızı yazın:\n{SiparisNo}\n\n" +
                "Son gün: **{SonGun}**. Bu tarihe kadar hesabımıza geçmeyen sipariş iptal olur ve mektubunuz taslaklarınıza döner.",
                "Siparişi Görüntüle")),

        new(EmailTemplateKey.LetterShipped, CustomerGroup, "Mektup postaya verildi",
            "Mektup postaya verilip takip kodu girildiğinde.",
            [Ad, Alici, new("TakipKodu", "Posta takip kodu", "RR123456789TR", Highlight: true)],
            new("Mektubunuz yola çıktı – takip kodu {TakipKodu}", "Mektubunuz yola çıktı ✉️",
                "Merhaba {Ad}, **{Alici}** adlı alıcıya mektubunuz postaya verildi.\n\n" +
                "Takip kodunuz: {TakipKodu}",
                "Gönderiyi Takip Et")),

        new(EmailTemplateKey.LetterDelivered, CustomerGroup, "Mektup teslim edildi",
            "Mektup alıcıya teslim edildiğinde; yorum yazmaya davet eder.",
            [Ad, Alici],
            new("Mektubunuz teslim edildi – {Alici}", "Mektubunuz teslim edildi 💌",
                "Merhaba {Ad}, **{Alici}** adlı alıcıya gönderdiğiniz mektup yerine ulaştı.\n\n" +
                "Deneyiminizi paylaşırsanız çok seviniriz; yorumunuz diğer müşterilerimize yol gösterir.",
                "Değerlendir")),

        new(EmailTemplateKey.OrderCancelledWithRefund, CustomerGroup, "Sipariş iptal (iadeli)",
            "Ödenmiş sipariş iptal edilip para iadesi başlatıldığında.",
            [Ad, Alici, new("IadeTutari", "İade edilen tutar", "305,00 ₺")],
            new("Siparişiniz iptal edildi – {Alici}", "Siparişiniz iptal edildi",
                "Merhaba {Ad}, **{Alici}** adlı alıcıya mektubunuzun siparişi iptal edildi.\n\n" +
                "**{IadeTutari}** iadeniz başlatıldı. Tutarın kartınıza yansıması bankanıza göre birkaç iş günü sürebilir. Kullandığınız MektupPuan hesabınıza geri yüklendi.",
                "Mektuplarım")),

        new(EmailTemplateKey.OrderCancelled, CustomerGroup, "Sipariş iptal (iadesiz)",
            "Sipariş iptal edildiğinde, iade edilecek para yoksa (ör. tamamı puanla ödenmiş).",
            [Ad, Alici],
            new("Siparişiniz iptal edildi – {Alici}", "Siparişiniz iptal edildi",
                "Merhaba {Ad}, **{Alici}** adlı alıcıya mektubunuzun siparişi iptal edildi.\n\n" +
                "Kullandığınız MektupPuan varsa hesabınıza geri yüklendi.",
                "Mektuplarım")),

        new(EmailTemplateKey.PointsEarned, CustomerGroup, "MektupPuan kazanıldı",
            "Gönderilen mektup için puan hesaba geçtiğinde.",
            [Ad, Puan, Bakiye],
            new("{Puan} MektupPuan kazandınız 🎁", "MektupPuan kazandınız 🎁",
                "Merhaba {Ad}, postaya verilen mektubunuz için **{Puan} MektupPuan** hesabınıza yüklendi.\n\n" +
                "Güncel bakiyeniz: **{Bakiye} puan**. Puanlarınızı bir sonraki mektubunuzun ödemesinde kullanabilirsiniz.",
                "Puanlarım")),

        new(EmailTemplateKey.ReferralPointsEarned, CustomerGroup, "Referans puanı kazanıldı",
            "Davet edilen üye mektup gönderdiğinde, davet edene.",
            [Ad, new("Arkadas", "Davet edilen üyenin adı", "Zeynep K."), Puan, Bakiye],
            new("Davetiniz kazandırdı: {Puan} MektupPuan", "Davetiniz kazandırdı 🎉",
                "Merhaba {Ad}, davet ettiğiniz **{Arkadas}** bir mektup gönderdi ve size **{Puan} MektupPuan** kazandırdı.\n\n" +
                "Güncel bakiyeniz: **{Bakiye} puan**.",
                "Puanlarım")),

        new(EmailTemplateKey.RegistrationCode, AccountGroup, "Üyelik onay kodu",
            "Kayıt formu doldurulunca e-postayı onaylamak için.",
            [Ad, Kod, Sure],
            new("{Marka} üyelik onay kodunuz: {Kod}", "E-posta adresinizi onaylayın",
                "Merhaba {Ad}, {Marka} üyeliğinizi tamamlamak için son bir adım kaldı.\n\n" +
                "Onay kodunuz: {Kod}\n\n" +
                "Kodu kayıt ekranındaki onay alanına girin. Kod **{Sure} dakika** geçerlidir.\n\n" +
                "Üye olmak isteyen siz değilseniz bu e-postayı dikkate almayın; kod girilmeden üyelik oluşmaz.",
                "Kodu Gir")),

        new(EmailTemplateKey.PasswordReset, AccountGroup, "Şifre sıfırlama",
            "Şifremi unuttum (e-posta ile) talebinde; butonda sıfırlama bağlantısı vardır.",
            [Ad, Sure],
            new("{Marka} şifre sıfırlama", "Şifrenizi sıfırlayın",
                "Merhaba {Ad}, hesabınız için şifre sıfırlama talebi aldık. Yeni şifrenizi belirlemek için aşağıdaki düğmeye tıklayın.\n\n" +
                "Bağlantı **{Sure} dakika** geçerlidir ve yalnızca bir kez kullanılabilir.\n\n" +
                "Bu talebi siz yapmadıysanız bu e-postayı dikkate almayın; şifreniz değişmez.",
                "Yeni Şifre Belirle")),

        new(EmailTemplateKey.EmailChangeCode, AccountGroup, "E-posta değişikliği onay kodu",
            "Üye Hesabım'dan e-posta adresini değiştirirken, yeni adrese.",
            [Ad, Kod, Sure],
            new("{Marka} e-posta onay kodunuz: {Kod}", "E-posta adresinizi onaylayın",
                "Merhaba {Ad}, {Marka} hesabınızın e-posta adresini bu adresle değiştirmek istediniz.\n\n" +
                "Onay kodunuz: {Kod}\n\n" +
                "Kodu Hesabım sayfasındaki onay alanına girin. Kod **{Sure} dakika** geçerlidir.\n\n" +
                "Bu talebi siz yapmadıysanız bu e-postayı dikkate almayın; hesabınızdaki e-posta değişmez.",
                "Hesabıma Git")),

        new(EmailTemplateKey.AccountDeleted, AccountGroup, "Hesap silindi",
            "Üye hesabını sildiğinde, son bilgilendirme.",
            [Ad],
            new("{Marka} hesabınız silindi", "Hesabınız silindi",
                "Merhaba {Ad}, isteğiniz üzerine {Marka} hesabınız silindi. Kişisel bilgileriniz, mektuplarınız, fotoğraf ve belgeleriniz kaldırıldı.\n\n" +
                "Sipariş ve ödeme kayıtları yasal saklama süresi boyunca tutulur.\n\n" +
                "Bu işlemi siz yapmadıysanız lütfen bizimle hemen iletişime geçin.",
                "Siteye Git")),

        new(EmailTemplateKey.AdminNewCustomer, AdminGroup, "Yeni üyelik",
            "Yeni üye onaylandığında yöneticilere (bildirim ayarlarında açıksa).",
            [new("AdSoyad", "Üyenin adı soyadı", "Ayşe Demir"), new("Eposta", "Üyenin e-postası", "ayse@example.com"),
             new("Telefon", "Üyenin telefonu", "0555 123 45 67"), Tarih],
            new("Yeni üye: {AdSoyad}", "Yeni üyelik 🎉",
                "**{AdSoyad}** {Marka}'a üye oldu.\n\n" +
                "E-posta: {Eposta}\nTelefon: {Telefon}\nKayıt: {Tarih}",
                "Müşteriyi Görüntüle")),

        new(EmailTemplateKey.AdminNewOrder, AdminGroup, "Yeni sipariş",
            "Ödemesi alınan sipariş için yöneticilere.",
            AdminOrderPlaceholders(),
            new("Yeni sipariş – {SiparisNo} ({Tutar})", "Yeni sipariş alındı 📬",
                "Sipariş no: **{SiparisNo}**\nMüşteri: {Musteri}\nAlıcı: {Alici} {Sehir}\n\n" +
                "Tutar: **{Tutar}**\nÖdeme: {OdemeYontemi}\nTarih: {Tarih}\n\n" +
                "Ödeme alındı; mektup basıma hazır.",
                "Siparişi Görüntüle")),

        new(EmailTemplateKey.AdminNewBankTransferOrder, AdminGroup, "Yeni havale siparişi",
            "Havale / EFT siparişi oluşturulunca (ödeme henüz gelmedi) yöneticilere.",
            AdminOrderPlaceholders(),
            new("Yeni havale siparişi (ödeme bekleniyor) – {SiparisNo}", "Yeni havale siparişi 🏦",
                "Sipariş no: **{SiparisNo}**\nMüşteri: {Musteri}\nAlıcı: {Alici} {Sehir}\n\n" +
                "Tutar: **{Tutar}**\nÖdeme: {OdemeYontemi}\nTarih: {Tarih}\n\n" +
                "Ödeme henüz gelmedi. Havale hesaba geçince yönetim panelindeki **Havale / EFT** ekranından onaylayın.",
                "Siparişi Görüntüle")),

        new(EmailTemplateKey.AdminUnconfirmedRegistration, AdminGroup, "Onaylanmamış üyelik",
            "Kayıt formunu dolduran kişi 2 dakika içinde onay kodunu girmezse yöneticilere (kişi başına bir kez).",
            [new("AdSoyad", "Kayıt olan kişinin adı soyadı", "Ayşe Demir"), new("Eposta", "E-posta adresi", "ayse@example.com"),
             new("Telefon", "Telefon", "0555 123 45 67"), new("Tarih", "Kayıt formunu doldurduğu an", "04.12.2026 14:05")],
            new("Onaylanmamış üyelik – {AdSoyad}", "Onay kodu girilmedi ⏳",
                "**{AdSoyad}** kayıt formunu doldurdu ama 2 dakikadır onay kodunu girmedi.\n\n" +
                "E-posta: {Eposta}\nTelefon: {Telefon}\nKayıt: {Tarih}\n\n" +
                "Bu kişi kodu girene kadar giriş yapamaz. Arayıp yardımcı olabilir ya da kimliğinden eminseniz " +
                "üye sayfasından üyeliği onaylayabilirsiniz.",
                "Üyeyi Görüntüle")),

        new(EmailTemplateKey.AdminBirthdayReminder, AdminGroup, "Yarın doğum günü olan üyeler",
            "Her sabah, ertesi gün doğum günü olan üyeler için yöneticilere (doğum günü olan yoksa gönderilmez).",
            [new("Tarih", "Doğum günü (yarın)", "28.12.2026 Pazartesi"), new("Sayi", "Doğum günü olan üye sayısı", "2"),
             new("Liste", "Üyeler: ad soyad, yaş, telefon, e-posta (her biri ayrı satırda)",
                 "• Ayşe Demir – 30 yaşına giriyor – 0555 123 45 67 – ayse@example.com\n• Mehmet Kaya – 0532 765 43 21 – mehmet@example.com")],
            new("Yarın doğum günü: {Sayi} üye ({Tarih})", "Yarın doğum günü olan üyeler 🎂",
                "**{Tarih}** tarihinde doğum günü olan **{Sayi}** üye var:\n\n" +
                "{Liste}\n\n" +
                "Kutlama mesajı ya da doğum günü kampanyası için hatırlatmadır.",
                "Müşterileri Görüntüle")),

        new(EmailTemplateKey.AdminSongRequestForwarded, AdminGroup, "Radyo istek parça",
            "Zamanı gelen istek parça radyoya iletilirken yöneticilere bir kopya (WhatsApp gönderimi kapalıysa radyoya buradan iletin).",
            SongRequestPlaceholders(),
            new("İstek parça – {Radyo} – {Yayin}", "Radyo istek parça 📻",
                "**{Durum}**\n\n" +
                "Radyo: **{Radyo}** ({RadyoTelefon})\nYayın: **{Yayin}**\n\n" +
                "Şarkı: **{Sarki}**\nKimden: {Kimden}\nKime: {Kime}\nMesaj: {Mesaj}\n\n" +
                "Sipariş no: {SiparisNo}",
                "Siparişi Görüntüle")),

        new(EmailTemplateKey.AdminSongRequestFailed, AdminGroup, "Radyo istek parça iletilemedi",
            "İstek parça radyoya iletilemezse (WhatsApp hatası ya da ödeme yayın saatinden sonra onaylandı) yöneticilere.",
            [.. SongRequestPlaceholders(withStatus: false), new("Neden", "İletilemeyiş nedeni", "Yayın saati geçti.")],
            new("İstek parça iletilemedi – {SiparisNo}", "İstek parça iletilemedi ⚠️",
                "Aşağıdaki istek parça radyoya iletilemedi: **{Neden}**\n\n" +
                "Radyo: **{Radyo}** ({RadyoTelefon})\nYayın: **{Yayin}**\n\n" +
                "Şarkı: **{Sarki}**\nKimden: {Kimden}\nKime: {Kime}\nMesaj: {Mesaj}\n\n" +
                "Sipariş no: {SiparisNo}. Radyoya elle iletebilir ya da müşteriyle iletişime geçebilirsiniz.",
                "Siparişi Görüntüle")),

        new(EmailTemplateKey.Test, AdminGroup, "Test e-postası",
            "Yönetim → Bildirimler'deki \"test gönder\" ile.",
            [],
            new("{Marka} test e-postası", "Test e-postası",
                "Bu e-postayı aldıysanız e-posta ayarlarınız çalışıyor.",
                "Siteye Git"))
    ];

    private static IReadOnlyList<EmailPlaceholder> AdminOrderPlaceholders() =>
    [
        new("SiparisNo", "Sipariş numarası", "MK-102345"), new("Musteri", "Müşterinin adı soyadı", "Ayşe Demir"),
        Alici, new("Sehir", "Alıcının şehri (parantez içinde, yoksa boş)", "(Ankara)"),
        new("Tutar", "Sipariş tutarı", "305,00 ₺"), new("OdemeYontemi", "Ödeme yöntemi", "Kredi / banka kartı"), Tarih
    ];

    private static IReadOnlyList<EmailPlaceholder> SongRequestPlaceholders(bool withStatus = true) =>
    [
        .. (withStatus ? new[] { new EmailPlaceholder("Durum", "Nasıl iletildiği", "WhatsApp ile radyoya iletildi.") } : Array.Empty<EmailPlaceholder>()),
        new("Radyo", "Radyonun adı", "Örnek FM"), new("RadyoTelefon", "Radyonun WhatsApp numarası", "0555 123 45 67"),
        new("Yayin", "Seçilen yayın saati", "30.12.2026 Çarşamba 21:00"),
        new("Sarki", "Şarkı ve sanatçı", "Gesi Bağları – Neşet Ertaş"),
        new("Kimden", "Gönderenin adı", "Ayşe Demir"), new("Kime", "Alıcının adı", "Mehmet Demir"),
        new("Mesaj", "İthaf mesajı (yoksa \"—\")", "Seni çok özledik, yolunu gözlüyoruz."),
        new("SiparisNo", "Sipariş numarası", "AD123456")
    ];

    public static EmailTemplateDefinition Get(EmailTemplateKey key) =>
        All.FirstOrDefault(d => d.Key == key) ?? throw new ArgumentOutOfRangeException(nameof(key));
}

/// <summary>Yönetimde düzenlenmiş şablon metinleri (yoksa varsayılan kullanılır). Gönderim anında hızlı okunur.</summary>
public interface IEmailTemplateOverrides
{
    EmailTemplateText? Find(EmailTemplateKey key);
    /// <summary>Şablon kaydedildi / silindi: sonraki gönderimler yeni metni kullansın.</summary>
    void Invalidate();
}
