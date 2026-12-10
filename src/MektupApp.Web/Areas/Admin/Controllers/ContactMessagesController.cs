using MektupApp.Application.Abstractions;
using MektupApp.Application.Support;
using MektupApp.Domain.Common;
using Microsoft.AspNetCore.Mvc;

namespace MektupApp.Web.Areas.Admin.Controllers;

public sealed record ContactMessagesIndexViewModel(IReadOnlyList<ContactMessageDto> Items, bool OpenOnly);

/// <summary>İletişim sayfasındaki formdan gelen mesajlar: okunur, yanıtlanınca "yanıtlandı" olarak işaretlenir.</summary>
public class ContactMessagesController(ContactMessageService messages) : AdminControllerBase
{
    /// <param name="tumu">true: yanıtlananlar da listelenir.</param>
    public async Task<IActionResult> Index(bool tumu, CancellationToken ct) =>
        View(new ContactMessagesIndexViewModel(await messages.ListAsync(openOnly: !tumu, ct), !tumu));

    [HttpPost]
    public async Task<IActionResult> Resolve(Guid id, bool resolved, CancellationToken ct)
    {
        await messages.SetResolvedAsync(id, resolved, ct);
        return BackWith(resolved ? "Mesaj yanıtlandı olarak işaretlendi." : "Mesaj yeniden bekleyenlere alındı.", Url.Action(nameof(Index))!);
    }

    [HttpPost]
    public async Task<IActionResult> Note(Guid id, string? note, CancellationToken ct)
    {
        try
        {
            await messages.SetNoteAsync(id, note, ct);
        }
        catch (Exception ex) when (ex is DomainException or AppException)
        {
            TempData["Error"] = ex.Message;
            return RedirectToAction(nameof(Index));
        }
        return BackWith("Not kaydedildi.", Url.Action(nameof(Index))!);
    }

    [HttpPost]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        try
        {
            await messages.DeleteAsync(id, ct);
            TempData["Success"] = "Mesaj silindi.";
        }
        catch (AppException ex)
        {
            TempData["Error"] = ex.Message;
        }
        return RedirectToAction(nameof(Index));
    }
}
