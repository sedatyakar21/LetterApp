using MektupApp.Domain.Common;
using MektupApp.Domain.Letters;

namespace MektupApp.Domain.Tests;

public class OrderConfirmationTests
{
    private static readonly PostalAddress Address = new("Atatürk Cad. 1", "Kadıköy", "İstanbul", null);

    private static Letter NewLetter() =>
        Letter.CreateDraft(Guid.NewGuid(), "Ali", Address, new Recipient("Veli", RecipientType.Standard, null, Address));

    [Fact]
    public void Create_trims_text_and_is_active_by_default()
    {
        var c = OrderConfirmation.Create("  Adresi kontrol ettim. ", RecipientType.Soldier, 5);
        Assert.Equal("Adresi kontrol ettim.", c.Text);
        Assert.Equal(RecipientType.Soldier, c.Audience);
        Assert.Equal(5, c.SortOrder);
        Assert.True(c.IsActive);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_requires_text(string text) =>
        Assert.ThrowsAny<DomainException>(() => OrderConfirmation.Create(text, null));

    [Fact]
    public void Create_rejects_too_long_text() =>
        Assert.ThrowsAny<DomainException>(() => OrderConfirmation.Create(new string('a', OrderConfirmation.TextMax + 1), null));

    [Fact]
    public void Common_item_applies_to_every_recipient_type()
    {
        var c = OrderConfirmation.Create("Ortak", null);
        Assert.All(Enum.GetValues<RecipientType>(), t => Assert.True(c.AppliesTo(t)));
    }

    [Fact]
    public void Audience_item_applies_only_to_its_type()
    {
        var c = OrderConfirmation.Create("Cezaevi", RecipientType.Inmate);
        Assert.True(c.AppliesTo(RecipientType.Inmate));
        Assert.False(c.AppliesTo(RecipientType.Soldier));
        Assert.False(c.AppliesTo(RecipientType.Standard));
    }

    [Fact]
    public void Letter_records_accepted_texts_and_time()
    {
        var letter = NewLetter();
        letter.AcceptConfirmations([" Birinci ", "", "İkinci"]);
        Assert.Equal("Birinci\nİkinci", letter.AcceptedConfirmations);
        Assert.NotNull(letter.ConfirmationsAcceptedAt);
    }

    [Fact]
    public void Letter_ignores_empty_acceptance()
    {
        var letter = NewLetter();
        letter.AcceptConfirmations([]);
        Assert.Null(letter.AcceptedConfirmations);
        Assert.Null(letter.ConfirmationsAcceptedAt);
    }
}
