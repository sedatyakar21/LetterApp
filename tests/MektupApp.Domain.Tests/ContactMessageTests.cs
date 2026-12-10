using MektupApp.Domain.Common;
using MektupApp.Domain.Support;

namespace MektupApp.Domain.Tests;

public class ContactMessageTests
{
    private static ContactMessage Valid(string email = "ali@example.com", string? phone = null) =>
        ContactMessage.Create(" Ali Veli ", email, phone, ContactTopic.Order, " Mektubum nerede? ", null);

    [Fact]
    public void Create_trims_and_starts_open()
    {
        var m = Valid();
        Assert.Equal("Ali Veli", m.Name);
        Assert.Equal("Mektubum nerede?", m.Body);
        Assert.False(m.IsResolved);
    }

    [Theory]
    [InlineData("ali")]
    [InlineData("ali@")]
    [InlineData("ali@example")]
    [InlineData("Ali <ali@example.com>")]
    public void Create_rejects_invalid_email(string email) =>
        Assert.Throws<DomainException>(() => Valid(email));

    [Theory]
    [InlineData("123")]
    [InlineData("0532 123 45 67 89 01 23")]
    public void Create_rejects_invalid_phone(string phone) =>
        Assert.Throws<DomainException>(() => Valid(phone: phone));

    [Fact]
    public void Create_accepts_optional_phone()
    {
        Assert.Null(Valid(phone: "  ").Phone);
        Assert.Equal("0532 123 45 67", Valid(phone: "0532 123 45 67").Phone);
    }

    [Fact]
    public void Create_rejects_undefined_topic() =>
        Assert.Throws<DomainException>(() => ContactMessage.Create("Ali", "ali@example.com", null, (ContactTopic)99, "Merhaba", null));

    [Fact]
    public void Resolve_and_reopen()
    {
        var m = Valid();
        m.SetResolved(true);
        var at = m.ResolvedAt;
        Assert.True(m.IsResolved);
        m.SetResolved(true);
        Assert.Equal(at, m.ResolvedAt);
        m.SetResolved(false);
        Assert.False(m.IsResolved);
    }
}
