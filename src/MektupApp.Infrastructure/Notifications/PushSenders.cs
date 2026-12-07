using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MektupApp.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MektupApp.Infrastructure.Notifications;

/// <summary>
/// Notifications:Push:Fcm. Firebase Console → Proje Ayarları → Hizmet Hesapları → "Yeni özel anahtar oluştur" ile
/// indirilen JSON. Repoya YAZILMAZ: ortam değişkeni (Notifications__Push__Fcm__ServiceAccountJson) veya sunucudaki
/// dosyanın yolu (Notifications__Push__Fcm__ServiceAccountPath) verilir. İkisi de boşsa simülasyon çalışır.
/// </summary>
public sealed class FcmOptions
{
    public const string Section = "Notifications:Push:Fcm";
    public string? ServiceAccountJson { get; set; }
    public string? ServiceAccountPath { get; set; }
    /// <summary>Android bildirim kanalı (uygulamadaki kanal kimliğiyle aynı olmalı).</summary>
    public string AndroidChannelId { get; set; } = "bimektubum";
    public int TimeoutSeconds { get; set; } = 15;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ServiceAccountJson) || !string.IsNullOrWhiteSpace(ServiceAccountPath);

    /// <summary>Hizmet hesabı JSON'u (satır içi değer öncelikli, yoksa dosyadan).</summary>
    internal string ReadServiceAccount() =>
        !string.IsNullOrWhiteSpace(ServiceAccountJson) ? ServiceAccountJson : File.ReadAllText(ServiceAccountPath!);
}

/// <summary>Firebase tanımlı değilken anlık bildirimi yalnızca log'a yazar (geliştirme / simülasyon).</summary>
internal sealed class LoggingPushSender(ILogger<LoggingPushSender> logger) : IPushSender
{
    public bool IsSimulation => true;
    public string ProviderName => "Simülasyon (log)";

    public Task<SendResult> SendAsync(string deviceToken, string title, string body, IReadOnlyDictionary<string, string> data,
        CancellationToken ct = default)
    {
        logger.LogInformation("Anlık bildirim (simülasyon) -> {Token}: {Title} – {Body} {Data}",
            FcmPushSender.ShortToken(deviceToken), title, body, JsonSerializer.Serialize(data));
        return Task.FromResult(SendResult.Ok("sim-" + Guid.NewGuid().ToString("N")[..12]));
    }
}

/// <summary>
/// Firebase Cloud Messaging HTTP v1 API. Erişim anahtarı, hizmet hesabının özel anahtarıyla imzalanan JWT ile
/// Google'dan alınır (OAuth 2.0 JWT bearer) ve süresi dolana kadar önbellekte tutulur; ek paket gerekmez.
/// </summary>
internal sealed class FcmPushSender : IPushSender
{
    private const string Scope = "https://www.googleapis.com/auth/firebase.messaging";
    private readonly HttpClient _http;
    private readonly FcmOptions _options;
    private readonly ILogger<FcmPushSender> _logger;
    private readonly Lazy<ServiceAccount> _account;
    private readonly SemaphoreSlim _tokenLock = new(1, 1);
    private string? _accessToken;
    private DateTime _accessTokenExpiresAt;

    public FcmPushSender(HttpClient http, IOptions<FcmOptions> options, ILogger<FcmPushSender> logger)
    {
        _http = http;
        _options = options.Value;
        _logger = logger;
        _account = new Lazy<ServiceAccount>(() => ServiceAccount.Parse(_options.ReadServiceAccount()));
    }

    public bool IsSimulation => false;
    public string ProviderName => "Firebase Cloud Messaging";

    public async Task<SendResult> SendAsync(string deviceToken, string title, string body, IReadOnlyDictionary<string, string> data,
        CancellationToken ct = default)
    {
        ServiceAccount account;
        string accessToken;
        try
        {
            account = _account.Value;
            accessToken = await GetAccessTokenAsync(account, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Hizmet hesabı hatalı / okunamıyor: yeniden denemek bir şey değiştirmez, yönetici ayarı düzeltmeli.
            _logger.LogError(ex, "Firebase hizmet hesabıyla erişim anahtarı alınamadı.");
            return SendResult.Fail("Firebase kimlik doğrulama hatası: " + ex.Message);
        }

        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"https://fcm.googleapis.com/v1/projects/{Uri.EscapeDataString(account.ProjectId)}/messages:send")
        {
            Content = JsonContent.Create(BuildMessage(deviceToken, title, body, data, _options.AndroidChannelId))
        };
        request.Headers.Authorization = new("Bearer", accessToken);
        using var response = await _http.SendAsync(request, ct);
        var text = await response.Content.ReadAsStringAsync(ct);
        if (response.IsSuccessStatusCode)
        {
            var name = JsonNode.Parse(text)?["name"]?.GetValue<string>();
            return SendResult.Ok(name is { Length: > 100 } ? name[^100..] : name);
        }
        if (response.StatusCode == HttpStatusCode.Unauthorized) _accessToken = null; // anahtar yenilensin
        return ParseError(response.StatusCode, text);
    }

    /// <summary>FCM v1 mesajı: bildirim (başlık / metin) + uygulamaya veri; Android'de yüksek öncelik ve kanal, iOS'ta ses.</summary>
    internal static JsonObject BuildMessage(string token, string title, string body, IReadOnlyDictionary<string, string> data, string channelId)
    {
        var dataNode = new JsonObject();
        foreach (var (k, v) in data) dataNode[k] = v;
        return new JsonObject
        {
            ["message"] = new JsonObject
            {
                ["token"] = token,
                ["notification"] = new JsonObject { ["title"] = title, ["body"] = body },
                ["data"] = dataNode,
                ["android"] = new JsonObject
                {
                    ["priority"] = "HIGH",
                    ["notification"] = new JsonObject { ["channel_id"] = channelId, ["sound"] = "default" }
                },
                ["apns"] = new JsonObject
                {
                    ["payload"] = new JsonObject { ["aps"] = new JsonObject { ["sound"] = "default" } }
                }
            }
        };
    }

    /// <summary>
    /// FCM hata yanıtı. Cihaz kimliği geçersizse (UNREGISTERED, 404, kimlikle ilgili INVALID_ARGUMENT) kalıcı hata:
    /// cihaz kaydı silinir. Kota / sunucu hataları (429, 5xx) yeniden denenir.
    /// </summary>
    internal static SendResult ParseError(HttpStatusCode status, string body)
    {
        string? errorCode = null, message = null, state = null;
        try
        {
            var error = JsonNode.Parse(body)?["error"];
            message = error?["message"]?.GetValue<string>();
            state = error?["status"]?.GetValue<string>();
            errorCode = error?["details"]?.AsArray()
                .Select(d => d?["errorCode"]?.GetValue<string>())
                .FirstOrDefault(c => c is not null);
        }
        catch (JsonException) { }
        catch (InvalidOperationException) { }

        var summary = $"FCM {(int)status} {errorCode ?? state}: {message ?? (body.Length > 120 ? body[..120] : body)}".Trim();
        var invalidToken = errorCode is "UNREGISTERED" or "SENDER_ID_MISMATCH"
                           || status == HttpStatusCode.NotFound
                           || (errorCode is "INVALID_ARGUMENT" || state == "INVALID_ARGUMENT")
                              && (message?.Contains("registration token", StringComparison.OrdinalIgnoreCase) ?? false);
        return SendResult.Fail(summary, permanent: invalidToken);
    }

    private async Task<string> GetAccessTokenAsync(ServiceAccount account, CancellationToken ct)
    {
        if (_accessToken is not null && DateTime.UtcNow < _accessTokenExpiresAt) return _accessToken;
        await _tokenLock.WaitAsync(ct);
        try
        {
            if (_accessToken is not null && DateTime.UtcNow < _accessTokenExpiresAt) return _accessToken;
            var assertion = account.CreateJwt(Scope, DateTimeOffset.UtcNow);
            using var response = await _http.PostAsync(account.TokenUri, new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "urn:ietf:params:oauth:grant-type:jwt-bearer",
                ["assertion"] = assertion
            }), ct);
            var text = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
                throw new InvalidOperationException($"Google OAuth {(int)response.StatusCode}: {(text.Length > 200 ? text[..200] : text)}");
            var json = JsonNode.Parse(text)!;
            _accessToken = json["access_token"]!.GetValue<string>();
            var expiresIn = json["expires_in"]?.GetValue<int>() ?? 3600;
            _accessTokenExpiresAt = DateTime.UtcNow.AddSeconds(Math.Max(60, expiresIn - 120));
            return _accessToken;
        }
        finally { _tokenLock.Release(); }
    }

    /// <summary>Log'larda cihaz kimliğinin tamamı yazılmaz.</summary>
    internal static string ShortToken(string token) => token.Length <= 16 ? token : $"{token[..8]}…{token[^6..]}";

    /// <summary>Hizmet hesabı JSON'undan gerekenler.</summary>
    internal sealed record ServiceAccount(string ProjectId, string ClientEmail, string PrivateKeyPem, string TokenUri)
    {
        public static ServiceAccount Parse(string json)
        {
            var node = JsonNode.Parse(json) ?? throw new InvalidOperationException("Hizmet hesabı JSON'u boş.");
            string Get(string key) => node[key]?.GetValue<string>() is { Length: > 0 } v
                ? v
                : throw new InvalidOperationException($"Hizmet hesabı JSON'unda '{key}' yok.");
            return new ServiceAccount(Get("project_id"), Get("client_email"), Get("private_key"),
                node["token_uri"]?.GetValue<string>() ?? "https://oauth2.googleapis.com/token");
        }

        /// <summary>RS256 imzalı, 1 saat geçerli JWT (Google OAuth "JWT bearer" isteği için).</summary>
        public string CreateJwt(string scope, DateTimeOffset now)
        {
            var header = Base64Url(JsonSerializer.SerializeToUtf8Bytes(new { alg = "RS256", typ = "JWT" }));
            var payload = Base64Url(JsonSerializer.SerializeToUtf8Bytes(new
            {
                iss = ClientEmail,
                scope,
                aud = TokenUri,
                iat = now.ToUnixTimeSeconds(),
                exp = now.AddHours(1).ToUnixTimeSeconds()
            }));
            using var rsa = RSA.Create();
            rsa.ImportFromPem(PrivateKeyPem);
            var signature = rsa.SignData(Encoding.ASCII.GetBytes($"{header}.{payload}"), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            return $"{header}.{payload}.{Base64Url(signature)}";
        }

        private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
