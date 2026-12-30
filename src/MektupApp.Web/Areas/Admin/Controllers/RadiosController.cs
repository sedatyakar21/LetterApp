using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using MektupApp.Application.Abstractions;
using MektupApp.Application.Radio;
using MektupApp.Domain.Common;
using MektupApp.Domain.Radio;
using Microsoft.AspNetCore.Mvc;

namespace MektupApp.Web.Areas.Admin.Controllers;

public sealed class RadioForm
{
    public Guid? Id { get; set; }

    [Required(ErrorMessage = "Radyo adı zorunludur."), StringLength(RadioStation.NameMax), Display(Name = "Radyo adı")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "WhatsApp numarası zorunludur."), StringLength(20), Display(Name = "WhatsApp numarası")]
    public string WhatsAppPhone { get; set; } = string.Empty;

    [Range(0, RadioStation.MaxLeadMinutes, ErrorMessage = "İletim süresi 0 ile 10080 dakika (7 gün) arasında olmalıdır."),
     Display(Name = "Yayından kaç dakika önce iletilsin")]
    public int ForwardLeadMinutes { get; set; } = 60;

    public List<RadioProgramForm> Programs { get; set; } = [];

    [Range(0, 9999, ErrorMessage = "Sıra 0 ile 9999 arasında olmalıdır."), Display(Name = "Sıra")]
    public int SortOrder { get; set; }

    [Display(Name = "Açık (müşteriler bu radyoyu seçebilir)")]
    public bool IsActive { get; set; } = true;

    public bool IsUsed { get; set; }

    /// <summary>Adı boş satırlar (eklenip doldurulmamış) atlanır; hatalı saat <see cref="DomainException"/> verir.</summary>
    public SaveRadioCommand ToCommand() => new(Name, WhatsAppPhone, ForwardLeadMinutes,
        Programs.Where(p => !string.IsNullOrWhiteSpace(p.Name)).Select(p => p.ToProgram()).ToList(), SortOrder, IsActive);

    public static RadioForm From(RadioDto r) => new()
    {
        Id = r.Id, Name = r.Name, WhatsAppPhone = "0" + r.WhatsAppPhone, ForwardLeadMinutes = r.ForwardLeadMinutes,
        SortOrder = r.SortOrder, IsActive = r.IsActive, IsUsed = r.IsUsed,
        Programs = r.Programs.Select(RadioProgramForm.From).ToList()
    };
}

public sealed class RadioProgramForm
{
    [StringLength(RadioProgram.NameMax)]
    public string? Name { get; set; }
    public bool AcceptsRequests { get; set; } = true;
    /// <summary>Gün gün saatler ("21:00, 23:30"); sıra <see cref="RadioService.WeekDays"/> (Pazartesi → Pazar).</summary>
    public string?[] Times { get; set; } = new string?[7];

    public RadioProgram ToProgram()
    {
        var slots = new List<RadioSlot>();
        for (var i = 0; i < RadioService.WeekDays.Count; i++)
        {
            try
            {
                slots.AddRange(RadioSlot.ParseTimes(i < Times.Length ? Times[i] : null).Select(t => new RadioSlot(RadioService.WeekDays[i], t)));
            }
            catch (DomainException ex)
            {
                throw new DomainException($"{Name?.Trim()}: {ex.Message}");
            }
        }
        return new RadioProgram(Name ?? "", AcceptsRequests, slots);
    }

    public static RadioProgramForm From(RadioProgram p) => new()
    {
        Name = p.Name, AcceptsRequests = p.AcceptsRequests,
        Times = RadioDto.Week(p).Select(w => w.Times.Count == 0 ? null : RadioSlot.FormatTimes(w.Times)).ToArray()
    };
}

public sealed record RadiosIndexViewModel(IReadOnlyList<RadioDto> Items, bool FeatureEnabled, decimal Price, bool WhatsAppReady);

/// <summary>
/// Radyo istek parça: radyolar, WhatsApp numaraları, haftalık yayın saatleri ve iletim süresi; özelliğin açılıp kapatılması.
/// Ücret Fiyatlar sayfasından ayarlanır.
/// </summary>
public class RadiosController(RadioService radios, MektupApp.Domain.Letters.IPricingSettingsRepository pricing, MektupApp.Domain.Letters.PriceList defaults,
    IWhatsAppSender whatsApp) : AdminControllerBase
{
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var prices = (await pricing.GetAsync(ct))?.Prices ?? defaults;
        return View(new RadiosIndexViewModel(await radios.ListAllAsync(ct), prices.SongRequestEnabled, prices.SongRequest,
            whatsApp.CanSendSongRequests));
    }

    [HttpPost]
    public async Task<IActionResult> Feature(bool enabled, CancellationToken ct)
    {
        var by = User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name ?? "yönetici";
        await radios.SetFeatureEnabledAsync(enabled, by, ct);
        TempData["Success"] = enabled
            ? "İstek parça açıldı: müşteriler mektup yazarken Ekstralar adımında radyo isteği ekleyebilir."
            : "İstek parça kapatıldı: yeni siparişlerde seçenek görünmez (ödenmiş siparişlerdeki istekler yine iletilir).";
        return RedirectToAction(nameof(Index));
    }

    public IActionResult Create() => View("Edit", new RadioForm { SortOrder = 10, Programs = [new RadioProgramForm()] });

    [HttpPost]
    public async Task<IActionResult> Create(RadioForm form, CancellationToken ct)
    {
        form.Id = null;
        if (!ModelState.IsValid) return View("Edit", form);
        try
        {
            await radios.CreateAsync(form.ToCommand(), ct);
            TempData["Success"] = $"\"{form.Name.Trim()}\" eklendi.";
            return RedirectToAction(nameof(Index));
        }
        catch (Exception ex) when (ex is DomainException or AppException)
        {
            ModelState.AddModelError(string.Empty, ex.Message);
            return View("Edit", form);
        }
    }

    public async Task<IActionResult> Edit(Guid id, CancellationToken ct) => View(RadioForm.From(await radios.GetAsync(id, ct)));

    [HttpPost]
    public async Task<IActionResult> Edit(Guid id, RadioForm form, CancellationToken ct)
    {
        form.Id = id;
        form.IsUsed = (await radios.GetAsync(id, ct)).IsUsed;
        if (!ModelState.IsValid) return View(form);
        try
        {
            await radios.UpdateAsync(id, form.ToCommand(), ct);
            TempData["Success"] = "Değişiklikler kaydedildi.";
            return RedirectToAction(nameof(Index));
        }
        catch (Exception ex) when (ex is DomainException or AppException)
        {
            ModelState.AddModelError(string.Empty, ex.Message);
            return View(form);
        }
    }

    [HttpPost]
    public async Task<IActionResult> Toggle(Guid id, bool active, CancellationToken ct)
    {
        try
        {
            await radios.SetActiveAsync(id, active, ct);
            TempData["Success"] = active ? "Radyo açıldı: müşteriler seçebilir." : "Radyo kapatıldı: müşterilere gösterilmez.";
        }
        catch (Exception ex) when (ex is DomainException or AppException)
        {
            TempData["Error"] = ex.Message;
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        try
        {
            await radios.DeleteAsync(id, ct);
            TempData["Success"] = "Radyo silindi.";
        }
        catch (AppException ex)
        {
            TempData["Error"] = ex.Message;
        }
        return RedirectToAction(nameof(Index));
    }
}
