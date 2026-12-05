using System.ComponentModel.DataAnnotations;
using MektupApp.Application.Abstractions;
using MektupApp.Application.Letters;
using MektupApp.Domain.Common;
using MektupApp.Domain.Letters;
using Microsoft.AspNetCore.Mvc;

namespace MektupApp.Web.Areas.Admin.Controllers;

public sealed class LetterColorForm
{
    public LetterColorKind Kind { get; set; }

    [Required(ErrorMessage = "Renk adı zorunludur."), StringLength(LetterColorOption.NameMax), Display(Name = "Renk adı")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "Renk seçin."), Display(Name = "Renk")]
    public string Hex { get; set; } = "#f4b6c6";

    [Range(0, 9999, ErrorMessage = "Sıra 0 ile 9999 arasında olmalıdır."), Display(Name = "Sıra")]
    public int SortOrder { get; set; }

    public SaveLetterColorCommand ToCommand() => new(Kind, Name, Hex, SortOrder);
}

public sealed record LetterColorsIndexViewModel(IReadOnlyList<LetterColorDto> Items, LetterColorForm NewColor);

/// <summary>
/// Renkler: mektup formundaki kağıt ve zarf rengi listeleri buradan gelir. "Beyaz" standart (ücretsiz) renktir, silinemez;
/// diğerleri renkli kağıt / renkli zarf fiyatıyla ücretlenir (Fiyatlar). Silinen renk müşterilere gösterilmez,
/// onu seçmiş mektuplar rengini korur.
/// </summary>
public class LetterColorsController(LetterColorService colors) : AdminControllerBase
{
    public async Task<IActionResult> Index(CancellationToken ct) => View(await ModelAsync(new LetterColorForm(), ct));

    [HttpPost]
    public async Task<IActionResult> Create([Bind(Prefix = "NewColor")] LetterColorForm form, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            try
            {
                await colors.CreateAsync(form.ToCommand(), ct);
                TempData["Success"] = $"\"{form.Name.Trim()}\" {(form.Kind == LetterColorKind.Paper ? "kağıt" : "zarf")} rengi eklendi.";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex) when (ex is DomainException or AppException)
            {
                ModelState.AddModelError(string.Empty, ex.Message);
            }
        }
        return View(nameof(Index), await ModelAsync(form, ct));
    }

    /// <summary>Listedeki satır içi düzenleme (ad, renk, sıra).</summary>
    [HttpPost]
    public async Task<IActionResult> Update(Guid id, string name, string hex, int sortOrder, CancellationToken ct)
    {
        try
        {
            var c = await colors.GetAsync(id, ct);
            await colors.UpdateAsync(id, new SaveLetterColorCommand(c.Kind, name, hex, sortOrder), ct);
            TempData["Success"] = "Renk kaydedildi.";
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
            await colors.DeleteAsync(id, ct);
            TempData["Success"] = "Renk silindi; müşterilere artık gösterilmez.";
        }
        catch (Exception ex) when (ex is DomainException or AppException)
        {
            TempData["Error"] = ex.Message;
        }
        return RedirectToAction(nameof(Index));
    }

    private async Task<LetterColorsIndexViewModel> ModelAsync(LetterColorForm form, CancellationToken ct) =>
        new((await colors.CatalogAsync(ct)).All.Where(c => !c.IsDeleted).ToList(), form);
}
