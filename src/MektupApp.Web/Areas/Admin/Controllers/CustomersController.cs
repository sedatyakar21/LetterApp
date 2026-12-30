using MektupApp.Application.Abstractions;
using MektupApp.Application.Admin;
using MektupApp.Application.Customers;
using MektupApp.Application.Loyalty;
using MektupApp.Domain.Customers;
using MektupApp.Web.Areas.Admin.Models;
using Microsoft.AspNetCore.Mvc;

namespace MektupApp.Web.Areas.Admin.Controllers;

/// <summary>Müşteri yönetimi: listeleme, arama, engelleme ve yönetici yetkisi.</summary>
public class CustomersController(IAdminQueries queries, CustomerAdminService customers, LoyaltyService loyalty,
    MektupApp.Domain.Notifications.IPushDeviceRepository pushDevices) : AdminControllerBase
{
    /// <param name="tab">Sekme: Aktif, Onaylanmadı, Tümü, Engellenmiş, Silinmiş, Yöneticiler.</param>
    /// <param name="onaysiz">Eski bağlantılar (ör. günlük onaysız kayıt e-postası): "Üyelik onaylanmadı" sekmesi.</param>
    public async Task<IActionResult> Index(string? q, string? channel, Guid? referredBy, CustomerListTab? tab = null,
        bool onaysiz = false, int page = 1, CancellationToken ct = default)
    {
        // Sekme verilmezse "Aktif" açılır; "Tümü" sekmesi bağlantılarda açıkça tab=All ile gelir.
        var current = tab ?? (onaysiz ? CustomerListTab.Unconfirmed : CustomerListTab.Active);
        return View(new CustomersIndexViewModel
        {
            Result = await queries.SearchCustomersAsync(new CustomerSearchCriteria(q, channel, referredBy, page, Tab: current), ct),
            Tab = current,
            TabCounts = await queries.CountCustomersByTabAsync(ct),
            Query = q,
            Channel = channel,
            ReferredBy = referredBy,
            ReferredByName = referredBy is { } rid ? (await queries.GetCustomerAsync(rid, ct))?.FullName : null
        });
    }

    /// <summary>Yalnızca yönetimin gördüğü özel açıklama.</summary>
    [HttpPost]
    public async Task<IActionResult> Note(Guid id, string? note, CancellationToken ct)
    {
        await customers.SetNoteAsync(id, note, ct);
        return BackWith(string.IsNullOrWhiteSpace(note) ? "Açıklama silindi." : "Açıklama kaydedildi.", DetailsUrl(id) + "#aciklama");
    }

    /// <summary>Hesabı siler: kişisel bilgiler, mektup metinleri ve dosyalar silinir; sipariş / ödeme kayıtları kalır.</summary>
    [HttpPost]
    public async Task<IActionResult> Delete(Guid id, [FromServices] AccountDeletionService deletion, CancellationToken ct)
    {
        await deletion.DeleteByAdminAsync(id, CurrentUserId, ct);
        return BackWith("Hesap silindi; kişisel bilgiler kaldırıldı. Sipariş ve ödeme kayıtları saklanıyor.", DetailsUrl(id));
    }

    public async Task<IActionResult> Details(Guid id, int page = 1, CancellationToken ct = default)
    {
        var customer = await queries.GetCustomerAsync(id, ct) ?? throw new AppException("Müşteri bulunamadı.");
        var letters = await queries.SearchLettersAsync(new LetterSearchCriteria(CustomerId: id, Page: page, PageSize: 10), ct);
        var points = await loyalty.GetAccountAsync(id, ct);
        return View(new CustomerDetailsViewModel
        {
            Customer = customer, Letters = letters, Points = points, IsSelf = id == CurrentUserId,
            BirthDate = await customers.GetBirthDateAsync(id, ct),
            PushDeviceCount = (await pushDevices.ListByCustomerAsync(id, ct)).Count
        });
    }

    /// <summary>Ad soyad, e-posta (giriş adı) ve cep telefonu düzeltmesi; onay kodu istenmez.</summary>
    [HttpPost]
    public async Task<IActionResult> Contact(Guid id, string? fullName, string? email, string? phone, CancellationToken ct)
    {
        var changed = await customers.UpdateContactAsync(id, fullName, email, phone, ct);
        return BackWith(changed.Count == 0
            ? "Değişiklik yapılmadı."
            : $"Güncellendi: {string.Join(", ", changed)}." + (changed.Contains("e-posta") ? " Üye artık yeni e-postayla giriş yapar." : ""),
            DetailsUrl(id));
    }

    /// <summary>Üyeye yeni şifre belirler; eski şifre sorulmaz, üyenin açık oturumları kapanır.</summary>
    [HttpPost]
    public async Task<IActionResult> Password(Guid id, string? newPassword, string? confirmPassword, CancellationToken ct)
    {
        await customers.SetPasswordAsync(id, newPassword, confirmPassword, ct);
        return BackWith("Şifre değiştirildi. Üyenin açık oturumları kapandı; yeni şifreyle giriş yapabilir.", DetailsUrl(id));
    }

    [HttpPost]
    public async Task<IActionResult> BirthDate(Guid id, DateOnly? birthDate, CancellationToken ct)
    {
        await customers.SetBirthDateAsync(id, birthDate, ct);
        return BackWith(birthDate is null ? "Doğum tarihi silindi." : "Doğum tarihi güncellendi.", DetailsUrl(id));
    }

    /// <summary>Onay kodunu girmemiş üyeliği yönetici onaylar.</summary>
    [HttpPost]
    public async Task<IActionResult> ConfirmMembership(Guid id, CancellationToken ct)
    {
        await customers.ConfirmMembershipAsync(id, ct);
        return BackWith("Üyelik onaylandı; üye kayıt olurken belirlediği şifreyle giriş yapabilir.", DetailsUrl(id));
    }

    [HttpPost]
    public async Task<IActionResult> Block(Guid id, CancellationToken ct)
    {
        await customers.BlockAsync(id, CurrentUserId, ct);
        return BackWith("Hesap askıya alındı; kullanıcının açık oturumu sonlandırıldı.", DetailsUrl(id));
    }

    [HttpPost]
    public async Task<IActionResult> Unblock(Guid id, CancellationToken ct)
    {
        await customers.UnblockAsync(id, CurrentUserId, ct);
        return BackWith("Hesap yeniden etkinleştirildi.", DetailsUrl(id));
    }

    [HttpPost]
    public async Task<IActionResult> GrantAdmin(Guid id, CancellationToken ct)
    {
        await customers.GrantAdminAsync(id, CurrentUserId, ct);
        return BackWith("Yönetici yetkisi verildi. Kullanıcının yeniden giriş yapması gerekecek.", DetailsUrl(id));
    }

    [HttpPost]
    public async Task<IActionResult> RevokeAdmin(Guid id, CancellationToken ct)
    {
        await customers.RevokeAdminAsync(id, CurrentUserId, ct);
        return BackWith("Yönetici yetkisi kaldırıldı.", DetailsUrl(id));
    }

    private string DetailsUrl(Guid id) => Url.Action(nameof(Details), new { id })!;
}
