using MektupApp.Domain.Common;
using MektupApp.Domain.Customers;

namespace MektupApp.Domain.Tests;

public class DeletedAccountFingerprintTests
{
    private static Customer Member(string email = "ayse@example.com", string phone = "05551234567") =>
        Customer.Register("Ayşe Yılmaz", new Email(email), new PhoneNumber(phone), "hash");

    private static void SetCreatedAt(Customer c, DateTime at) =>
        typeof(Customer).GetProperty(nameof(Customer.CreatedAt))!.SetValue(c, at);

    [Theory]
    [InlineData("Ali.Veli+indirim@googlemail.com", "aliveli@gmail.com")]
    [InlineData(" ALI.VELI@Gmail.com ", "aliveli@gmail.com")]
    [InlineData("ali.veli+x@example.com", "ali.veli@example.com")]
    [InlineData("ali@example.com", "ali@example.com")]
    public void Email_is_normalized_for_matching(string input, string expected) =>
        Assert.Equal(expected, DeletedAccountFingerprint.NormalizeEmail(input));

    [Fact]
    public void Fingerprint_requires_a_hex_hash_and_expires_after_retention()
    {
        var now = new DateTime(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc);
        var f = DeletedAccountFingerprint.Create(FingerprintKind.Email, new string('A', 64), Guid.NewGuid(), now, TimeSpan.FromDays(730));
        Assert.Equal(new string('a', 64), f.Hash);
        Assert.Equal(now.AddDays(730), f.ExpiresAt);
        Assert.Throws<DomainException>(() => DeletedAccountFingerprint.Create(FingerprintKind.Email, "ali@example.com", Guid.NewGuid(), now, TimeSpan.FromDays(1)));
    }

    [Fact]
    public void Returning_member_keeps_old_member_since_and_loses_referral_bond()
    {
        var referrer = Member("davet@example.com", "05559998877");
        var old = Member();
        SetCreatedAt(old, new DateTime(2025, 3, 1, 9, 0, 0, DateTimeKind.Utc));
        old.DeleteAccount(DateTime.UtcNow);

        var again = Customer.Register("Ayşe Yılmaz", new Email("ayse@example.com"), new PhoneNumber("05551234567"), "hash",
            channel: AcquisitionChannel.Friend, referrer: referrer);
        Assert.Equal(again.MemberSince, again.CampaignMemberSince);

        again.LinkToDeletedAccount(old);

        Assert.True(again.IsReturningMember);
        Assert.Equal(old.Id, again.PreviousCustomerId);
        Assert.Equal(new DateOnly(2025, 3, 1), again.CampaignMemberSince);
        Assert.Null(again.ReferredByCustomerId);
    }

    [Fact]
    public void Chain_of_deleted_accounts_keeps_the_oldest_member_since()
    {
        var first = Member();
        SetCreatedAt(first, new DateTime(2024, 1, 10, 9, 0, 0, DateTimeKind.Utc));
        first.DeleteAccount(DateTime.UtcNow);

        var second = Member();
        SetCreatedAt(second, new DateTime(2025, 6, 1, 9, 0, 0, DateTimeKind.Utc));
        second.LinkToDeletedAccount(first);
        second.DeleteAccount(DateTime.UtcNow);

        var third = Member();
        third.LinkToDeletedAccount(second);

        Assert.Equal(second.Id, third.PreviousCustomerId);
        Assert.Equal(new DateOnly(2024, 1, 10), third.CampaignMemberSince);
    }

    [Fact]
    public void Can_only_link_to_a_deleted_account() =>
        Assert.Throws<DomainException>(() => Member().LinkToDeletedAccount(Member("baska@example.com", "05551112233")));
}
