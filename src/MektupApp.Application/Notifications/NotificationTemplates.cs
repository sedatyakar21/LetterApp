using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using MektupApp.Domain.Notifications;

namespace MektupApp.Application.Notifications;

/// <summary>Bildirimdeki bağlantılar için sitenin adresi (ör. https://bimektubum.com).</summary>
public sealed class NotificationOptions
{
    public const string Section = "Notifications";
    public string SiteUrl { get; set; } = "https://bimektubum.com";
    public string BrandName { get; set; } = "BiMektubum";
}

/// <summary>Bir bildirimin SMS ve e-posta içerikleri; anlık bildirim gidecekse <see cref="Push"/>.</summary>
public sealed record NotificationContent(NotificationType Type, string SmsText, string EmailSubject, string EmailText, string EmailHtml)
{
    /// <summary>Mobil uygulamaya anlık bildirim içeriği; null ise bu olay için anlık bildirim gönderilmez.</summary>
    public PushContent? Push { get; init; }
    /// <summary>WhatsApp şablon mesajı; null ise bu olay WhatsApp'tan gönderilemez.</summary>
    public WhatsAppContent? WhatsApp { get; init; }
}

/// <summary>
/// WhatsApp şablon mesajı: <see cref="Template"/> mantıksal addır (ör. "LetterDelivered"); Meta'daki şablon adı ayardan
/// gelir. Gövde değişkenleri sırasıyla {{1}}, {{2}}…; <see cref="ButtonParam"/> web sitesi düğmesinin adresindeki {{1}}.
/// </summary>
public sealed record WhatsAppContent(string Template, IReadOnlyList<string> BodyParams, string? ButtonParam = null);

/// <summary>
/// Anlık bildirim: başlık, kısa metin ve uygulamaya giden veri. Veride "screen" dokununca açılacak ekranı söyler
/// (letter / letters / points / tracking / home); "letterId", "trackingCode" gerektiğinde eklenir.
/// </summary>
public sealed record PushContent(string Title, string Body, IReadOnlyDictionary<string, string> Data);

/// <summary>
/// Bildirim metinleri. SMS'ler kısa tutulur (Türkçe karakterli SMS 155 karakterde bölünür) ve kodda sabittir.
/// E-postaların konu, başlık, metin ve buton yazısı Yönetim → E-posta Şablonları'ndan düzenlenebilir
/// (<see cref="EmailTemplateCatalog"/>); düzenlenmemişse varsayılan metin kullanılır. E-postalar markalı, sade bir HTML
/// çerçeveyle gönderilir; yer tutucu değerleri ve şablon metni HTML'e kaçışlanarak yazılır.
/// </summary>
public sealed partial class NotificationTemplates(NotificationOptions options, IEmailTemplateOverrides? overrides = null)
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
    private string Site => options.SiteUrl.TrimEnd('/');
    private string Brand => options.BrandName;

    public NotificationContent Welcome(string name, string referralCode) => Email(NotificationType.Welcome, EmailTemplateKey.Welcome,
        new() { ["Ad"] = FirstName(name), ["ReferansNo"] = referralCode },
        $"{Site}/mektup-yaz",
        sms: $"{Brand}'a hoş geldiniz {FirstName(name)}! İlk mektubunuzu yazmak için: {Site}/mektup-yaz");

    public NotificationContent OrderPaid(string name, string recipientName, decimal amount, Guid letterId) => Email(NotificationType.OrderPaid, EmailTemplateKey.OrderPaid,
        new() { ["Ad"] = FirstName(name), ["Alici"] = recipientName, ["Tutar"] = Money(amount) },
        $"{Site}/mektup/{letterId}",
        sms: $"{Brand}: {recipientName} adlı alıcıya mektubunuzun siparişi alındı{(amount > 0 ? $" ({SmsMoney(amount)})" : "")}. İlk iş gününde postaya verilecek.")
        with { Push = Push(NotificationType.OrderPaid, "Siparişiniz alındı ✉️",
            $"{recipientName} adlı alıcıya mektubunuz ilk iş gününde postaya verilecek.", "letter", letterId) };

    public NotificationContent LetterShipped(string name, string recipientName, string trackingCode, Guid? letterId = null) => Email(NotificationType.LetterShipped, EmailTemplateKey.LetterShipped,
        new() { ["Ad"] = FirstName(name), ["Alici"] = recipientName, ["TakipKodu"] = trackingCode },
        $"{Site}/takip?code={Uri.EscapeDataString(trackingCode)}",
        sms: $"{Brand}: Mektubunuz yola çıktı! Takip kodu: {trackingCode} – {Site}/takip?code={trackingCode}")
        with { Push = Push(NotificationType.LetterShipped, "Mektubunuz yola çıktı 📮",
            $"{recipientName} adlı alıcıya mektubunuz postaya verildi. Takip kodu: {trackingCode}",
            letterId is null ? "tracking" : "letter", letterId, trackingCode) };

    public NotificationContent LetterDelivered(string name, string recipientName, Guid letterId) => Email(NotificationType.LetterDelivered, EmailTemplateKey.LetterDelivered,
        new() { ["Ad"] = FirstName(name), ["Alici"] = recipientName },
        $"{Site}/mektup/{letterId}/yorum",
        sms: $"{Brand}: Mektubunuz {recipientName} adlı alıcıya teslim edildi. Yorum yazın: {Site}/mektup/{letterId}/yorum")
        with { Push = Push(NotificationType.LetterDelivered, "Mektubunuz teslim edildi 💌",
            $"{recipientName} adlı alıcıya mektubunuz teslim edildi. Dokunun, yorumunuzu yazın ⭐", "letter", letterId),
            // Meta şablonu: {{1}} ad, {{2}} alıcı; dinamik düğme adresi https://…/mektup/{{1}} (Meta değişkeni yalnızca
            // adresin sonunda kabul eder), değişken "mektup-no/yorum".
            WhatsApp = new WhatsAppContent(nameof(NotificationType.LetterDelivered), [FirstName(name), recipientName], $"{letterId}/yorum") };

    public NotificationContent OrderCancelled(string name, string recipientName, decimal refundAmount, Guid? letterId = null) => (refundAmount > 0
        ? Email(NotificationType.OrderCancelled, EmailTemplateKey.OrderCancelledWithRefund,
            new() { ["Ad"] = FirstName(name), ["Alici"] = recipientName, ["IadeTutari"] = Money(refundAmount) },
            $"{Site}/mektuplarim",
            sms: $"{Brand}: {recipientName} adlı alıcıya mektubunuz iptal edildi. {SmsMoney(refundAmount)} iadeniz başlatıldı.")
        : Email(NotificationType.OrderCancelled, EmailTemplateKey.OrderCancelled,
            new() { ["Ad"] = FirstName(name), ["Alici"] = recipientName },
            $"{Site}/mektuplarim",
            sms: $"{Brand}: {recipientName} adlı alıcıya mektubunuz iptal edildi."))
        with { Push = Push(NotificationType.OrderCancelled, "Siparişiniz iptal edildi",
            refundAmount > 0
                ? $"{recipientName} adlı alıcıya mektubunuz iptal edildi. {Money(refundAmount)} iadeniz başlatıldı."
                : $"{recipientName} adlı alıcıya mektubunuz iptal edildi.",
            letterId is null ? "letters" : "letter", letterId) };

    /// <summary>Havale siparişi oluştu: hesap bilgileri, tutar, açıklamaya yazılacak sipariş no ve son gün (e-posta + anlık; SMS yok).</summary>
    public NotificationContent BankTransferInstructions(string name, string recipientName, string bankName, string accountHolder,
        string iban, decimal amount, string orderNo, DateTime dueAtUtc, Guid letterId)
    {
        var due = MektupApp.Domain.Common.TurkeyTime.FromUtc(dueAtUtc).ToString("dd.MM.yyyy HH:mm", Tr);
        return Email(NotificationType.BankTransferInstructions, EmailTemplateKey.BankTransferInstructions,
            new()
            {
                ["Ad"] = FirstName(name), ["Alici"] = recipientName, ["Tutar"] = Money(amount), ["Banka"] = bankName,
                ["HesapSahibi"] = accountHolder, ["Iban"] = iban, ["SiparisNo"] = orderNo, ["SonGun"] = due
            },
            $"{Site}/mektup/{letterId}/odeme")
            with { Push = Push(NotificationType.BankTransferInstructions, $"Havale bilgileriniz 🏦 #{orderNo}",
                $"{Money(amount)} tutarını {due} tarihine kadar {iban} ({bankName}) hesabına gönderin. Açıklamaya {orderNo} yazın.",
                "letter", letterId) };
    }

    /// <summary>Siparişe fatura eklendi: yalnızca anlık bildirim (dokununca mektup detayı açılır).</summary>
    public NotificationContent InvoiceAdded(string recipientName, Guid letterId) =>
        new(NotificationType.InvoiceAdded, "", "", "", "")
        {
            Push = Push(NotificationType.InvoiceAdded, "Faturanız hazır 🧾",
                $"{recipientName} adlı alıcıya gönderdiğiniz mektubun faturası eklendi. Görüntülemek için dokunun.", "letter", letterId)
        };

    public NotificationContent PointsEarned(string name, decimal points, decimal balance) => Email(NotificationType.PointsEarned, EmailTemplateKey.PointsEarned,
        new() { ["Ad"] = FirstName(name), ["Puan"] = points.ToString("N2", Tr), ["Bakiye"] = balance.ToString("N2", Tr) },
        $"{Site}/puanlarim",
        sms: $"{Brand}: Tebrikler! Mektubunuz için {points.ToString("N2", Tr)} MektupPuan kazandınız. Bakiye: {balance.ToString("N2", Tr)}")
        with { Push = Push(NotificationType.PointsEarned, "MektupPuan kazandınız 🎉",
            $"Mektubunuz için {points.ToString("N2", Tr)} MektupPuan kazandınız. Bakiyeniz: {balance.ToString("N2", Tr)}", "points") };

    public NotificationContent ReferralPointsEarned(string name, string friendName, decimal points, decimal balance) => Email(NotificationType.ReferralPointsEarned, EmailTemplateKey.ReferralPointsEarned,
        new() { ["Ad"] = FirstName(name), ["Arkadas"] = friendName, ["Puan"] = points.ToString("N2", Tr), ["Bakiye"] = balance.ToString("N2", Tr) },
        $"{Site}/puanlarim",
        sms: $"{Brand}: Davet ettiğiniz {friendName} mektup gönderdi; {points.ToString("N2", Tr)} MektupPuan kazandınız. Bakiye: {balance.ToString("N2", Tr)}")
        with { Push = Push(NotificationType.ReferralPointsEarned, "Davet puanı kazandınız 🎉",
            $"Davet ettiğiniz {friendName} mektup gönderdi; {points.ToString("N2", Tr)} MektupPuan kazandınız.", "points") };

    // ---------------- Yöneticiye giden e-postalar ----------------

    private const string AdminFooter = "Bu e-posta yönetim panelindeki yönetici bildirimleri ayarı nedeniyle gönderilmiştir.";

    public NotificationContent AdminNewCustomer(string name, string email, string phone, Guid customerId) => Email(NotificationType.AdminNewCustomer, EmailTemplateKey.AdminNewCustomer,
        new() { ["AdSoyad"] = name, ["Eposta"] = email, ["Telefon"] = FormatPhone(phone), ["Tarih"] = NowText() },
        $"{Site}/yonetim/customers/details/{customerId}",
        footer: AdminFooter);

    /// <param name="bankTransfer">Havale siparişi: ödeme henüz gelmedi, onay bekliyor.</param>
    public NotificationContent AdminNewOrder(string orderNumber, string customerName, string recipientName, string recipientCity,
        decimal amount, string paymentMethod, bool bankTransfer, Guid letterId) => Email(NotificationType.AdminNewOrder,
        bankTransfer ? EmailTemplateKey.AdminNewBankTransferOrder : EmailTemplateKey.AdminNewOrder,
        new()
        {
            ["SiparisNo"] = orderNumber, ["Musteri"] = customerName, ["Alici"] = recipientName,
            ["Sehir"] = recipientCity.Length > 0 ? $"({recipientCity})" : "", ["Tutar"] = Money(amount),
            ["OdemeYontemi"] = paymentMethod, ["Tarih"] = NowText()
        },
        $"{Site}/yonetim/orders/details/{letterId}",
        footer: AdminFooter);

    /// <summary>Kayıt formunu dolduran kişi belirlenen süre içinde onay kodunu girmedi.</summary>
    public NotificationContent AdminUnconfirmedRegistration(string name, string email, string phone, DateTime createdAtUtc, Guid customerId) =>
        Email(NotificationType.AdminUnconfirmedRegistration, EmailTemplateKey.AdminUnconfirmedRegistration,
            new()
            {
                ["AdSoyad"] = name, ["Eposta"] = email, ["Telefon"] = FormatPhone(phone),
                ["Tarih"] = MektupApp.Domain.Common.TurkeyTime.FromUtc(createdAtUtc).ToString("dd.MM.yyyy HH:mm", Tr)
            },
            $"{Site}/yonetim/customers/details/{customerId}",
            footer: AdminFooter);

    /// <summary>Ertesi gün doğum günü olan üyeler (tek e-postada liste).</summary>
    public NotificationContent AdminBirthdayReminder(DateOnly birthday, IReadOnlyList<BirthdayCustomer> people) =>
        Email(NotificationType.AdminBirthdayReminder, EmailTemplateKey.AdminBirthdayReminder,
            new()
            {
                ["Tarih"] = birthday.ToString("dd.MM.yyyy dddd", Tr),
                ["Sayi"] = people.Count.ToString(Tr),
                ["Liste"] = string.Join("\n", people.Select(p => "• " + string.Join(" – ", new[]
                {
                    p.FullName,
                    p.AgeOn(birthday) is { } age ? $"{age} yaşına giriyor" : null,
                    p.Phone.Length > 0 ? FormatPhone(p.Phone) : null,
                    p.Email
                }.Where(s => !string.IsNullOrEmpty(s)))))
            },
            $"{Site}/yonetim/customers",
            footer: AdminFooter);

    /// <summary>Radyo istek parça: iletildiğinde yöneticiye kopya (<paramref name="failReason"/> boş) ya da iletilemedi uyarısı.</summary>
    public NotificationContent AdminSongRequest(MektupApp.Application.Abstractions.SongRequestMessage m, string radioPhone, string orderNo, Guid letterId,
        string? status, string? failReason = null)
    {
        var values = new Dictionary<string, string>
        {
            ["Radyo"] = m.ProgramName is null ? m.RadioName : $"{m.RadioName} – {m.ProgramName}", ["RadyoTelefon"] = radioPhone.Length > 0 ? FormatPhone(radioPhone) : "numara yok",
            ["Yayin"] = MektupApp.Domain.Common.TurkeyTime.FromUtc(m.AirAtUtc).ToString("dd.MM.yyyy dddd HH:mm", Tr),
            ["Sarki"] = m.SongText, ["Kimden"] = m.From, ["Kime"] = m.To, ["Mesaj"] = m.Message ?? "—", ["SiparisNo"] = orderNo
        };
        if (failReason is null) values["Durum"] = status ?? "";
        else values["Neden"] = failReason;
        return Email(NotificationType.AdminSongRequest,
            failReason is null ? EmailTemplateKey.AdminSongRequestForwarded : EmailTemplateKey.AdminSongRequestFailed,
            values, $"{Site}/yonetim/orders/details/{letterId}", footer: AdminFooter);
    }

    /// <summary>Yönetim panelinden "test bildirimi gönder" için.</summary>
    public NotificationContent Test() => Email(NotificationType.None, EmailTemplateKey.Test, [], Site,
        sms: $"{Brand} test SMS'i. Bu mesajı aldıysanız SMS ayarlarınız çalışıyor.")
        with { Push = Push(NotificationType.None, $"{Brand} test bildirimi",
            "Bu bildirimi aldıysanız anlık bildirim ayarlarınız çalışıyor.", "home") };

    /// <summary>Şifremi unuttum: sıfırlama bağlantısı (e-posta). SMS metni kullanılmaz.</summary>
    public NotificationContent PasswordResetEmail(string name, string resetUrl, TimeSpan lifetime) => Email(NotificationType.None, EmailTemplateKey.PasswordReset,
        new() { ["Ad"] = FirstName(name), ["Sure"] = Minutes(lifetime) },
        resetUrl);

    /// <summary>Şifremi unuttum: SMS doğrulama kodu.</summary>
    public string PasswordResetSms(string code, TimeSpan lifetime) =>
        $"{Brand} şifre sıfırlama kodunuz: {code}. {(int)lifetime.TotalMinutes} dakika geçerlidir. Bu kodu kimseyle paylaşmayın.";

    /// <summary>Üye hesabını sildi: son bilgilendirme (eski adrese, doğrudan gönderilir).</summary>
    public NotificationContent AccountDeleted(string name) => Email(NotificationType.None, EmailTemplateKey.AccountDeleted,
        new() { ["Ad"] = FirstName(name) },
        Site,
        footer: $"Bu e-posta {Brand} hesabınızın silinmesi nedeniyle gönderilmiştir.");

    /// <summary>Üyelik: e-postayı onaylamak için gönderilen kod.</summary>
    public NotificationContent RegistrationCode(string name, string code, TimeSpan lifetime, Guid registrationId) => Email(NotificationType.None, EmailTemplateKey.RegistrationCode,
        new() { ["Ad"] = FirstName(name), ["Kod"] = code, ["Sure"] = Minutes(lifetime) },
        $"{Site}/kayit/onay/{registrationId}",
        footer: $"Bu e-posta {Brand} üyelik onayı için gönderilmiştir.");

    /// <summary>Üyelik: onay kodu SMS ile gönderildiğinde (yönetimdeki ayar).</summary>
    public string RegistrationSms(string code, TimeSpan lifetime) =>
        $"{Brand} üyelik onay kodunuz: {code}. {(int)lifetime.TotalMinutes} dakika geçerlidir. Bu kodu kimseyle paylaşmayın.";

    /// <summary>E-posta değişikliği: yeni adrese gönderilen onay kodu.</summary>
    public NotificationContent EmailChangeCode(string name, string code, TimeSpan lifetime) => Email(NotificationType.None, EmailTemplateKey.EmailChangeCode,
        new() { ["Ad"] = FirstName(name), ["Kod"] = code, ["Sure"] = Minutes(lifetime) },
        $"{Site}/hesabim");

    /// <summary>Cep telefonu değişikliği: yeni numaraya gönderilen onay kodu.</summary>
    public string PhoneChangeSms(string code, TimeSpan lifetime) =>
        $"{Brand} telefon onay kodunuz: {code}. {(int)lifetime.TotalMinutes} dakika geçerlidir. Bu kodu kimseyle paylaşmayın.";

    /// <summary>Sıfırlama bağlantısının adresi (yapılandırılmış site adresiyle; isteğin Host başlığına güvenilmez).</summary>
    public string PasswordResetUrl(string token) => $"{Site}/sifre-sifirla?token={Uri.EscapeDataString(token)}";

    /// <summary>
    /// Yönetimdeki önizleme: verilen metni şablonun örnek değerleriyle, gerçek e-posta çerçevesinde oluşturur.
    /// </summary>
    public NotificationContent Preview(EmailTemplateKey key, EmailTemplateText text)
    {
        var definition = EmailTemplateCatalog.Get(key);
        var values = definition.Placeholders.ToDictionary(p => p.Name, p => p.Sample);
        return Compose(NotificationType.None, definition, text, values, Site, sms: "",
            footer: definition.Group == EmailTemplateCatalog.AdminGroup ? AdminFooter : null);
    }

    // ---------------- oluşturma ----------------

    private static PushContent Push(NotificationType type, string title, string body, string screen, Guid? letterId = null,
        string? trackingCode = null)
    {
        var data = new Dictionary<string, string> { ["type"] = type.ToString(), ["screen"] = screen };
        if (letterId is { } id) data["letterId"] = id.ToString();
        if (trackingCode is not null) data["trackingCode"] = trackingCode;
        return new PushContent(title, body, data);
    }

    private NotificationContent Email(NotificationType type, EmailTemplateKey key, Dictionary<string, string> values, string buttonUrl,
        string sms = "", string? footer = null)
    {
        var definition = EmailTemplateCatalog.Get(key);
        var text = overrides?.Find(key) ?? definition.Default;
        return Compose(type, definition, text, values, buttonUrl, sms, footer);
    }

    private NotificationContent Compose(NotificationType type, EmailTemplateDefinition definition, EmailTemplateText t,
        Dictionary<string, string> values, string buttonUrl, string sms, string? footer)
    {
        values["Marka"] = Brand;
        values["Site"] = Site;
        var highlighted = definition.Placeholders.Where(p => p.Highlight).Select(p => p.Name).ToHashSet();

        var subject = SingleLine(StripBold(FillPlain(t.Subject, values)));
        var heading = SingleLine(StripBold(FillPlain(t.Heading, values)));
        var button = SingleLine(StripBold(FillPlain(t.ButtonText, values)));
        var paragraphs = Paragraphs(t.Body);

        footer ??= $"Bu e-posta {Brand} hesabınızdaki işlemler hakkında bilgilendirme amacıyla gönderilmiştir.";
        var text = $"{heading}\n\n{string.Join("\n\n", paragraphs.Select(p => StripBold(FillPlain(p, values))))}\n\n{button}: {buttonUrl}\n\n— {Brand}";
        var bodyHtml = string.Concat(paragraphs.Select(p =>
            $"<p style=\"margin:0 0 14px 0;font-size:15px;line-height:1.6;font-family:Arial,Helvetica,sans-serif\">{ParagraphHtml(p, values, highlighted)}</p>"));
        var html = $"""
            <!doctype html>
            <html lang="tr"><body style="margin:0;padding:0;background:#F7F6F0;font-family:Georgia,'Times New Roman',serif;color:#232A3D">
              <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="background:#F7F6F0;padding:24px 12px">
                <tr><td align="center">
                  <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="max-width:560px;background:#ffffff;border:1px solid #E3DFD2;border-radius:12px;overflow:hidden">
                    <tr><td style="background:#26304E;padding:18px 24px;font-size:22px;font-weight:bold;color:#ffffff">
                      <span style="color:#E8A0AC">Bi</span>Mektubum
                    </td></tr>
                    <tr><td style="padding:28px 24px 8px 24px">
                      <h1 style="margin:0 0 16px 0;font-size:22px;color:#26304E">{Esc(heading)}</h1>
                      {bodyHtml}
                    </td></tr>
                    <tr><td style="padding:8px 24px 28px 24px">
                      <a href="{Esc(buttonUrl)}" style="display:inline-block;background:#8E2235;color:#ffffff;text-decoration:none;padding:12px 22px;border-radius:8px;font-family:Arial,Helvetica,sans-serif;font-weight:bold;font-size:15px">{Esc(button)}</a>
                    </td></tr>
                    <tr><td style="padding:14px 24px;background:#F7F6F0;font-size:12px;color:#686D7A;font-family:Arial,Helvetica,sans-serif">
                      {Esc(footer)} · <a href="{Esc(Site)}" style="color:#686D7A">{Esc(Site.Replace("https://", "").Replace("http://", ""))}</a>
                    </td></tr>
                  </table>
                </td></tr>
              </table>
            </body></html>
            """;
        return new NotificationContent(type, sms, subject, text, html);
    }

    /// <summary>Metindeki yer tutucular: {Ad} gibi (Türkçe karakter içermeyen adlar).</summary>
    [GeneratedRegex(@"\{([A-Za-z]+)\}")]
    public static partial Regex PlaceholderPattern();

    [GeneratedRegex(@"\*\*(.+?)\*\*", RegexOptions.Singleline)]
    private static partial Regex BoldPattern();

    [GeneratedRegex(@"\n[ \t]*\n\s*")]
    private static partial Regex ParagraphBreak();

    private static IReadOnlyList<string> Paragraphs(string body) =>
        ParagraphBreak().Split(body.Replace("\r\n", "\n").Trim()).Select(p => p.Trim()).Where(p => p.Length > 0).ToList();

    private static string FillPlain(string template, IReadOnlyDictionary<string, string> values) =>
        PlaceholderPattern().Replace(template, m => values.TryGetValue(m.Groups[1].Value, out var v) ? v : m.Value);

    /// <summary>Şablon metni kaçışlanır, **kalın** işlenir, sonra yer tutucular kaçışlanmış değerleriyle doldurulur.</summary>
    private static string ParagraphHtml(string paragraph, IReadOnlyDictionary<string, string> values, IReadOnlySet<string> highlighted)
    {
        var html = BoldPattern().Replace(Esc(paragraph), "<strong>$1</strong>");
        html = PlaceholderPattern().Replace(html, m =>
        {
            var name = m.Groups[1].Value;
            if (!values.TryGetValue(name, out var v)) return m.Value;
            return highlighted.Contains(name)
                ? $"<strong style=\"font-family:monospace;font-size:20px;letter-spacing:3px\">{Esc(v)}</strong>"
                : Esc(v);
        });
        return html.Replace("\n", "<br>");
    }

    private static string StripBold(string s) => BoldPattern().Replace(s, "$1");

    private static string SingleLine(string s) => Regex.Replace(s, @"\s+", " ").Trim();

    private static string Esc(string s) => WebUtility.HtmlEncode(s);

    private static string FirstName(string fullName) =>
        fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? fullName;

    private static string Minutes(TimeSpan lifetime) => ((int)lifetime.TotalMinutes).ToString(Tr);

    private static string Money(decimal amount) => amount.ToString("N2", Tr) + " ₺";

    /// <summary>SMS'te "₺" her cihazda görünmeyebilir.</summary>
    private static string SmsMoney(decimal amount) => amount.ToString("N2", Tr) + " TL";

    private static string FormatPhone(string phone) =>
        phone.Length == 10 ? $"0{phone[..3]} {phone[3..6]} {phone[6..8]} {phone[8..]}" : phone;

    /// <summary>Türkiye saatiyle şimdiki zaman (yönetici e-postalarında).</summary>
    private static string NowText() => MektupApp.Domain.Common.TurkeyTime.Now.ToString("dd.MM.yyyy HH:mm", Tr);
}
