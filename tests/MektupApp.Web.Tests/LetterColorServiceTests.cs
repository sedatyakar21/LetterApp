using MektupApp.Application.Abstractions;
using MektupApp.Application.Letters;
using MektupApp.Domain.Letters;

namespace MektupApp.Web.Tests;

public class LetterColorServiceTests
{
    private static readonly LetterColorOption White = LetterColorOption.Create(LetterColorKind.Paper, "Beyaz", "#ffffff", 0, LetterColorOption.BaseCode);
    private static readonly LetterColorOption Cream = LetterColorOption.Create(LetterColorKind.Paper, "Krem", "#fbf3df", 1, "Cream");
    private static readonly LetterColorOption Kraft = LetterColorOption.Create(LetterColorKind.Envelope, "Kraft", "#d2b48c", 1, "Kraft");

    private static LetterColorCatalog Catalog(params LetterColorOption[] extra) =>
        LetterColorService.Catalog([White, Cream, Kraft, .. extra]);

    [Fact]
    public void Empty_choice_resolves_to_base_color() =>
        Assert.Equal(LetterColorOption.BaseCode, LetterColorService.Resolve(Catalog(), LetterColorKind.Paper, " ", null));

    [Fact]
    public void Active_color_of_the_right_kind_is_accepted() =>
        Assert.Equal("Cream", LetterColorService.Resolve(Catalog(), LetterColorKind.Paper, "Cream", null));

    [Fact]
    public void Color_of_other_kind_is_rejected() =>
        Assert.Throws<AppException>(() => LetterColorService.Resolve(Catalog(), LetterColorKind.Paper, "Kraft", null));

    [Fact]
    public void Deleted_color_is_rejected_for_new_choice_but_kept_when_already_selected()
    {
        var lilac = LetterColorOption.Create(LetterColorKind.Paper, "Lila", "#e6dcf5");
        lilac.Delete();
        var catalog = Catalog(lilac);

        Assert.Throws<AppException>(() => LetterColorService.Resolve(catalog, LetterColorKind.Paper, lilac.Code, "Cream"));
        Assert.Equal(lilac.Code, LetterColorService.Resolve(catalog, LetterColorKind.Paper, lilac.Code, lilac.Code));
        // Müşteriye gösterilmez; mektupta seçiliyse listede kalır, adı ve rengi bulunur.
        Assert.DoesNotContain(catalog.Choices(LetterColorKind.Paper), c => c.Code == lilac.Code);
        Assert.Contains(catalog.Choices(LetterColorKind.Paper, keep: lilac.Code), c => c.Code == lilac.Code);
        Assert.Equal("Lila", catalog.Paper(lilac.Code).Name);
    }

    [Fact]
    public void Unknown_code_falls_back_to_white() =>
        Assert.Equal("#ffffff", Catalog().Envelope("missing").Hex);
}
