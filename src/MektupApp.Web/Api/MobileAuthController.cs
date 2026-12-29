using MektupApp.Application.Abstractions;
using MektupApp.Application.Customers;
using MektupApp.Domain.Customers;
using MektupApp.Web.Infrastructure;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace MektupApp.Web.Api;

/// <param name="Email">E-posta adresi ya da kayıtlı cep telefonu (alan adı eski uygulama sürümleri için korunuyor).</param>
public sealed record LoginRequest(string? Email, string? Password);

public sealed record RegisterRequest(
    string? FullName,
    string? Email,
    string? Phone,
    string? Password,
    /// <summary>"Bizi nereden duydunuz?" seçeneğinin kodu (config'teki acquisitionChannels[].value).</summary>
    string? Channel,
    string? ReferralCode,
    DateOnly? BirthDate,
    bool AcceptTerms,
    bool AcceptPrivacyNotice = false,
    bool AcceptPrivacyPolicy = false);

public sealed record ConfirmRegistrationRequest(Guid Id, string? Code);
/// <param name="ByEmail">WhatsApp / SMS kodu gelmediyse kod e-postaya gönderilir.</param>
public sealed record ResendRegistrationRequest(Guid Id, bool ByEmail = false);
/// <param name="Method">Kodun gönderildiği yer: "email", "sms" ya da "whatsapp".</param>
/// <param name="SentTo">E-posta adresi ya da maskelenmiş numara (ör. 0555 *** ** 67); kod ekranında gösterilir.</param>
/// <param name="Notice">Kod ekranında gösterilecek bilgi (ör. WhatsApp'a gönderilemeyen kodun e-postaya gönderildiği); yoksa null.</param>
public sealed record PendingRegistrationResponse(Guid Id, string Email, DateTime ExpiresAt, int CodeLength, string Method, string SentTo,
    string? Notice = null);

public sealed record RefreshRequest(string? RefreshToken);

/// <summary>Girişte e-posta onaylanmamışsa (409): yeni kod gönderildi, <c>registration.id</c> ile onaylanır.</summary>
public sealed record EmailNotConfirmedResponse(string Error, string Message, PendingRegistrationResponse Registration);

public sealed record PasswordResetOptionsResponse(bool EmailEnabled, bool SmsEnabled, int CodeLength, bool WhatsAppEnabled);
/// <param name="Email">Üyelikteki e-posta adresi ya da kayıtlı cep telefonu (alan adı eski sürümler için korunuyor).</param>
public sealed record PasswordResetRequestBody(string? Email, PasswordResetMethod? Method);
public sealed record PasswordResetConfirmBody(string? Email, string? Code, string? NewPassword);

/// <summary>
/// Giriş, kayıt ve oturum yenileme. Başarılı yanıt:
/// { tokenType: "Bearer", accessToken, expiresIn (sn), refreshToken }.
/// </summary>
[Route("api/mobile/auth")]
[AllowAnonymous]
public sealed class MobileAuthController(
    AccountService accounts,
    RegistrationService registrations,
    PasswordResetService resets,
    IOptionsMonitor<BearerTokenOptions> bearerOptions,
    TimeProvider time) : MobileApiController
{
    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Email) || string.IsNullOrEmpty(req.Password))
            throw new AppException("E-posta / telefon ve şifre zorunludur.");
        AuthenticatedCustomer? customer;
        try { customer = await accounts.AuthenticateAsync(req.Email, req.Password, ct); }
        catch (EmailNotConfirmedException ex)
        {
            // E-posta onaylanmamış: yeni kod gönderilir. 409 + { error: "email_not_confirmed", message, registration },
            // uygulama kod ekranını açıp register/confirm ile devam eder.
            var pending = await registrations.ResumeAsync(ex.CustomerId, ct);
            return Conflict(new EmailNotConfirmedResponse("email_not_confirmed", ex.Message, ToResponse(pending)));
        }
        return Issue(customer ?? throw new AppException("E-posta / telefon veya şifre hatalı."));
    }

    /// <summary>
    /// Formu doğrular ve onay kodu gönderir (yönetimdeki ayara göre e-postaya ya da SMS ile):
    /// { id, email, expiresAt, codeLength, method: "email" | "sms", sentTo }.
    /// Üyelik <c>register/confirm</c> ile kod girilince oluşur (yanıt: token'lar).
    /// </summary>
    [HttpPost("register"), EnableRateLimiting(PasswordResetRateLimit.RegistrationPolicy)]
    public async Task<IActionResult> Register(RegisterRequest req, CancellationToken ct)
    {
        // AcceptPrivacyNotice artık zorunlu değil (eski uygulama sürümleri göndermeye devam edebilir):
        // KVKK Aydınlatma Metni için uygulama kayıt düğmesinin üstünde RegistrationConsents.PrivacyNoticeText bilgisini gösterir.
        if (RegistrationConsents.Missing(req.AcceptTerms, req.AcceptPrivacyPolicy).FirstOrDefault() is { Message: { } missing })
            throw new AppException(missing);
        if (string.IsNullOrWhiteSpace(req.FullName)) throw new AppException("Ad soyad zorunludur.");
        if (string.IsNullOrWhiteSpace(req.Phone)) throw new AppException("Cep telefonu zorunludur.");
        if (string.IsNullOrWhiteSpace(req.Email)) throw new AppException("E-posta zorunludur.");

        return Ok(ToResponse(await registrations.StartAsync(new RegisterCommand(
            req.FullName.Trim(), req.Email.Trim(), req.Phone, req.Password ?? "", req.Channel,
            req.Channel == AcquisitionChannel.Friend ? req.ReferralCode : null, req.BirthDate), ct)));
    }

    /// <summary>Onay koduyla üyeliği tamamlar ve oturum açar.</summary>
    [HttpPost("register/confirm"), EnableRateLimiting(PasswordResetRateLimit.RegistrationPolicy)]
    public async Task<IActionResult> ConfirmRegistration(ConfirmRegistrationRequest req, CancellationToken ct) =>
        Issue(await registrations.ConfirmAsync(req.Id, req.Code, ct));

    /// <summary>Yeni kod gönderir; dönen yeni <c>id</c> kullanılmalıdır.</summary>
    [HttpPost("register/resend"), EnableRateLimiting(PasswordResetRateLimit.RegistrationPolicy)]
    public async Task<IActionResult> ResendRegistrationCode(ResendRegistrationRequest req, CancellationToken ct) =>
        Ok(ToResponse(await registrations.ResendAsync(req.Id, req.ByEmail, ct)));

    private static PendingRegistrationResponse ToResponse(PendingRegistrationDto p) =>
        new(p.Id, p.Email, p.ExpiresAt, RegistrationService.CodeLength,
            p.Method switch
            {
                MektupApp.Domain.Customers.PasswordResetMethod.Sms => "sms",
                MektupApp.Domain.Customers.PasswordResetMethod.WhatsApp => "whatsapp",
                _ => "email"
            }, p.SentTo,
            p.WhatsAppFailed ? "Onay kodu WhatsApp'tan gönderilemedi. Numaranız WhatsApp kullanmıyor olabilir; bu yüzden kodu e-posta adresinize gönderdik." : null);

    // ---------------- Şifremi unuttum ----------------

    /// <summary>Hangi sıfırlama yöntemleri açık: { emailEnabled, smsEnabled, whatsAppEnabled }.</summary>
    [HttpGet("password-reset/options")]
    public async Task<IActionResult> PasswordResetOptions(CancellationToken ct)
    {
        var o = await resets.GetOptionsAsync(ct);
        return Ok(new PasswordResetOptionsResponse(o.EmailEnabled, o.SmsEnabled, PasswordResetService.CodeLength, o.WhatsAppEnabled));
    }

    /// <summary>
    /// Bağlantı (e-posta) veya kod (SMS / WhatsApp) gönderir. Hesap e-posta adresi ya da cep telefonuyla bulunur;
    /// kayıtlı olmasa da aynı yanıt döner. E-posta bağlantısı sitede açılır (/sifre-sifirla);
    /// kod <c>password-reset/confirm</c> ile kullanılır.
    /// </summary>
    [HttpPost("password-reset/request"), EnableRateLimiting(PasswordResetRateLimit.Policy)]
    public async Task<IActionResult> PasswordResetRequest(PasswordResetRequestBody req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Email)) throw new AppException("E-posta veya cep telefonu zorunludur.");
        var method = req.Method ?? PasswordResetMethod.Email;
        await resets.RequestAsync(req.Email.Trim(), method, ct);
        return Ok(new { message = method switch
        {
            PasswordResetMethod.Sms => "Bu bilgilerle kayıtlı bir hesap varsa, kayıtlı cep telefonuna SMS ile doğrulama kodu gönderdik.",
            PasswordResetMethod.WhatsApp => "Bu bilgilerle kayıtlı bir hesap varsa, kayıtlı cep telefonuna WhatsApp'tan doğrulama kodu gönderdik.",
            _ => "Bu bilgilerle kayıtlı bir hesap varsa, şifre sıfırlama bağlantısını hesaptaki e-posta adresine gönderdik. Bağlantı 60 dakika geçerlidir."
        } });
    }

    /// <summary>SMS / WhatsApp kodu ile yeni şifre. Başarılıysa üyenin tüm açık oturumları kapanır; uygulama giriş ekranına döner.</summary>
    [HttpPost("password-reset/confirm"), EnableRateLimiting(PasswordResetRateLimit.Policy)]
    public async Task<IActionResult> PasswordResetConfirm(PasswordResetConfirmBody req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Email)) throw new AppException("E-posta veya cep telefonu zorunludur.");
        await resets.ResetWithCodeAsync(req.Email.Trim(), req.Code, req.NewPassword ?? "", ct);
        return Ok(new { message = "Şifreniz değiştirildi. Yeni şifrenizle giriş yapabilirsiniz." });
    }

    /// <summary>
    /// Süresi dolan erişim token'ını yeniler. Üye engellendiyse yenilenmez; ad / yetki değiştiyse yeni token güncel bilgiyi taşır.
    /// </summary>
    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh(RefreshRequest req, CancellationToken ct)
    {
        var ticket = string.IsNullOrEmpty(req.RefreshToken)
            ? null
            : bearerOptions.Get(MobileApi.Scheme).RefreshTokenProtector.Unprotect(req.RefreshToken);

        if (ticket?.Properties.ExpiresUtc is not { } expires || time.GetUtcNow() >= expires ||
            !Guid.TryParse(ticket.Principal.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var id) ||
            await accounts.GetAccessAsync(id, ct) is not { } access ||
            // Şifre, bu oturum açıldıktan sonra değiştiyse (ör. "şifremi unuttum") yenileme yapılmaz.
            !access.AllowsSessionFrom(ticket.Principal.SignedInAt() ?? ticket.Properties.IssuedUtc) ||
            await accounts.GetAuthenticatedAsync(id, ct) is not { } customer)
            return Unauthorized(new ApiError("Oturumunuz sona erdi. Lütfen tekrar giriş yapın."));

        return Issue(customer);
    }

    private SignInResult Issue(AuthenticatedCustomer customer) =>
        SignIn(CustomerSignIn.CreatePrincipal(customer, MobileApi.Scheme), MobileApi.Scheme);
}
