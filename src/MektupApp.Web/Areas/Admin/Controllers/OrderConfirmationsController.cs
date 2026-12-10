using System.ComponentModel.DataAnnotations;
using MektupApp.Application.Abstractions;
using MektupApp.Application.Letters;
using MektupApp.Domain.Common;
using MektupApp.Domain.Letters;
using Microsoft.AspNetCore.Mvc;

namespace MektupApp.Web.Areas.Admin.Controllers;

public sealed class OrderConfirmationForm
{
    public Guid? Id { get; set; }

    [Required(ErrorMessage = "Onay metni zorunludur."), StringLength(OrderConfirmation.TextMax), Display(Name = "Onay metni")]
    public string Text { get; set; } = string.Empty;

    /// <summary>Boş: tüm siparişlerde sorulur.</summary>
    [Display(Name = "Kimlere sorulsun")]
    public RecipientType? Audience { get; set; }

    [Range(0, 9999, ErrorMessage = "Sıra 0 ile 9999 arasında olmalıdır."), Display(Name = "Sıra")]
    public int SortOrder { get; set; }

    [Display(Name = "Aktif (müşterilere sorulur)")]
    public bool IsActive { get; set; } = true;

    public SaveOrderConfirmationCommand ToCommand() => new(Text, Audience, SortOrder, IsActive);
}

public sealed record OrderConfirmationsIndexViewModel(IReadOnlyList<OrderConfirmationDto> Items, OrderConfirmationForm NewItem);

/// <summary>
/// Sipariş onayları: müşteri "Kontrol" adımından ödemeye geçerken işaretlemesi gereken maddeler. Ortak maddeler her
/// siparişte, alıcı türüne özel olanlar (Asker / Cezaevi ...) yalnızca o türde sorulur. Onaylanan metinler siparişte saklanır.
/// </summary>
public class OrderConfirmationsController(OrderConfirmationService confirmations) : AdminControllerBase
{
    public async Task<IActionResult> Index(CancellationToken ct) =>
        View(new OrderConfirmationsIndexViewModel(await confirmations.ListAllAsync(ct), new OrderConfirmationForm()));

    [HttpPost]
    public async Task<IActionResult> Create([Bind(Prefix = "NewItem")] OrderConfirmationForm form, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            try
            {
                await confirmations.CreateAsync(form.ToCommand(), ct);
                TempData["Success"] = "Onay maddesi eklendi.";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex) when (ex is DomainException or AppException)
            {
                ModelState.AddModelError(string.Empty, ex.Message);
            }
        }
        return View(nameof(Index), new OrderConfirmationsIndexViewModel(await confirmations.ListAllAsync(ct), form));
    }

    public async Task<IActionResult> Edit(Guid id, CancellationToken ct)
    {
        var c = await confirmations.GetAsync(id, ct);
        return View(new OrderConfirmationForm { Id = c.Id, Text = c.Text, Audience = c.Audience, SortOrder = c.SortOrder, IsActive = c.IsActive });
    }

    [HttpPost]
    public async Task<IActionResult> Edit(Guid id, OrderConfirmationForm form, CancellationToken ct)
    {
        form.Id = id;
        if (!ModelState.IsValid) return View(form);
        try
        {
            await confirmations.UpdateAsync(id, form.ToCommand(), ct);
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
        await confirmations.SetActiveAsync(id, active, ct);
        return BackWith(active ? "Madde aktif: müşterilere sorulur." : "Madde pasife alındı: müşterilere sorulmaz.", Url.Action(nameof(Index))!);
    }

    [HttpPost]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        try
        {
            await confirmations.DeleteAsync(id, ct);
            TempData["Success"] = "Onay maddesi silindi.";
        }
        catch (AppException ex)
        {
            TempData["Error"] = ex.Message;
        }
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Listede ve formda gösterilen ad.</summary>
    public static string AudienceName(RecipientType? audience) => audience switch
    {
        null => "Tüm siparişler",
        RecipientType.Soldier => "Asker",
        RecipientType.Inmate => "Cezaevi",
        _ => "Sevgili / Aile / Arkadaş"
    };
}
