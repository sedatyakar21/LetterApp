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
    private readonly Sms _sms = new();
    private readonly WhatsApp _whatsApp = new();
    private readonly ResetSettings _settings = new();

    private IAcquisitionChannelRepository? _channels;

    private RegistrationService Service()
    {
        var uow = new UnitOfWork();
        var accounts = new AccountService(_customers, new Hasher(), uow, _channels);
        return new(_pending, _customers, accounts, new Hasher(), _mail, _sms, _whatsApp, _settings,
            new NotificationTemplates(new NotificationOptions { SiteUrl = "https://bimektubum.com" }), uow, NullLogger<RegistrationService>.Instance);
    }

    private static RegisterCommand Form(string email = "Ali@Example.com", string? referral = null) =>
        new("Ali Veli", email, "0555 123 45 67", "sifre1234", AcquisitionChannel.Friend, referral, new DateOnly(1990, 5, 1));

    private string LastCode => Regex.Match(_mail.Sent[^1].Body, @"\b\d{6}\b").Value;
    private static string Wrong(string code) => code == "000000" ? "111111" : "000000";

    [Fact]
    public async Task Unconfirmed_member_is_created_at_code_step_and_confirmed_with_code()
    {
        var p = await Service().StartAsync(Form());
        var unconfirmed = Assert.Single(_customers.Items);
        Assert.False(unconfirmed.IsEmailConfirmed);
        Assert.DoesNotContain(unconfirmed.DomainEvents, e => e is CustomerRegistered); // hoş geldin bildirimi henüz yok
        Assert.Equal("ali@example.com", _mail.Sent.Single().To);

        var auth = await Service().ConfirmAsync(p.Id, LastCode);
        var c = Assert.Single(_customers.Items);
        Assert.True(c.IsEmailConfirmed);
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
    public async Task Admin_can_confirm_unconfirmed_member_and_pending_code_is_dropped()
    {
        var p = await Service().StartAsync(Form());
        var code = LastCode;
        var c = Assert.Single(_customers.Items);
        var admin = new MektupApp.Application.Admin.CustomerAdminService(_customers, _pending, new UnitOfWork(), new Hasher());

        await admin.ConfirmMembershipAsync(c.Id);
        Assert.True(c.IsEmailConfirmed);
        Assert.Contains(c.DomainEvents, e => e is CustomerRegistered);
        Assert.Empty(_pending.Items);
        await Assert.ThrowsAsync<AppException>(() => Service().ConfirmAsync(p.Id, code));
        await Assert.ThrowsAsync<AppException>(() => admin.ConfirmMembershipAsync(c.Id)); // zaten onaylı

        var auth = await new AccountService(_customers, new Hasher(), new UnitOfWork()).AuthenticateAsync("ali@example.com", "sifre1234");
        Assert.Equal(c.Id, auth!.Id);
    }

    [Fact]
    public async Task Admin_confirm_is_rejected_when_phone_belongs_to_another_member()
    {
        await Service().StartAsync(Form("bir@example.com"));
        var waiting = Assert.Single(_customers.Items);
        await Service().ConfirmAsync((await Service().StartAsync(Form("iki@example.com"))).Id, LastCode);

        var admin = new MektupApp.Application.Admin.CustomerAdminService(_customers, _pending, new UnitOfWork(), new Hasher());
        await Assert.ThrowsAsync<AppException>(() => admin.ConfirmMembershipAsync(waiting.Id));
        Assert.False(waiting.IsEmailConfirmed);
    }

    [Fact]
    public async Task Admin_sets_new_password_without_old_one()
    {
        await Service().ConfirmAsync((await Service().StartAsync(Form("bir@example.com"))).Id, LastCode);
        var c = Assert.Single(_customers.Items);
        var admin = new MektupApp.Application.Admin.CustomerAdminService(_customers, _pending, new UnitOfWork(), new Hasher());

        await Assert.ThrowsAsync<AppException>(() => admin.SetPasswordAsync(c.Id, "kisa", "kisa"));
        await Assert.ThrowsAsync<AppException>(() => admin.SetPasswordAsync(c.Id, "yenisifre99", "yenisifre98"));
        await admin.SetPasswordAsync(c.Id, "yenisifre99", "yenisifre99");

        var accounts = new AccountService(_customers, new Hasher(), new UnitOfWork());
        Assert.Null(await accounts.AuthenticateAsync("bir@example.com", "sifre1234"));
        Assert.Equal(c.Id, (await accounts.AuthenticateAsync("bir@example.com", "yenisifre99"))!.Id);
        Assert.NotNull(c.PasswordChangedAt); // açık oturumlar geçersiz sayılır
    }

    [Fact]
    public async Task Admin_updates_member_name_email_and_phone_without_code()
    {
        await Service().ConfirmAsync((await Service().StartAsync(Form("bir@example.com"))).Id, LastCode);
        var c = Assert.Single(_customers.Items);
        var admin = new MektupApp.Application.Admin.CustomerAdminService(_customers, _pending, new UnitOfWork(), new Hasher());

        Assert.Empty(await admin.UpdateContactAsync(c.Id, "Ali Veli", "bir@example.com", "0555 123 45 67"));
        var changed = await admin.UpdateContactAsync(c.Id, " Ayşe Yılmaz ", "Yeni@Example.com", "0532 111 22 33");
        Assert.Equal(["ad soyad", "e-posta", "telefon"], changed);
        Assert.Equal("Ayşe Yılmaz", c.FullName);
        Assert.Equal("yeni@example.com", c.Email.Value);
        Assert.Equal("5321112233", c.Phone.Value);
        var auth = await new AccountService(_customers, new Hasher(), new UnitOfWork()).AuthenticateAsync("yeni@example.com", "sifre1234");
        Assert.Equal(c.Id, auth!.Id);

        // Başka bir üyede kayıtlı e-posta / telefon reddedilir; geçersiz değerler de.
        await Service().ConfirmAsync((await Service().StartAsync(Form("iki@example.com"))).Id, LastCode);
        var other = _customers.Items.Single(x => x.Id != c.Id);
        await Assert.ThrowsAsync<AppException>(() => admin.UpdateContactAsync(c.Id, "Ayşe Yılmaz", "iki@example.com", "0532 111 22 33"));
        await Assert.ThrowsAsync<AppException>(() => admin.UpdateContactAsync(other.Id, "Ali Veli", "iki@example.com", "0532 111 22 33"));
        await Assert.ThrowsAsync<AppException>(() => admin.UpdateContactAsync(c.Id, "Ayşe Yılmaz", "gecersiz", "0532 111 22 33"));
        await Assert.ThrowsAsync<AppException>(() => admin.UpdateContactAsync(c.Id, "Ayşe Yılmaz", "yeni@example.com", "123"));
        await Assert.ThrowsAsync<DomainException>(() => admin.UpdateContactAsync(c.Id, " ", "yeni@example.com", "0532 111 22 33"));
        Assert.Equal("yeni@example.com", c.Email.Value);
    }

    [Fact]
    public async Task Admin_cannot_change_email_of_unconfirmed_member()
    {
        await Service().StartAsync(Form("bir@example.com"));
        var c = Assert.Single(_customers.Items);
        var admin = new MektupApp.Application.Admin.CustomerAdminService(_customers, _pending, new UnitOfWork(), new Hasher());

        await Assert.ThrowsAsync<AppException>(() => admin.UpdateContactAsync(c.Id, "Ali Veli", "baska@example.com", "0555 123 45 67"));
        Assert.Equal(["ad soyad"], await admin.UpdateContactAsync(c.Id, "Ali Can", "bir@example.com", "0555 123 45 67"));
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
        Assert.Equal("iki@example.com", Assert.Single(_customers.Items, c => c.IsEmailConfirmed).Email.Value);
    }

    [Fact]
    public async Task Channel_must_be_an_active_option_from_the_admin_list()
    {
        var repo = new AcquisitionChannelServiceTests.FakeChannels();
        repo.Add(AcquisitionChannelOption.Create(AcquisitionChannel.Friend, "Arkadaş", 10));
        repo.Add(AcquisitionChannelOption.Create("Instagram", "Instagram", 20));
        repo.Add(AcquisitionChannelOption.Create(AcquisitionChannel.Radio, "Radyo", 30, isActive: false));
        _channels = repo;

        RegisterCommand With(string channel) => new("Ali Veli", "ali@example.com", "0555 123 45 67", "sifre1234", channel, null, null);
        await Assert.ThrowsAsync<AppException>(() => Service().StartAsync(With(AcquisitionChannel.Radio)));   // pasif
        await Assert.ThrowsAsync<AppException>(() => Service().StartAsync(With("Yok")));                       // listede yok
        await Assert.ThrowsAsync<AppException>(() => Service().StartAsync(With("")));                          // seçilmedi

        // Yönetimden eklenen seçenek kaydedilir.
        await Service().ConfirmAsync((await Service().StartAsync(With("Instagram"))).Id, LastCode);
        Assert.Equal("Instagram", Assert.Single(_customers.Items).AcquisitionChannel);
    }

    [Fact]
    public async Task Same_email_again_updates_the_unconfirmed_member()
    {
        await Service().StartAsync(Form());
        await Service().StartAsync(new RegisterCommand("Ali Yeni", "ali@example.com", "0555 999 88 77", "yenisifre1",
            AcquisitionChannel.Other, null, null));
        var c = Assert.Single(_customers.Items);
        Assert.Equal("Ali Yeni", c.FullName);
        Assert.Equal("5559998877", c.Phone.Value);
        Assert.Equal("hash:yenisifre1", c.PasswordHash);
        Assert.Null(c.BirthDate);
        Assert.False(c.IsEmailConfirmed);

        await Service().ConfirmAsync((await Service().StartAsync(Form())).Id, LastCode);
        Assert.True(Assert.Single(_customers.Items).IsEmailConfirmed);
    }

    [Fact]
    public async Task Mistyped_email_does_not_block_the_phone()
    {
        await Service().StartAsync(Form("ali@exmple.com")); // yanlış yazılmış adres, kod hiç girilmedi
        await Service().ConfirmAsync((await Service().StartAsync(Form("ali@example.com"))).Id, LastCode);
        Assert.Equal(2, _customers.Items.Count);
        Assert.Equal("ali@example.com", Assert.Single(_customers.Items, c => c.IsEmailConfirmed).Email.Value);
    }

    [Fact]
    public async Task Email_of_a_confirmed_member_is_rejected()
    {
        await Service().ConfirmAsync((await Service().StartAsync(Form())).Id, LastCode);
        await Assert.ThrowsAsync<AppException>(() => Service().StartAsync(Form()));
    }

    [Fact]
    public async Task Unconfirmed_member_cannot_sign_in_and_gets_a_new_code()
    {
        await Service().StartAsync(Form());
        var accounts = new AccountService(_customers, new Hasher(), new UnitOfWork());
        var ex = await Assert.ThrowsAsync<EmailNotConfirmedException>(() => accounts.AuthenticateAsync("ali@example.com", "sifre1234"));

        var resumed = await Service().ResumeAsync(ex.CustomerId);
        Assert.Equal(2, _mail.Sent.Count);
        await Service().ConfirmAsync(resumed.Id, LastCode);
        Assert.NotNull(await accounts.AuthenticateAsync("ali@example.com", "sifre1234"));
        Assert.Single(_customers.Items);
    }

    [Fact]
    public async Task Failed_email_does_not_create_a_member()
    {
        _mail.Fail = true;
        await Assert.ThrowsAsync<AppException>(() => Service().StartAsync(Form()));
        Assert.Empty(_customers.Items);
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
        Assert.False(Assert.Single(_customers.Items).IsEmailConfirmed);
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
        var code = LastCode;
        // Kod beklerken aynı adres başka yoldan onaylandı (ör. yeniden gönderilen kodla).
        await Service().ConfirmAsync((await Service().ResendAsync(p.Id)).Id, LastCode);
        await Assert.ThrowsAsync<AppException>(() => Service().ConfirmAsync(p.Id, code));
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

    private void UseSms() => Use(PasswordResetMethod.Sms);

    private void Use(PasswordResetMethod method)
    {
        var s = PasswordResetSettings.CreateDefault();
        s.UpdateRegistrationCodeMethod(method, "test");
        _settings.Settings = s;
    }

    [Fact]
    public async Task Code_goes_by_whatsapp_when_admin_chose_whatsapp()
    {
        Use(PasswordResetMethod.WhatsApp);
        var p = await Service().StartAsync(Form());
        Assert.Empty(_mail.Sent);
        Assert.Empty(_sms.Sent);
        var (to, code) = Assert.Single(_whatsApp.Sent);
        Assert.Equal("5551234567", to);
        Assert.Matches(@"^\d{6}$", code);
        Assert.Equal(PasswordResetMethod.WhatsApp, p.Method);
        Assert.Equal("0555 *** ** 67", p.SentTo);

        await Service().ConfirmAsync(p.Id, code);
        Assert.True(Assert.Single(_customers.Items).IsEmailConfirmed);
    }

    [Fact]
    public async Task Whatsapp_and_sms_codes_share_the_per_phone_limit()
    {
        UseSms();
        for (var i = 0; i < PendingRegistration.MaxCodesPerWindow - 1; i++) await Service().StartAsync(Form($"a{i}@example.com"));
        Use(PasswordResetMethod.WhatsApp);
        await Service().StartAsync(Form("w@example.com"));
        var ex = await Assert.ThrowsAsync<AppException>(() => Service().StartAsync(Form("son@example.com")));
        Assert.Contains("telefon", ex.Message);
        Assert.Single(_whatsApp.Sent);
    }

    [Fact]
    public async Task Failed_whatsapp_falls_back_to_email_and_tells_the_person()
    {
        Use(PasswordResetMethod.WhatsApp);
        _whatsApp.Fail = true;
        var p = await Service().StartAsync(Form());
        Assert.Equal(PasswordResetMethod.Email, p.Method);
        Assert.Equal("ali@example.com", p.SentTo);
        Assert.True(p.WhatsAppFailed);
        Assert.True((await Service().GetAsync(p.Id))!.WhatsAppFailed);  // kod ekranı yenilenince de görünür
        Assert.Equal("ali@example.com", Assert.Single(_mail.Sent).To);

        await Service().ConfirmAsync(p.Id, LastCode);
        Assert.True(Assert.Single(_customers.Items).IsEmailConfirmed);
    }

    [Fact]
    public async Task Whatsapp_and_email_both_failing_is_reported()
    {
        Use(PasswordResetMethod.WhatsApp);
        _whatsApp.Fail = true;
        _mail.Fail = true;
        var ex = await Assert.ThrowsAsync<AppException>(() => Service().StartAsync(Form()));
        Assert.Contains("WhatsApp", ex.Message);
        Assert.Empty(_customers.Items);
        Assert.All(_pending.Items, x => Assert.False(x.IsUsable(DateTime.UtcNow)));
    }

    [Fact]
    public async Task Person_can_ask_the_whatsapp_code_by_email()
    {
        Use(PasswordResetMethod.WhatsApp);
        var p = await Service().StartAsync(Form());
        var whatsAppCode = _whatsApp.Sent[^1].Code;
        Assert.False(p.WhatsAppFailed);

        var byEmail = await Service().ResendAsync(p.Id, byEmail: true);
        Assert.Equal(PasswordResetMethod.Email, byEmail.Method);
        Assert.Equal("ali@example.com", byEmail.SentTo);
        Assert.False(byEmail.WhatsAppFailed);
        Assert.Single(_whatsApp.Sent);
        await Assert.ThrowsAsync<AppException>(() => Service().ConfirmAsync(p.Id, whatsAppCode)); // eski kod geçersiz
        await Service().ConfirmAsync(byEmail.Id, LastCode);
        Assert.True(Assert.Single(_customers.Items).IsEmailConfirmed);
    }

    [Fact]
    public void Password_reset_never_uses_whatsapp()
    {
        var s = PasswordResetSettings.CreateDefault();
        s.Update(true, true, "test");
        Assert.False(s.IsEnabled(PasswordResetMethod.WhatsApp));
    }

    [Fact]
    public async Task Code_goes_by_sms_when_admin_chose_sms()
    {
        UseSms();
        var p = await Service().StartAsync(Form());
        Assert.Empty(_mail.Sent);
        var (to, text) = Assert.Single(_sms.Sent);
        Assert.Equal("5551234567", to);
        Assert.Equal(PasswordResetMethod.Sms, p.Method);
        Assert.Equal("0555 *** ** 67", p.SentTo);

        var code = Regex.Match(text, @"\b\d{6}\b").Value;
        await Service().ConfirmAsync(p.Id, code);
        Assert.True(Assert.Single(_customers.Items).IsEmailConfirmed);
    }

    [Fact]
    public async Task Resend_uses_the_current_setting()
    {
        var p = await Service().StartAsync(Form());
        Assert.Equal(PasswordResetMethod.Email, p.Method);
        Assert.Equal("ali@example.com", p.SentTo);

        UseSms();
        var renewed = await Service().ResendAsync(p.Id);
        Assert.Equal(PasswordResetMethod.Sms, renewed.Method);
        Assert.Single(_sms.Sent);
    }

    [Fact]
    public async Task Sms_codes_per_phone_are_limited_across_emails()
    {
        UseSms();
        for (var i = 0; i < PendingRegistration.MaxCodesPerWindow; i++) await Service().StartAsync(Form($"a{i}@example.com"));
        var ex = await Assert.ThrowsAsync<AppException>(() => Service().StartAsync(Form("son@example.com")));
        Assert.Contains("telefon", ex.Message);
        Assert.Equal(PendingRegistration.MaxCodesPerWindow, _sms.Sent.Count);
    }

    [Fact]
    public async Task Failed_sms_is_reported()
    {
        UseSms();
        _sms.Fail = true;
        var ex = await Assert.ThrowsAsync<AppException>(() => Service().StartAsync(Form()));
        Assert.Contains("SMS", ex.Message);
        Assert.Empty(_customers.Items);
    }

    private sealed class Sms : ISmsSender
    {
        public readonly List<(string To, string Text)> Sent = [];
        public bool Fail;
        public bool IsSimulation => true;
        public string ProviderName => "test";
        public Task<SendResult> SendAsync(string phoneNumber, string message, CancellationToken ct = default)
        {
            if (Fail) return Task.FromResult(SendResult.Fail("SMS hatası"));
            Sent.Add((phoneNumber, message));
            return Task.FromResult(SendResult.Ok());
        }
    }

    private sealed class WhatsApp : IWhatsAppSender
    {
        public readonly List<(string To, string Code)> Sent = [];
        public bool Fail;
        public bool IsSimulation => true;
        public string ProviderName => "test";
        public Task<SendResult> SendCodeAsync(string phoneNumber, string code, CancellationToken ct = default)
        {
            if (Fail) return Task.FromResult(SendResult.Fail("WhatsApp 131026"));
            Sent.Add((phoneNumber, code));
            return Task.FromResult(SendResult.Ok());
        }
    }

    private sealed class ResetSettings : IPasswordResetRepository
    {
        public PasswordResetSettings? Settings;
        public Task<PasswordResetSettings?> GetSettingsAsync(CancellationToken ct = default) => Task.FromResult(Settings);
        public void AddSettings(PasswordResetSettings settings) => Settings = settings;
        public Task<PasswordResetRequest?> GetBySecretHashAsync(string secretHash, CancellationToken ct = default) => Task.FromResult<PasswordResetRequest?>(null);
        public Task<IReadOnlyList<PasswordResetRequest>> ListOpenAsync(Guid customerId, DateTime now, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<PasswordResetRequest>>([]);
        public Task<int> CountSinceAsync(Guid customerId, DateTime since, CancellationToken ct = default) => Task.FromResult(0);
        public void Add(PasswordResetRequest request) { }
    }

    private sealed class Pendings : IPendingRegistrationRepository
    {
        public readonly List<PendingRegistration> Items = [];
        public Task<PendingRegistration?> GetAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Items.FirstOrDefault(p => p.Id == id));
        public Task<IReadOnlyList<PendingRegistration>> ListByEmailAsync(string email, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<PendingRegistration>>(Items.Where(p => p.Email == email).ToList());
        public Task<int> CountSmsSinceAsync(string phone, DateTime since, CancellationToken ct = default) =>
            Task.FromResult(Items.Count(p => p.Phone == phone && p.CodeMethod != PasswordResetMethod.Email && p.CreatedAt >= since));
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
        public Task<bool> PhoneExistsAsync(PhoneNumber phone, Guid? exceptCustomerId = null, CancellationToken ct = default) => Task.FromResult(Items.Any(c => c.Phone == phone && !c.IsDeleted && c.IsEmailConfirmed && c.Id != exceptCustomerId));
        public Task<IReadOnlyList<Customer>> ListByPhoneAsync(PhoneNumber phone, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Customer>>(Items.Where(c => c.Phone == phone && !c.IsDeleted).OrderBy(c => !c.IsEmailConfirmed).ToList());
        public Task<Customer?> GetByReferralCodeAsync(string referralCode, CancellationToken ct = default) =>
            Task.FromResult(Items.FirstOrDefault(c => c.ReferralCode == referralCode));
        public Task<bool> ReferralCodeExistsAsync(string referralCode, CancellationToken ct = default) => Task.FromResult(false);
        public Task<int> CountReferredAsync(Guid referrerId, CancellationToken ct = default) => Task.FromResult(0);
        public Task<IReadOnlyList<Customer>> ListUnconfirmedRegisteredAsync(DateTime fromUtc, DateTime toUtc, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Customer>>([]);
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
