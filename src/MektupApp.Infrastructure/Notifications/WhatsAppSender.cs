using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MektupApp.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MektupApp.Infrastructure.Notifications;

/// <summary>
/// Notifications:WhatsApp (Meta WhatsApp Cloud API). Erişim anahtarı user-secrets / ortam değişkeninden verilir
/// (Notifications__WhatsApp__AccessToken). Şablon, Meta'da "Authentication" kategorisinde "Kodu kopyala" düğmeli olarak
/// oluşturulup onaylanmış olmalıdır.
/// </summary>
public sealed class WhatsAppOptions
{
    public const string Section = "Notifications:WhatsApp";
    /// <summary>Sistem kullanıcısı erişim anahtarı (Bearer).</summary>
    public string? AccessToken { get; set; }
    /// <summary>WhatsApp Manager'daki gönderen numaranın "Phone number ID" değeri (numaranın kendisi değil).</summary>
    public string? PhoneNumberId { get; set; }
    /// <summary>Onaylı doğrulama şablonunun adı.</summary>
    public string? TemplateName { get; set; }
    /// <summary>
    /// Radyo istek parça şablonu ("Utility" kategorisi; boşsa istekler yalnızca yöneticilere e-postayla gider).
    /// Gövdede sırasıyla 5 değişken: {{1}} şarkı, {{2}} kimden, {{3}} kime, {{4}} mesaj, {{5}} yayın saati.
    /// </summary>
    public string? SongRequestTemplateName { get; set; }
    /// <summary>
    /// Müşteriye "mektup teslim edildi" şablonu ("Utility"; boşsa teslim bildirimi SMS ile gider). Gövdede {{1}} ad,
    /// {{2}} alıcı; dinamik web sitesi düğmesinin adresi https://bimektubum.com/mektup/{{1}} ({{1}}: "mektup-no/yorum").
    /// </summary>
    public string? LetterDeliveredTemplateName { get; set; }

    /// <summary>Mantıksal şablon adı (bildirim türü) → Meta'daki onaylı şablon adı.</summary>
    public string? CustomerTemplateName(string template) => template switch
    {
        "LetterDelivered" => LetterDeliveredTemplateName,
        _ => null
    };

    public string Language { get; set; } = "tr";
    public string ApiVersion { get; set; } = "v23.0";
    public string BaseUrl { get; set; } = "https://graph.facebook.com";
    public int TimeoutSeconds { get; set; } = 15;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(AccessToken) && !string.IsNullOrWhiteSpace(PhoneNumberId)
        && !string.IsNullOrWhiteSpace(TemplateName);
}

/// <summary>Meta bilgileri tanımlı değilken kodu yalnızca log'a yazar (geliştirme / simülasyon).</summary>
internal sealed class LoggingWhatsAppSender(ILogger<LoggingWhatsAppSender> logger) : IWhatsAppSender
{
    public bool IsSimulation => true;
    public string ProviderName => "Simülasyon (log)";

    public Task<SendResult> SendCodeAsync(string phoneNumber, string code, CancellationToken ct = default)
    {
        logger.LogInformation("WhatsApp (simülasyon) -> {Phone}: doğrulama kodu {Code}", phoneNumber, code);
        return Task.FromResult(SendResult.Ok("sim-" + Guid.NewGuid().ToString("N")[..12]));
    }
}

/// <summary>
/// Meta WhatsApp Cloud API: POST /{sürüm}/{PhoneNumberId}/messages ile doğrulama şablonu gönderir.
/// Kod hem gövde parametresine hem de "Kodu kopyala" düğmesinin (url, index 0) parametresine yazılır.
/// Başarılı yanıt yalnızca isteğin kabul edildiğini gösterir; teslim durumu webhook ile gelir (kullanılmıyor).
/// </summary>
internal sealed class CloudApiWhatsAppSender(HttpClient http, IOptions<WhatsAppOptions> options, ILogger<CloudApiWhatsAppSender> logger)
    : IWhatsAppSender
{
    public bool IsSimulation => false;
    public string ProviderName => "Meta WhatsApp Cloud API";

    // Tekrar denemenin anlamı olmayan hatalar (hesap / şablon / alıcı kaynaklı).
    private static readonly Dictionary<int, string> PermanentErrors = new()
    {
        [0] = "Meta erişim anahtarı geçersiz veya süresi dolmuş.",
        [190] = "Meta erişim anahtarının süresi dolmuş.",
        [10] = "Uygulamanın bu işlem için izni yok.",
        [100] = "İstek parametreleri hatalı (Phone number ID / şablon bilgileri).",
        [131026] = "Mesaj teslim edilemedi: numara WhatsApp kullanmıyor olabilir.",
        [131030] = "Alıcı numarası izin verilenler listesinde değil (test numarası).",
        [130403] = "Alıcı işletmeyi engellemiş.",
        [132000] = "Şablon parametre sayısı uyuşmuyor.",
        [132001] = "Şablon bu dilde yok veya henüz onaylanmadı.",
        [132012] = "Şablon parametre biçimi uyuşmuyor.",
        [133010] = "Gönderen numara Cloud API'ye kayıtlı değil."
    };

    public async Task<SendResult> SendCodeAsync(string phoneNumber, string code, CancellationToken ct = default)
    {
        var o = options.Value;
        var url = $"{o.BaseUrl.TrimEnd('/')}/{o.ApiVersion}/{Uri.EscapeDataString(o.PhoneNumberId!)}/messages";
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(BuildRequest(o, phoneNumber, code), Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", o.AccessToken);
        using var response = await http.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        var result = ParseResponse((int)response.StatusCode, body);
        if (!result.Success) logger.LogWarning("WhatsApp doğrulama kodu reddedildi: {Error}", result.Error);
        return result;
    }

    public bool CanSendSongRequests => !string.IsNullOrWhiteSpace(options.Value.SongRequestTemplateName);

    public async Task<SendResult> SendSongRequestAsync(string phoneNumber, SongRequestMessage message, CancellationToken ct = default)
    {
        var o = options.Value;
        if (string.IsNullOrWhiteSpace(o.SongRequestTemplateName))
            return SendResult.Fail("WhatsApp istek parça şablonu tanımlı değil.", permanent: true);
        var url = $"{o.BaseUrl.TrimEnd('/')}/{o.ApiVersion}/{Uri.EscapeDataString(o.PhoneNumberId!)}/messages";
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(BuildSongRequest(o, phoneNumber, message), Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", o.AccessToken);
        using var response = await http.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        var result = ParseResponse((int)response.StatusCode, body);
        if (!result.Success) logger.LogWarning("WhatsApp istek parça reddedildi: {Error}", result.Error);
        return result;
    }

    public bool CanSendTemplate(string template) => !string.IsNullOrWhiteSpace(options.Value.CustomerTemplateName(template));

    public async Task<SendResult> SendTemplateAsync(string phoneNumber, string template, IReadOnlyList<string> bodyParams, string? buttonParam,
        CancellationToken ct = default)
    {
        var o = options.Value;
        var name = o.CustomerTemplateName(template);
        if (string.IsNullOrWhiteSpace(name))
            return SendResult.Fail($"WhatsApp \"{template}\" şablonu tanımlı değil.", permanent: true);
        var url = $"{o.BaseUrl.TrimEnd('/')}/{o.ApiVersion}/{Uri.EscapeDataString(o.PhoneNumberId!)}/messages";
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(BuildTemplate(o, name, phoneNumber, bodyParams, buttonParam), Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", o.AccessToken);
        using var response = await http.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        var result = ParseResponse((int)response.StatusCode, body);
        if (!result.Success) logger.LogWarning("WhatsApp bildirimi ({Template}) reddedildi: {Error}", template, result.Error);
        return result;
    }

    internal static string BuildTemplate(WhatsAppOptions o, string templateName, string phoneNumber, IReadOnlyList<string> bodyParams,
        string? buttonParam)
    {
        static JsonObject Text(string value) => new() { ["type"] = "text", ["text"] = TemplateParam(value) };
        var components = new JsonArray
        {
            new JsonObject { ["type"] = "body", ["parameters"] = new JsonArray(bodyParams.Select(p => (JsonNode)Text(p)).ToArray()) }
        };
        if (!string.IsNullOrWhiteSpace(buttonParam))
            components.Add(new JsonObject
            {
                ["type"] = "button", ["sub_type"] = "url", ["index"] = "0",
                ["parameters"] = new JsonArray { new JsonObject { ["type"] = "text", ["text"] = buttonParam } }
            });
        var body = new JsonObject
        {
            ["messaging_product"] = "whatsapp",
            ["recipient_type"] = "individual",
            ["to"] = ToInternational(phoneNumber),
            ["type"] = "template",
            ["template"] = new JsonObject
            {
                ["name"] = templateName,
                ["language"] = new JsonObject { ["code"] = o.Language },
                ["components"] = components
            }
        };
        return body.ToJsonString();
    }

    internal static string BuildSongRequest(WhatsAppOptions o, string phoneNumber, SongRequestMessage m)
    {
        static JsonObject Text(string value) => new() { ["type"] = "text", ["text"] = TemplateParam(value) };
        var air = MektupApp.Domain.Common.TurkeyTime.FromUtc(m.AirAtUtc)
            .ToString("dd.MM.yyyy dddd HH:mm", System.Globalization.CultureInfo.GetCultureInfo("tr-TR"));
        // Yayın parametresinde program adı da yazılır: "01.01.2027 Cuma 14:30 – Gece Kuşu".
        if (m.ProgramName is not null) air += " – " + m.ProgramName;
        var body = new JsonObject
        {
            ["messaging_product"] = "whatsapp",
            ["recipient_type"] = "individual",
            ["to"] = ToInternational(phoneNumber),
            ["type"] = "template",
            ["template"] = new JsonObject
            {
                ["name"] = o.SongRequestTemplateName,
                ["language"] = new JsonObject { ["code"] = o.Language },
                ["components"] = new JsonArray
                {
                    new JsonObject
                    {
                        ["type"] = "body",
                        ["parameters"] = new JsonArray { Text(m.SongText), Text(m.From), Text(m.To), Text(m.Message ?? "—"), Text(air) }
                    }
                }
            }
        };
        return body.ToJsonString();
    }

    /// <summary>Şablon değişkeni satır sonu, sekme ve 4'ten fazla art arda boşluk içeremez (Meta kuralı); boş olamaz.</summary>
    internal static string TemplateParam(string value)
    {
        var s = string.Join(' ', (value ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return s.Length == 0 ? "—" : s;
    }

    /// <summary>5551234567 → +905551234567</summary>
    internal static string ToInternational(string phoneNumber) =>
        phoneNumber.Length == 10 ? "+90" + phoneNumber : "+" + phoneNumber.TrimStart('+');

    internal static string BuildRequest(WhatsAppOptions o, string phoneNumber, string code)
    {
        static JsonObject Text(string value) => new() { ["type"] = "text", ["text"] = value };
        var body = new JsonObject
        {
            ["messaging_product"] = "whatsapp",
            ["recipient_type"] = "individual",
            ["to"] = ToInternational(phoneNumber),
            ["type"] = "template",
            ["template"] = new JsonObject
            {
                ["name"] = o.TemplateName,
                ["language"] = new JsonObject { ["code"] = o.Language },
                ["components"] = new JsonArray
                {
                    new JsonObject { ["type"] = "body", ["parameters"] = new JsonArray { Text(code) } },
                    new JsonObject
                    {
                        ["type"] = "button", ["sub_type"] = "url", ["index"] = "0",
                        ["parameters"] = new JsonArray { Text(code) }
                    }
                }
            }
        };
        return body.ToJsonString();
    }

    internal static SendResult ParseResponse(int status, string body)
    {
        JsonNode? json = null;
        try { json = JsonNode.Parse(body); } catch (JsonException) { }

        if (status is >= 200 and < 300 && json?["messages"]?[0]?["id"]?.GetValue<string>() is { } id)
            return SendResult.Ok(id);

        var error = json?["error"];
        var code = error?["code"]?.GetValue<int>();
        var details = error?["error_data"]?["details"]?.GetValue<string>() ?? error?["message"]?.GetValue<string>();
        if (code is { } c && PermanentErrors.TryGetValue(c, out var message))
            return SendResult.Fail($"WhatsApp {c}: {message}", permanent: true);
        if (code is { } other)
            return SendResult.Fail($"WhatsApp {other}: {Shorten(details)}");
        return SendResult.Fail($"WhatsApp HTTP {status}: {Shorten(body)}");
    }

    private static string Shorten(string? s) => s is null ? "" : s.Length > 120 ? s[..120] : s;
}
