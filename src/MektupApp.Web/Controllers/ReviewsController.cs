using MektupApp.Application.Letters;
using MektupApp.Application.Loyalty;
using MektupApp.Application.Reviews;
using MektupApp.Domain.Letters;
using MektupApp.Web.Infrastructure;
using MektupApp.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MektupApp.Web.Controllers;

/// <summary>Müşteri yorumları sayfası ve teslim edilen mektuba yorum yazma.</summary>
public class ReviewsController(ReviewService reviews, LoyaltyService loyalty) : Controller
{
    private const int PageSize = 12;

    [HttpGet("yorumlar")]
    public async Task<IActionResult> Index(int sayfa = 1, CancellationToken ct = default)
    {
        ViewBag.Summary = await reviews.GetSummaryAsync(ct);
        return View(await reviews.ListApprovedAsync(sayfa, PageSize, ct));
    }

    /// <summary>
    /// Paylaşılabilir tek bağlantı (WhatsApp, e-posta, menü): yorum bekleyen tek mektup varsa doğrudan onun yorum sayfası,
    /// birden fazlaysa liste açılır.
    /// </summary>
    [Authorize, HttpGet("yorum-yaz")]
    public async Task<IActionResult> Pending(CancellationToken ct)
    {
        var awaiting = await reviews.ListAwaitingAsync(User.GetCustomerId(), ct);
        if (awaiting.Count == 1) return RedirectToAction(nameof(Write), new { id = awaiting[0].LetterId });
        ViewBag.ReviewReward = (await loyalty.GetSettingsAsync(ct)).ReviewReward;
        return View(awaiting);
    }

    /// <summary>Tek mektubun yorum sayfası: bildirimlerdeki bağlantı buraya gelir (giriş sonrası da aynı sayfa açılır).</summary>
    [Authorize, HttpGet("mektup/{id:guid}/yorum")]
    public async Task<IActionResult> Write(Guid id, [FromServices] LetterService letters, CancellationToken ct)
    {
        var customerId = User.GetCustomerId();
        var letter = await letters.GetAsync(id, customerId, ct);
        if (letter.Status != LetterStatus.Delivered)
        {
            TempData["Error"] ="Bu mektup henüz teslim edilmedi; teslim edildikten sonra yorum yazabilirsiniz.";
            return RedirectToAction("Details", "Letters", new { id });
        }
        var others = (await reviews.ListAwaitingAsync(customerId, ct)).Count(a => a.LetterId != id);
        return View(new ReviewWriteViewModel(letter, await reviews.GetForLetterAsync(id, customerId, ct),
            (await loyalty.GetSettingsAsync(ct)).ReviewReward, others));
    }

    [Authorize, HttpPost("mektup/{id:guid}/yorum")]
    public async Task<IActionResult> Submit(Guid id, int rating, string? comment, CancellationToken ct)
    {
        await reviews.SubmitAsync(User.GetCustomerId(), id, rating, comment ?? string.Empty, ct);
        TempData["Success"] = "Teşekkürler! Yorumunuz onaylandıktan sonra yayınlanacak. 💌";
        return RedirectToAction(nameof(Write), new { id });
    }
}
