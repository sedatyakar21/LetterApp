using System.ComponentModel.DataAnnotations;
using MektupApp.Application.Abstractions;
using MektupApp.Application.Customers;
using MektupApp.Domain.Common;
using MektupApp.Domain.Customers;
using Microsoft.AspNetCore.Mvc;

namespace MektupApp.Web.Areas.Admin.Controllers;

public sealed class AcquisitionChannelForm
{
    public Guid? Id { get; set; }

    [Required(ErrorMessage = "Seçenek adı zorunludur."), StringLength(AcquisitionChannelOption.NameMax), Display(Name = "Seçenek adı")]
    public string Name { get; set; } = string.Empty;

    [Range(0, 9999, ErrorMessage = "Sıra 0 ile 9999 arasında olmalıdır."), Display(Name = "Sıra")]
    public int SortOrder { get; set; }

    [Display(Name = "Aktif (kayıt formunda görünür)")]
    public bool IsActive { get; set; } = true;

    public bool IsUsed { get; set; }
    public bool IsFriend { get; set; }

    public SaveAcquisitionChannelCommand ToCommand() => new(Name, SortOrder, IsActive);
}

public sealed record AcquisitionChannelsIndexViewModel(IReadOnlyList<AcquisitionChannelDto> Items, AcquisitionChannelForm NewOption);

/// <summary>
/// "Bizi nereden duydunuz?" seçenekleri: web ve mobil kayıt formundaki liste buradan gelir.
/// Üyelerin seçtiği seçenek silinemez, pasife alınır. "Arkadaş" referans no için gereklidir.
/// </summary>
public class AcquisitionChannelsController(AcquisitionChannelService channels) : AdminControllerBase
{
    public async Task<IActionResult> Index(CancellationToken ct) =>
        View(new AcquisitionChannelsIndexViewModel(await channels.ListAllAsync(ct), new AcquisitionChannelForm { SortOrder = await NextSortOrderAsync(ct) }));

    [HttpPost]
    public async Task<IActionResult> Create([Bind(Prefix = "NewOption")] AcquisitionChannelForm form, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            try
            {
                await channels.CreateAsync(form.ToCommand(), ct);
                TempData["Success"] = $"\"{form.Name.Trim()}\" seçeneği eklendi.";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex) when (ex is DomainException or AppException)
            {
                ModelState.AddModelError(string.Empty, ex.Message);
            }
        }
        return View(nameof(Index), new AcquisitionChannelsIndexViewModel(await channels.ListAllAsync(ct), form));
    }

    public async Task<IActionResult> Edit(Guid id, CancellationToken ct)
    {
        var o = await channels.GetAsync(id, ct);
        return View(new AcquisitionChannelForm
        {
            Id = o.Id, Name = o.Name, SortOrder = o.SortOrder, IsActive = o.IsActive, IsUsed = o.IsUsed, IsFriend = o.IsFriend
        });
    }

    [HttpPost]
    public async Task<IActionResult> Edit(Guid id, AcquisitionChannelForm form, CancellationToken ct)
    {
        var current = await channels.GetAsync(id, ct);
        form.Id = id;
        form.IsUsed = current.IsUsed;
        form.IsFriend = current.IsFriend;
        if (form.IsFriend) form.IsActive = true;
        if (!ModelState.IsValid) return View(form);
        try
        {
            await channels.UpdateAsync(id, form.ToCommand(), ct);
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
            await channels.SetActiveAsync(id, active, ct);
            TempData["Success"] = active ? "Seçenek aktif: kayıt formunda görünür." : "Seçenek pasife alındı: kayıt formunda görünmez.";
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
            await channels.DeleteAsync(id, ct);
            TempData["Success"] = "Seçenek silindi.";
        }
        catch (AppException ex)
        {
            TempData["Error"] = ex.Message;
        }
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Yeni seçenek varsayılan olarak listenin sonuna (en büyük sıra + 10).</summary>
    private async Task<int> NextSortOrderAsync(CancellationToken ct)
    {
        var items = await channels.ListAllAsync(ct);
        return items.Count == 0 ? 10 : Math.Min(9999, items.Max(i => i.SortOrder) + 10);
    }
}
