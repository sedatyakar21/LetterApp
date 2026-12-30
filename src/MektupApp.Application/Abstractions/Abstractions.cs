using MektupApp.Domain.Common;
using MektupApp.Domain.Letters;

namespace MektupApp.Application.Abstractions;

/// <summary>Bir use case içindeki tüm değişiklikleri tek işlemde kaydeder.</summary>
public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}

public interface IDomainEventHandler<in TEvent> where TEvent : IDomainEvent
{
    Task HandleAsync(TEvent domainEvent, CancellationToken ct);
}

/// <param name="Permanent">Tekrar denemenin anlamı olmayan hata (geçersiz numara / adres, hatalı hesap bilgisi).</param>
public sealed record SendResult(bool Success, string? MessageId = null, string? Error = null, bool Permanent = false)
{
    public static SendResult Ok(string? messageId = null) => new(true, messageId);
    public static SendResult Fail(string error, bool permanent = false) => new(false, null, error, permanent);
}

public interface ISmsSender
{
    /// <summary>Gerçek sağlayıcı tanımlı değilse mesaj yalnızca log'a yazılır.</summary>
    bool IsSimulation { get; }
    string ProviderName { get; }
    /// <param name="phoneNumber">5XXXXXXXXX biçiminde cep telefonu.</param>
    Task<SendResult> SendAsync(string phoneNumber, string message, CancellationToken ct = default);
}

/// <summary>WhatsApp ile doğrulama kodu (Meta WhatsApp Cloud API, onaylı "authentication" şablonu).</summary>
public interface IWhatsAppSender
{
    /// <summary>Meta bilgileri tanımlı değilse kod yalnızca log'a yazılır.</summary>
    bool IsSimulation { get; }
    string ProviderName { get; }
    /// <param name="phoneNumber">5XXXXXXXXX biçiminde cep telefonu.</param>
    Task<SendResult> SendCodeAsync(string phoneNumber, string code, CancellationToken ct = default);

    /// <summary>
    /// Radyo istek parçası gönderilebilir mi: Meta bilgileri ve onaylı istek parça şablonu (utility) tanımlı.
    /// Değilse istekler yalnızca yöneticilere e-postayla iletilir.
    /// </summary>
    bool CanSendSongRequests => false;

    /// <param name="phoneNumber">Radyonun WhatsApp numarası (5XXXXXXXXX).</param>
    Task<SendResult> SendSongRequestAsync(string phoneNumber, SongRequestMessage message, CancellationToken ct = default) =>
        Task.FromResult(SendResult.Fail("WhatsApp istek parça şablonu tanımlı değil.", permanent: true));

    /// <summary>Müşteri bildirimi şablonu (ör. "LetterDelivered") için Meta'da onaylı şablon adı tanımlı mı.</summary>
    bool CanSendTemplate(string template) => false;

    /// <summary>Müşteriye onaylı şablonla bildirim (gövde değişkenleri sırayla; düğme adresi değişkeni isteğe bağlı).</summary>
    Task<SendResult> SendTemplateAsync(string phoneNumber, string template, IReadOnlyList<string> bodyParams, string? buttonParam,
        CancellationToken ct = default) =>
        Task.FromResult(SendResult.Fail($"WhatsApp \"{template}\" şablonu tanımlı değil.", permanent: true));
}

/// <summary>Radyoya iletilen istek parça: şarkı, kimden / kime, ithaf mesajı ve yayın saati.</summary>
public sealed record SongRequestMessage(string RadioName, string SongText, string From, string To, string? Message, DateTime AirAtUtc,
    string? ProgramName = null);

public interface IEmailSender
{
    bool IsSimulation { get; }
    string ProviderName { get; }
    Task<SendResult> SendAsync(string to, string subject, string textBody, string htmlBody, CancellationToken ct = default);
}

/// <summary>Mobil uygulamaya anlık bildirim (Firebase Cloud Messaging).</summary>
public interface IPushSender
{
    /// <summary>Firebase hizmet hesabı tanımlı değilse bildirim yalnızca log'a yazılır.</summary>
    bool IsSimulation { get; }
    string ProviderName { get; }
    /// <param name="deviceToken">Cihazın Firebase kimliği.</param>
    /// <param name="data">Uygulamaya giden ek veri (ör. dokununca açılacak ekran).</param>
    /// <returns>Kalıcı hata (<see cref="SendResult.Permanent"/>): cihaz kimliği artık geçersiz (uygulama silinmiş
    /// ya da kimlik yenilenmiş); cihaz kaydı silinir.</returns>
    Task<SendResult> SendAsync(string deviceToken, string title, string body, IReadOnlyDictionary<string, string> data,
        CancellationToken ct = default);
}

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string hash, string password);
}

public interface IFileStorage
{
    Task<string> SaveAsync(Stream content, string extension, CancellationToken ct = default);
    Task<Stream?> OpenAsync(string key, CancellationToken ct = default);
    Task DeleteAsync(string key, CancellationToken ct = default);
}

/// <summary>Uygulama katmanında oluşan, kullanıcıya gösterilebilir hata (ör. kayıt bulunamadı).</summary>
public class AppException(string message) : Exception(message);
