using MektupApp.Domain.Common;
using MektupApp.Domain.Customers;
using MektupApp.Domain.Letters;

namespace MektupApp.Domain.Tests;

public class AccountDeletionTests
{
    private static Customer Member(bool admin = false) => Customer.Register("Ayşe Yılmaz", new Email("ayse@example.com"),
        new PhoneNumber("05551234567"), "hash", isAdmin: admin);

    [Fact]
    public void Deleting_clears_personal_data_and_cannot_be_undone()
    {
        var c = Member();
        c.SetBirthDate(new DateOnly(1990, 1, 1));
        c.LinkGoogle("sub");
        c.DeleteAccount(DateTime.UtcNow);

        Assert.True(c.IsDeleted);
        Assert.False(c.IsActive);
        Assert.False(c.HasPassword);
        Assert.Null(c.GoogleSubject);
        Assert.Null(c.BirthDate);
        Assert.DoesNotContain("ayse", c.Email.Value);
        Assert.DoesNotContain("1234567", c.Phone.Value);
        Assert.Equal(Customer.DeletedName, c.FullName);
        Assert.Throws<DomainException>(c.Unblock);
        Assert.NotEqual(c.Email, DeletedOther().Email); // e-posta benzersizliği korunur

        static Customer DeletedOther() { var o = Member(); o.DeleteAccount(DateTime.UtcNow); return o; }
    }

    [Fact]
    public void Admin_note_is_trimmed_cleared_when_empty_and_erased_with_account()
    {
        var c = Member();
        c.SetAdminNote("  Adres teyit edildi.  ");
        Assert.Equal("Adres teyit edildi.", c.AdminNote);
        c.SetAdminNote("   ");
        Assert.Null(c.AdminNote);
        Assert.Throws<DomainException>(() => c.SetAdminNote(new string('x', Customer.AdminNoteMaxLength + 1)));

        c.SetAdminNote("Not");
        c.DeleteAccount(DateTime.UtcNow);
        Assert.Null(c.AdminNote);
    }

    [Fact]
    public void Admin_account_cannot_be_deleted() =>
        Assert.Throws<DomainException>(() => Member(admin: true).DeleteAccount(DateTime.UtcNow));

    [Fact]
    public void Draft_letter_is_fully_erased_and_file_keys_are_returned()
    {
        var address = new PostalAddress("Gül Sokak 1", "Kadıköy", "İstanbul", null);
        var letter = Letter.CreateDraft(Guid.NewGuid(), "Ayşe", address, Recipient.Draft("Ali", RecipientType.Standard, null, address));
        letter.WriteFormattedContent("Merhaba <b>canım</b>");
        letter.AddPhoto("foto-1", "a.jpg");
        letter.AddDocument("belge-1", "b.pdf");

        Assert.Equal(["foto-1", "belge-1"], letter.EraseForDeletedAccount());
        Assert.True(letter.IsDeleted);
        Assert.Empty(letter.Content);
        Assert.Null(letter.FormattedContent);
        Assert.Empty(letter.Photos);
        Assert.Empty(letter.Documents);
        Assert.Empty(letter.SenderName);
        Assert.Empty(letter.Recipient.FullName);
        Assert.Empty(letter.SenderAddress.Line);
    }

    [Fact]
    public void Letter_with_active_order_is_protected()
    {
        var address = new PostalAddress("Gül Sokak 1", "Kadıköy", "İstanbul", null);
        var letter = Letter.CreateDraft(Guid.NewGuid(), "Ayşe", address, Recipient.Draft("Ali", RecipientType.Standard, null, address));
        letter.WriteContent("Merhaba");
        letter.BeginPayment("MK1");
        Assert.True(letter.HasActiveOrder);
        Assert.Throws<DomainException>(() => letter.EraseForDeletedAccount());
        Assert.Equal("Merhaba", letter.Content);
    }
}
