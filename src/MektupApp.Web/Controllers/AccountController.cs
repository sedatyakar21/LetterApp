using System.Security.Claims;
using MektupApp.Application.Abstractions;
using MektupApp.Application.Customers;
using MektupApp.Domain.Common;
using MektupApp.Domain.Customers;
using MektupApp.Web.Infrastructure;
using MektupApp.Web.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace MektupApp.Web.Controllers;

public class AccountController(AccountService accounts, ContactChangeService contactChanges, RegistrationService registrations) : Controller
{
    [HttpGet("giris")]
    public IActionResult Login(string? returnUrl) => View(new LoginViewModel { ReturnUrl = returnUrl });

    [HttpPost("giris")]
    public async Task<IActionResult> Login(LoginViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid) return View(model);

        AuthenticatedCustomer? customer;
        try { customer = await accounts.AuthenticateAsync(model.Email, model.Password, ct); }
        catch (EmailNotConfirmedException ex)
        {
            // Kayıt formunu doldurmuş ama kodu girmemiş: yeni kod gönderilir, onay ekranına geçilir.
            try
            {
                var pending = await registrations.ResumeAsync(ex.CustomerId, ct);
                TempData["Success"] = ex.Message;
                return RedirectToAction(nameof(ConfirmEmail), new { id = pending.Id, returnUrl = Url.IsLocalUrl(model.ReturnUrl) ? model.ReturnUrl : null });
            }
            catch (Exception inner) when (inner is AppException or DomainException)
            {
                ModelState.AddModelError(string.Empty, "Üyeliğiniz henüz onaylanmadı. " + inner.Message);
                return View(model);
            }
        }
        catch (AppException ex)
        {
            ModelState.AddModelError(string.Empty, ex.Message);
            return View(model);
        }
        if (customer is null)
        {
            ModelState.AddModelError(string.Empty, "E-posta / telefon veya şifre hatalı.");
            return View(model);
        }

        await SignInAsync(customer);
        return Url.IsLocalUrl(model.ReturnUrl) ? Redirect(model.ReturnUrl) : RedirectToAction("Index", "Letters");
    }

    /// <param name="ref">Davet linkinden gelen referans no (/kayit?ref=MK...); "Arkadaş" seçili gelir.</param>
    [HttpGet("kayit")]
    public IActionResult Register([FromQuery(Name = "ref")] string? @ref) =>
        View(string.IsNullOrWhiteSpace(@ref)
            ? new RegisterViewModel()
            : new RegisterViewModel { Channel = AcquisitionChannel.Friend, ReferralCode = @ref.Trim() });

    /// <summary>Formu doğrular ve onay kodunu (ayara göre e-posta / SMS) gönderir; üyelik kod girilince oluşur.</summary>
    [HttpPost("kayit"), EnableRateLimiting(PasswordResetRateLimit.RegistrationPolicy)]
    public async Task<IActionResult> Register(RegisterViewModel model, CancellationToken ct)
    {
        // Onay kutuları [MustBeChecked] ile denetlenir.
        if (model.Channel is null)
            ModelState.AddModelError(nameof(model.Channel), "Lütfen bizi nereden duyduğunuzu seçin.");
        if (!ModelState.IsValid) return RegisterError(model);

        try
        {
            var pending = await registrations.StartAsync(
                new RegisterCommand(model.FullName, model.Email, model.Phone, model.Password,
                    model.Channel, model.Channel == AcquisitionChannel.Friend ? model.ReferralCode : null, model.BirthDate), ct);
            return RedirectToAction(nameof(ConfirmEmail), new { id = pending.Id });
        }
        catch (Exception ex) when (ex is DomainException or AppException)
        {
            ModelState.AddModelError(string.Empty, ex.Message);
            return RegisterError(model);
        }
    }

    /// <summary>
    /// Formu hatayla geri gösterir. Yazılan şifreler alanlarda kalır (yeniden yazmak gerekmesin); sayfa önbelleğe alınmaz.
    /// </summary>
    private ViewResult RegisterError(RegisterViewModel model)
    {
        Response.Headers.CacheControl = "no-store";
        return View(nameof(Register), model);
    }

    // ---------------- Üyelikte e-posta onayı ----------------

    [HttpGet("kayit/onay/{id:guid}")]
    public async Task<IActionResult> ConfirmEmail(Guid id, string? returnUrl, CancellationToken ct)
    {
        if (await registrations.GetAsync(id, ct) is not { } pending)
        {
            TempData["Error"] = "Kayıt bilgileriniz bulunamadı veya süresi doldu. Üyeliğiniz onaylandıysa giriş yapabilirsiniz.";
            return RedirectToAction(nameof(Register));
        }
        return View(new ConfirmEmailViewModel { Pending = pending, ReturnUrl = returnUrl });
    }

    [HttpPost("kayit/onay/{id:guid}"), EnableRateLimiting(PasswordResetRateLimit.RegistrationPolicy)]
    public async Task<IActionResult> ConfirmEmail(Guid id, string? code, string? returnUrl, CancellationToken ct)
    {
        try
        {
            var customer = await registrations.ConfirmAsync(id, code, ct);
            await HttpContext.SignOutAsync(GoogleSignIn.ExternalScheme); // Google ile başlanmış kayıt
            await SignInAsync(customer);
            TempData["Success"] = "Hoş geldiniz! Üyeliğiniz onaylandı, ilk mektubunuzu yazmaya başlayabilirsiniz.";
            return Url.IsLocalUrl(returnUrl) ? Redirect(returnUrl) : RedirectToAction("Write", "Letters");
        }
        catch (Exception ex) when (ex is DomainException or AppException)
        {
            TempData["Error"] = ex.Message;
            return RedirectToAction(nameof(ConfirmEmail), new { id, returnUrl });
        }
    }

    [HttpPost("kayit/onay/{id:guid}/tekrar"), EnableRateLimiting(PasswordResetRateLimit.RegistrationPolicy)]
    public async Task<IActionResult> ResendEmailCode(Guid id, string? returnUrl, bool byEmail, CancellationToken ct)
    {
        try
        {
            var renewed = await registrations.ResendAsync(id, byEmail, ct);
            id = renewed.Id;
            TempData["Success"] = $"Yeni onay kodu {(renewed.Method switch { PasswordResetMethod.Sms => "cep telefonunuza", PasswordResetMethod.WhatsApp => "WhatsApp'ınıza", _ => "e-postanıza" })} gönderildi. Önceki kod artık geçersiz.";
        }
        catch (Exception ex) when (ex is DomainException or AppException)
        {
            TempData["Error"] = ex.Message;
        }
        return RedirectToAction(nameof(ConfirmEmail), new { id, returnUrl });
    }

    [Authorize, HttpGet("hesabim")]
    public async Task<IActionResult> Profile(CancellationToken ct)
    {
        ViewData["PendingContact"] = await contactChanges.ListPendingAsync(CurrentUserId, ct);
        return View(await accounts.GetAccountAsync(CurrentUserId, ct) ?? throw new AppException("Üyelik bulunamadı."));
    }

    [Authorize, HttpPost("hesabim/dogum-tarihi")]
    public async Task<IActionResult> BirthDate(DateOnly? birthDate, CancellationToken ct)
    {
        if (birthDate is null) throw new AppException("Lütfen doğum tarihinizi seçin.");
        await accounts.SetBirthDateAsync(CurrentUserId, birthDate.Value, ct);
        TempData["Success"] = "Doğum tarihiniz kaydedildi. 🎂 Doğum günü kampanyalarından yararlanabilirsiniz.";
        return RedirectToAction(nameof(Profile));
    }

    // ---------------- E-posta / cep telefonu değişikliği (yeni adrese onay kodu) ----------------

    [Authorize, HttpPost("hesabim/eposta")]
    public Task<IActionResult> RequestEmailChange(string? email, string? currentPassword, CancellationToken ct) =>
        ContactStepAsync(ContactChangeKind.Email, async () =>
        {
            var p = await contactChanges.RequestEmailChangeAsync(CurrentUserId, email, currentPassword, ct);
            return $"Onay kodu {p.Destination} adresine gönderildi. Kodu aşağıya girin.";
        }, email);

    [Authorize, HttpPost("hesabim/telefon")]
    public Task<IActionResult> RequestPhoneChange(string? phone, string? currentPassword, CancellationToken ct) =>
        ContactStepAsync(ContactChangeKind.Phone, async () =>
        {
            var p = await contactChanges.RequestPhoneChangeAsync(CurrentUserId, phone, currentPassword, ct);
            return $"Onay kodu {p.Destination} numarasına SMS ile gönderildi. Kodu aşağıya girin.";
        }, phone);

    [Authorize, HttpPost("hesabim/iletisim/onayla")]
    public Task<IActionResult> ConfirmContactChange(ContactChangeKind kind, string? code, CancellationToken ct) =>
        ContactStepAsync(kind, async () =>
        {
            // E-posta değiştiyse oturum çerezi yeni adresle yenilenir (çıkış yapmaya gerek kalmaz).
            await SignInAsync(await contactChanges.ConfirmAsync(CurrentUserId, kind, code, ct));
            return kind == ContactChangeKind.Email ? "E-posta adresiniz güncellendi." : "Cep telefonunuz güncellendi.";
        }, openForm: false);

    [Authorize, HttpPost("hesabim/iletisim/vazgec")]
    public async Task<IActionResult> CancelContactChange(ContactChangeKind kind, CancellationToken ct)
    {
        await contactChanges.CancelAsync(CurrentUserId, kind, ct);
        return RedirectToAction(nameof(Profile));
    }

    /// <summary>Adımı çalıştırır; hata olursa ilgili form açık ve girilen değerle döner.</summary>
    private async Task<IActionResult> ContactStepAsync(ContactChangeKind kind, Func<Task<string>> step, string? enteredValue = null,
        bool openForm = true)
    {
        try
        {
            TempData["Success"] = await step();
        }
        catch (Exception ex) when (ex is AppException or DomainException)
        {
            TempData["Error"] = ex.Message;
            if (openForm)
            {
                TempData["ContactKind"] = kind.ToString();
                TempData["ContactValue"] = enteredValue;
            }
        }
        return RedirectToAction(nameof(Profile));
    }

    // ---------------- Şifre değiştirme ----------------

    /// <summary>
    /// Şifre değiştirir (Google ile açılmış hesapta ilk şifreyi belirler). Diğer cihaz / tarayıcılardaki oturumlar kapanır;
    /// bu tarayıcıdaki oturum yeni şifreyle yenilenir.
    /// </summary>
    [Authorize, HttpPost("hesabim/sifre"), EnableRateLimiting(PasswordResetRateLimit.Policy)]
    public async Task<IActionResult> ChangePassword(string? currentPassword, string? newPassword, string? newPasswordRepeat,
        CancellationToken ct)
    {
        try
        {
            var hadPassword = (await accounts.GetAccountAsync(CurrentUserId, ct))?.HasPassword ?? true;
            await SignInAsync(await accounts.ChangePasswordAsync(CurrentUserId, currentPassword, newPassword, newPasswordRepeat, ct));
            TempData["Success"] = hadPassword
                ? "Şifreniz değiştirildi. Diğer cihazlardaki oturumlarınız kapatıldı."
                : "Şifreniz oluşturuldu. Artık e-posta adresiniz ve şifrenizle de giriş yapabilirsiniz.";
        }
        catch (Exception ex) when (ex is AppException or DomainException)
        {
            // Hata: form açık gelir ve sayfa şifre bölümüne kayar (mesaj sayfanın üstünde de görünür).
            TempData["Error"] = ex.Message;
            TempData["PasswordOpen"] = true;
            return RedirectToAction(nameof(Profile), null, "sifre");
        }
        return RedirectToAction(nameof(Profile));
    }

    [Authorize, HttpPost("hesabim/google/kaldir")]
    public async Task<IActionResult> UnlinkGoogle(CancellationToken ct)
    {
        await accounts.UnlinkGoogleAsync(CurrentUserId, ct);
        TempData["Success"] = "Google hesabınızın bağlantısı kaldırıldı.";
        return RedirectToAction(nameof(Profile));
    }

    // ---------------- Hesabı silme ----------------

    [Authorize, HttpGet("hesabim/sil")]
    public async Task<IActionResult> DeleteAccount([FromServices] AccountDeletionService deletion, CancellationToken ct) =>
        View(await deletion.GetInfoAsync(CurrentUserId, ct));

    [Authorize, HttpPost("hesabim/sil"), ActionName("DeleteAccount"), EnableRateLimiting(PasswordResetRateLimit.Policy)]
    public async Task<IActionResult> DeleteAccountConfirmed([FromServices] AccountDeletionService deletion, string? password,
        string? confirmWord, CancellationToken ct)
    {
        try
        {
            await deletion.DeleteAsync(CurrentUserId, password, confirmWord, ct);
        }
        catch (Exception ex) when (ex is AppException or DomainException)
        {
            TempData["Error"] = ex.Message;
            return RedirectToAction(nameof(DeleteAccount));
        }
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        TempData["Success"] = "Hesabınız silindi. Dilediğiniz zaman yeniden üye olabilirsiniz.";
        return RedirectToAction("Index", "Home");
    }

    private Guid CurrentUserId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [Authorize, HttpPost("cikis")]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction("Index", "Home");
    }

    private Task SignInAsync(AuthenticatedCustomer customer) => HttpContext.SignInCustomerAsync(customer);
}
