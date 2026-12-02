using System.Text.RegularExpressions;
using MektupApp.Application.Abstractions;
using MektupApp.Application.Customers;
using MektupApp.Application.Notifications;
using MektupApp.Domain.Common;
using MektupApp.Domain.Customers;
using Microsoft.Extensions.Logging.Abstractions;

namespace MektupApp.Web.Tests;

/// <summary>Üyelikte e-posta onayı: üyelik kod girilince oluşur.</summary>
public class RegistrationServiceTests
{
    private readonly Pendings _pending = new();
    private readonly Customers _customers = new();
    private readonly Mailer _mail = new();

    private RegistrationService Service()
    {
        var uow = new UnitOfWork();
        var accounts = new AccountService(_customers, new Hasher(), uow);
        return new(_pending, _customers, accounts, new Hasher(), _mail,
            new NotificationTemplates(new NotificationOptions { SiteUrl = "https://bimektubum.com" }), uow, NullLogger<RegistrationService>.Instance);
    }

    private static RegisterCommand Form(string email = "Ali@Example.com", string? referral = null) =>
        new("Ali Veli", email, "0555 123 45 67", "sifre1234", AcquisitionChannel.Friend, referral, new DateOnly(1990, 5, 1));

    private string LastCode => Regex.Match(_mail.Sent[^1].Body, @"\b\d{6}\b").Value;
    private static string Wrong(string code) => code == "000000" ? "111111" : "000000";

    [Fact]
    public async Task Member_is_created_only_after_code()
    {
        var p = await Service().StartAsync(Form());
        Assert.Empty(_customers.Items);
        Assert.Equal("ali@example.com", _mail.Sent.Single().To);

        var auth = await Service().ConfirmAsync(p.Id, LastCode);
        var c = Assert.Single(_customers.Items);
        Assert.Equal(auth.Id, c.Id);
        Assert.Equal("ali@example.com", c.Email.Value);
        Assert.Equal("5551234567", c.Phone.Value);
        Assert.Equal("hash:sifre1234", c.PasswordHash);
        Assert.Equal(new DateOnly(1990, 5, 1), c.BirthDate);
        Assert.Contains(c.DomainEvents, e => e is CustomerRegistered);
        Assert.Empty(_pending.Items); // bekleyen kayıt (şifre özeti dahil) silinir
        await Assert.ThrowsAsync<AppException>(() => Service().ConfirmAsync(p.Id, LastCode));
    }

    [Fact]
    public async Task Phone_already_used_by_a_member_is_rejected()
    {
        await Service().ConfirmAsync((await Service().StartAsync(Form())).Id, LastCode);
        var ex = await Assert.ThrowsAsync<AppException>(() => Service().StartAsync(Form("baska@example.com")));
        Assert.Equal(AccountService.PhoneTaken, ex.Message);
        Assert.Single(_customers.Items);
    }

    [Fact]
    public async Task Phone_taken_while_waiting_for_code_is_rejected_on_confirm()
    {
        var first = await Service().StartAsync(Form("bir@example.com"));
        var firstCode = LastCode;
        await Service().ConfirmAsync((await Service().StartAsync(Form("iki@example.com"))).Id, LastCode);
        await Assert.ThrowsAsync<AppException>(() => Service().ConfirmAsync(first.Id, firstCode));
        Assert.Single(_customers.Items);
    }

    [Fact]
    public async Task Phone_of_a_deleted_account_can_be_reused()
    {
        await Service().ConfirmAsync((await Service().StartAsync(Form())).Id, LastCode);
        _customers.Items[0].DeleteAccount(DateTime.UtcNow);
        await Service().ConfirmAsync((await Service().StartAsync(Form("yeni@example.com"))).Id, LastCode);
        Assert.Equal(2, _customers.Items.Count);
    }

    [Fact]
    public async Task Wrong_codes_lock_the_request()
    {
        var p = await Service().StartAsync(Form());
        var right = LastCode;
        for (var i = 0; i < PendingRegistration.MaxFailedAttempts; i++)
            await Assert.ThrowsAsync<AppException>(() => Service().ConfirmAsync(p.Id, Wrong(right)));
        await Assert.ThrowsAsync<AppException>(() => Service().ConfirmAsync(p.Id, right));
        Assert.Empty(_customers.Items);
    }

    [Fact]
    public async Task Resend_invalidates_the_old_code_and_keeps_form_data()
    {
        var first = await Service().StartAsync(Form());
        var oldCode = LastCode;
        var second = await Service().ResendAsync(first.Id);
        await Assert.ThrowsAsync<AppException>(() => Service().ConfirmAsync(first.Id, oldCode));
        await Service().ConfirmAsync(second.Id, LastCode);
        Assert.Equal("Ali Veli", Assert.Single(_customers.Items).FullName);
    }

    [Fact]
    public async Task Code_requests_per_address_are_limited()
    {
        for (var i = 0; i < PendingRegistration.MaxCodesPerWindow; i++) await Service().StartAsync(Form());
        await Assert.ThrowsAsync<AppException>(() => Service().StartAsync(Form()));
        Assert.Equal(PendingRegistration.MaxCodesPerWindow, _mail.Sent.Count);
    }

    [Fact]
    public async Task Invalid_forms_send_no_code()
    {
        _customers.Items.Add(Customer.Register("Var", new Email("var@example.com"), new PhoneNumber("05550000001"), "hash:x"));
        await Assert.ThrowsAsync<AppException>(() => Service().StartAsync(Form("var@example.com")));
        await Assert.ThrowsAsync<AppException>(() => Service().StartAsync(Form(referral: "YOK123456")));
        await Assert.ThrowsAsync<DomainException>(() => Service().StartAsync(Form() with { Phone = "123" }));
        await Assert.ThrowsAsync<DomainException>(() => Service().StartAsync(Form() with { BirthDate = new DateOnly(2990, 1, 1) }));
        await Assert.ThrowsAsync<AppException>(() => Service().StartAsync(Form() with { Password = "kisa" }));
        Assert.Empty(_mail.Sent);
        Assert.Empty(_pending.Items);
    }

    [Fact]
    public async Task Mail_failure_is_reported_and_code_is_unusable()
    {
        _mail.Fail = true;
        await Assert.ThrowsAsync<AppException>(() => Service().StartAsync(Form()));
        Assert.All(_pending.Items, p => Assert.False(p.IsUsable(DateTime.UtcNow)));
    }

    [Fact]
    public async Task Email_taken_while_waiting_is_rejected()
    {
        var p = await Service().StartAsync(Form());
        _customers.Items.Add(Customer.Register("Başka", new Email("ali@example.com"), new PhoneNumber("05550000001"), "hash:x"));
        await Assert.ThrowsAsync<AppException>(() => Service().ConfirmAsync(p.Id, LastCode));
        Assert.Single(_customers.Items);
    }

    [Fact]
    public async Task Unverified_google_email_needs_a_code()
    {
        var cmd = new GoogleRegisterCommand(new GoogleIdentity("sub-1", "can@example.com", "Can Er", EmailVerified: false),
            "Can Er", "05550001122", AcquisitionChannel.Other);
        await Assert.ThrowsAsync<AppException>(() => new AccountService(_customers, new Hasher(), new UnitOfWork()).RegisterWithGoogleAsync(cmd));

        var p = await Service().StartWithGoogleAsync(cmd);
        await Service().ConfirmAsync(p.Id, LastCode);
        Assert.Equal("sub-1", Assert.Single(_customers.Items).GoogleSubject);
    }

    private sealed class Pendings : IPendingRegistrationRepository
    {
        public readonly List<PendingRegistration> Items = [];
        public Task<PendingRegistration?> GetAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Items.FirstOrDefault(p => p.Id == id));
        public Task<IReadOnlyList<PendingRegistration>> ListByEmailAsync(string email, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<PendingRegistration>>(Items.Where(p => p.Email == email).ToList());
        public Task PurgeAsync(DateTime before, CancellationToken ct = default) { Items.RemoveAll(p => p.CreatedAt < before); return Task.CompletedTask; }
        public void Add(PendingRegistration registration) => Items.Add(registration);
        public void Remove(PendingRegistration registration) => Items.Remove(registration);
    }

    private sealed class Customers : ICustomerRepository
    {
        public readonly List<Customer> Items = [];
        public Task<Customer?> GetAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Items.FirstOrDefault(c => c.Id == id));
        public Task<Customer?> GetByEmailAsync(Email email, CancellationToken ct = default) => Task.FromResult(Items.FirstOrDefault(c => c.Email == email));
        public Task<Customer?> GetByGoogleSubjectAsync(string googleSubject, CancellationToken ct = default) =>
            Task.FromResult(Items.FirstOrDefault(c => c.GoogleSubject == googleSubject));
        public Task<bool> EmailExistsAsync(Email email, CancellationToken ct = default) => Task.FromResult(Items.Any(c => c.Email == email));
        public Task<bool> PhoneExistsAsync(PhoneNumber phone, Guid? exceptCustomerId = null, CancellationToken ct = default) => Task.FromResult(Items.Any(c => c.Phone == phone && !c.IsDeleted && c.Id != exceptCustomerId));
        public Task<Customer?> GetByReferralCodeAsync(string referralCode, CancellationToken ct = default) =>
            Task.FromResult(Items.FirstOrDefault(c => c.ReferralCode == referralCode));
        public Task<bool> ReferralCodeExistsAsync(string referralCode, CancellationToken ct = default) => Task.FromResult(false);
        public Task<int> CountReferredAsync(Guid referrerId, CancellationToken ct = default) => Task.FromResult(0);
        public void Add(Customer customer) => Items.Add(customer);
    }

    private sealed class Mailer : IEmailSender
    {
        public readonly List<(string To, string Body)> Sent = [];
        public bool Fail;
        public bool IsSimulation => true;
        public string ProviderName => "test";
        public Task<SendResult> SendAsync(string to, string subject, string textBody, string htmlBody, CancellationToken ct = default)
        {
            if (Fail) return Task.FromResult(SendResult.Fail("SMTP hatası"));
            Sent.Add((to, textBody));
            return Task.FromResult(SendResult.Ok());
        }
    }

    private sealed class Hasher : IPasswordHasher
    {
        public string Hash(string password) => "hash:" + password;
        public bool Verify(string hash, string password) => hash == "hash:" + password;
    }

    private sealed class UnitOfWork : IUnitOfWork
    {
        public Task<int> SaveChangesAsync(CancellationToken ct = default) => Task.FromResult(0);
    }
}
