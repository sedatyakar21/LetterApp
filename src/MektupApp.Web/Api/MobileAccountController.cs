using MektupApp.Application.Abstractions;
using MektupApp.Application.Customers;
using MektupApp.Application.Loyalty;
using MektupApp.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace MektupApp.Web.Api;

public sealed record MeDto(
    string FullName, string Email, string Phone, DateOnly MemberSince, DateOnly? BirthDate,
    string ReferralCode, int ReferredCount, bool GoogleLinked, decimal PointsBalance, decimal PointValue, bool LoyaltyEnabled,
    bool HasPassword = true,
    IReadOnlyList<PendingContactApiDto>? PendingChanges = null);

/// <param name="Kind">Email / Phone.</param>
public sealed record PendingContactApiDto(string Kind, string Destination, DateTime ExpiresAt, int RemainingAttempts);

public sealed record BirthDateRequest(DateOnly? BirthDate);

/// <param name="CurrentPassword">Şifreli hesaplarda zorunlu (Google ile açılmış hesaplarda yok).</param>
public sealed record EmailChangeRequest(string? Email, string? CurrentPassword);

public sealed record PhoneChangeRequest(string? Phone, string? CurrentPassword);

public sealed record ContactCodeRequest(string? Code);

/// <param name="CurrentPassword">Şifreli hesaplarda zorunlu; Google ile açılmış (şifresiz) hesapta boş.</param>
public sealed record ChangePasswordRequest(string? CurrentPassword, string? NewPassword);

/// <param name="Password">Şifreli hesaplarda zorunlu.</param>
/// <param name="ConfirmWord">Şifresiz (Google) hesaplarda "SİL".</param>
public sealed record DeleteAccountRequest(string? Password, string? ConfirmWord);

public sealed record PointTransactionApiDto(string Type, string TypeLabel, decimal Points, Guid? LetterId, string Note, DateTime At);

public sealed record PointsDto(
    decimal Balance, decimal BalanceValue, decimal TotalEarned, decimal PointValue,
    bool IsEnabled, string? EarnRule, bool ReferralEnabled, string? ReferralRule,
    string ReferralCode, int ReferredCount, IReadOnlyList<PointTransactionApiDto> Transactions);

/// <summary>Hesabım ve MektupPuan.</summary>
[Route("api/mobile/me")]
public sealed class MobileAccountController(AccountService accounts, LoyaltyService loyalty, ContactChangeService contactChanges) : MobileApiController
{
    [HttpGet]
    public async Task<MeDto> Get(CancellationToken ct)
    {
        var a = await accounts.GetAccountAsync(CustomerId, ct) ?? throw new AppException("Üyelik bulunamadı.");
        var referral = await accounts.GetReferralInfoAsync(CustomerId, ct);
        var settings = await loyalty.GetSettingsAsync(ct);
        return new MeDto(a.FullName, a.Email, a.Phone, a.MemberSince, a.BirthDate, a.ReferralCode, referral?.ReferredCount ?? 0,
            a.GoogleLinked, await loyalty.GetBalanceAsync(CustomerId, ct), settings.PointValue, settings.IsEnabled, a.HasPassword,
            (await contactChanges.ListPendingAsync(CustomerId, ct)).Select(ToApi).ToList());
    }

    // ---------------- E-posta / cep telefonu değişikliği: yeni adrese onay kodu ----------------

    /// <summary>Yeni e-postaya onay kodu gönderir; değişiklik kod onaylanınca uygulanır.</summary>
    [HttpPost("email")]
    public async Task<PendingContactApiDto> RequestEmail(EmailChangeRequest req, CancellationToken ct) =>
        ToApi(await contactChanges.RequestEmailChangeAsync(CustomerId, req.Email, req.CurrentPassword, ct));

    /// <summary>Yeni cep telefonuna SMS ile onay kodu gönderir.</summary>
    [HttpPost("phone")]
    public async Task<PendingContactApiDto> RequestPhone(PhoneChangeRequest req, CancellationToken ct) =>
        ToApi(await contactChanges.RequestPhoneChangeAsync(CustomerId, req.Phone, req.CurrentPassword, ct));

    /// <summary>Onay kodunu doğrular ve değişikliği uygular. Giriş token'ı üye kimliğine bağlı olduğu için oturum sürer.</summary>
    [HttpPost("{kind}/confirm")]
    public async Task<MeDto> Confirm(string kind, ContactCodeRequest req, CancellationToken ct)
    {
        await contactChanges.ConfirmAsync(CustomerId, ParseKind(kind), req.Code, ct);
        return await Get(ct);
    }

    [HttpPost("{kind}/cancel")]
    public async Task<MeDto> Cancel(string kind, CancellationToken ct)
    {
        await contactChanges.CancelAsync(CustomerId, ParseKind(kind), ct);
        return await Get(ct);
    }

    private static Domain.Customers.ContactChangeKind ParseKind(string kind) => kind.ToLowerInvariant() switch
    {
        "email" => Domain.Customers.ContactChangeKind.Email,
        "phone" => Domain.Customers.ContactChangeKind.Phone,
        _ => throw new AppException("Geçersiz değişiklik türü.")
    };

    private static PendingContactApiDto ToApi(PendingContactChangeDto p) =>
        new(p.Kind.ToString(), p.Destination, p.ExpiresAt, p.RemainingAttempts);

    // ---------------- Şifre değiştirme ----------------

    /// <summary>
    /// Şifre değiştirir (Google ile açılmış hesapta CurrentPassword boş bırakılır, ilk şifre belirlenir). Diğer cihazlardaki
    /// oturumlar kapanır; bu cihaz için yeni token döner ({ tokenType, accessToken, expiresIn, refreshToken }).
    /// </summary>
    [HttpPost("password"), Microsoft.AspNetCore.RateLimiting.EnableRateLimiting(PasswordResetRateLimit.Policy)]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest req, CancellationToken ct)
    {
        var customer = await accounts.ChangePasswordAsync(CustomerId, req.CurrentPassword, req.NewPassword, null, ct);
        return SignIn(CustomerSignIn.CreatePrincipal(customer, MobileApi.Scheme), MobileApi.Scheme);
    }

    // ---------------- Hesabı silme ----------------

    /// <summary>Silmeden önce gösterilecek bilgi: şifre gerekir mi, engelleyen sipariş var mı.</summary>
    [HttpGet("deletion")]
    public async Task<AccountDeletionInfoDto> DeletionInfo([FromServices] AccountDeletionService deletion, CancellationToken ct) =>
        await deletion.GetInfoAsync(CustomerId, ct);

    /// <summary>Hesabı kalıcı olarak siler; oturum geçersizleşir.</summary>
    [HttpPost("delete"), Microsoft.AspNetCore.RateLimiting.EnableRateLimiting(PasswordResetRateLimit.Policy)]
    public async Task<IActionResult> Delete(DeleteAccountRequest req, [FromServices] AccountDeletionService deletion, CancellationToken ct)
    {
        await deletion.DeleteAsync(CustomerId, req.Password, req.ConfirmWord, ct);
        return NoContent();
    }

    /// <summary>Doğum tarihi bir kez girilir; sonra yalnızca yönetici değiştirebilir.</summary>
    [HttpPost("birth-date")]
    public async Task<IActionResult> BirthDate(BirthDateRequest req, CancellationToken ct)
    {
        if (req.BirthDate is null) throw new AppException("Lütfen doğum tarihinizi seçin.");
        await accounts.SetBirthDateAsync(CustomerId, req.BirthDate.Value, ct);
        return NoContent();
    }

    [HttpGet("points")]
    public async Task<PointsDto> Points(CancellationToken ct)
    {
        var account = await loyalty.GetAccountAsync(CustomerId, ct);
        var s = await loyalty.GetSettingsInfoAsync(ct);
        var referral = await accounts.GetReferralInfoAsync(CustomerId, ct);
        return new PointsDto(account.Balance, decimal.Round(account.Balance * s.PointValue, 2), account.TotalEarned, s.PointValue,
            s.IsEnabled, s.IsEnabled ? Rule(s.RewardType, s.Value, "Her mektubunuzda") : null,
            s.ReferralEnabled, s.ReferralEnabled ? Rule(s.ReferralRewardType, s.ReferralValue, "Davet ettiğiniz arkadaşlarınızın her mektubunda") : null,
            referral?.ReferralCode ?? "", referral?.ReferredCount ?? 0,
            account.Transactions.Select(t => new PointTransactionApiDto(t.Type.ToString(), t.Type.DisplayName(), t.Points, t.LetterId, t.Note, t.At)).ToList());
    }

    private static string Rule(Domain.Loyalty.RewardType type, decimal value, string prefix) =>
        type == Domain.Loyalty.RewardType.Percentage
            ? $"{prefix} ödenen tutar üzerinden %{value:0.##} oranında puan kazanırsınız."
            : $"{prefix} {value:0.##} puan kazanırsınız.";
}
