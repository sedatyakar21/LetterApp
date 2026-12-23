using MektupApp.Domain.Common;
using MektupApp.Domain.Letters;

namespace MektupApp.Domain.Tests;

public class WeightTests
{
    private static readonly PaperWeights W = new() { LetterSheet = 5, Photo = 12, Postcard = 4.5m, DocumentSheet = 5, Envelope = 6 };
    private static readonly PostalAddress Address = new("Atatürk Cad. No:1", "Nilüfer", "Bursa", null);

    [Fact]
    public void Envelope_only_for_empty_counts()
    {
        var e = LetterWeightPolicy.Estimate(0, 0, 0, 0, W);
        Assert.Equal(6m, e.TotalGrams);
        Assert.Single(e.Lines);
    }

    [Fact]
    public void All_items_are_summed_and_rounded_up()
    {
        // zarf 6 + 3 sayfa (arkalı önlü 2 yaprak) × 5 + 2 fotoğraf × 12 + kartpostal 4,5 + 4 belge yaprağı × 5 = 64,5 → 65 g
        var e = LetterWeightPolicy.Estimate(3, 2, 4, 1, W);
        Assert.Equal(64.5m, e.TotalGrams);
        Assert.Equal(65, e.RoundedGrams);
        Assert.Equal(["Zarf", "Mektup (A4, arkalı önlü)", "Fotoğraf", "Kartpostal", "Belge (yaprak)"], e.Lines.Select(l => l.Description));
        Assert.Equal(2, e.Lines[1].Count);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(2, 1)]
    [InlineData(3, 2)]
    [InlineData(4, 2)]
    public void Letter_pages_are_printed_double_sided(int pages, int sheets)
    {
        Assert.Equal(sheets, LetterWeightPolicy.LetterSheets(pages));
    }

    [Fact]
    public void Letter_uses_pages_photos_postcard_and_document_sheets()
    {
        var letter = Letter.CreateDraft(Guid.NewGuid(), "Ali", Address, new Recipient("Veli", RecipientType.Standard, null, Address));
        letter.WriteContent(new string('a', 83 * 26)); // Klasik/Orta: 26 satır → 2 sayfa
        letter.AddPhoto("p.jpg", "p.jpg");
        letter.SetPostcards([new Postcard(Guid.NewGuid(), "Gül Bahçesi", "Aşk")]);
        letter.AddDocument("d1.pdf", "d1.pdf", pageCount: 3);
        letter.AddDocument("d2.png", "d2.png");

        // 6 + 2 sayfa = 1 yaprak × 5 + 12 + 4,5 + (3+1)×5 = 47,5
        Assert.Equal(47.5m, LetterWeightPolicy.Estimate(letter, W).TotalGrams);
    }

    [Fact]
    public void Document_page_count_is_at_least_one()
    {
        var letter = Letter.CreateDraft(Guid.NewGuid(), "Ali", Address, new Recipient("Veli", RecipientType.Standard, null, Address));
        Assert.Equal(1, letter.AddDocument("x.pdf", "x.pdf", pageCount: 0).PageCount);
    }

    [Fact]
    public void Weight_settings_reject_out_of_range_values()
    {
        var s = WeightSettings.Create(new PaperWeights());
        Assert.Throws<DomainException>(() => s.Update(new PaperWeights { Envelope = -1 }, "admin"));
        Assert.Throws<DomainException>(() => s.Update(new PaperWeights { Photo = 1001 }, "admin"));

        s.Update(new PaperWeights { Envelope = 7.5m }, "admin");
        Assert.Equal(7.5m, s.Weights.Envelope);
        Assert.Equal("admin", s.UpdatedBy);
    }
}
