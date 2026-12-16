using MektupApp.Application.Abstractions;
using MektupApp.Application.Customers;
using MektupApp.Domain.Customers;

namespace MektupApp.Web.Tests;

/// <summary>Hesabım → şifre değiştirme / (Google hesabında) şifre belirleme.</summary>
public class ChangePasswordTests
{
    private readonly Customers _customers = new();
    private readonly Customer _ali = Customer.Register("Ali Veli", new Email("ali@example.com"), new PhoneNumber("05551234567"), "hash:sifre123");
    private readonly Customer _google = Customer.RegisterWithGoogle("Ayşe Kaya", new Email("ayse@gmail.com"), new PhoneNumber("05559876543"), "google-sub-1");

    public ChangePasswordTests()
    {
        _customers.Items.Add(_ali);
        _customers.Items.Add(_google);
    }

    private AccountService Service() => new(_customers, new Hasher(), new UnitOfWork());

    [Fact]
    public async Task Changes_password_after_verifying_current_and_ends_older_sessions()
    {
        var signedInBefore = DateTimeOffset.UtcNow.AddMinutes(-5);
        var auth = await Service().ChangePasswordAsync(_ali.Id, "sifre123", "yeniSifre99", "yeniSifre99");

        Assert.Equal(_ali.Id, auth.Id);
        Assert.Equal("hash:yeniSifre99", _ali.PasswordHash);
        var access = await Service().GetAccessAsync(_ali.Id);
        Assert.NotNull(access);
        // Değişimden önce açılmış oturumlar geçersiz; hemen ardından yeniden açılan (bu cihazın) oturumu geçerli.
        Assert.False(access.AllowsSessionFrom(signedInBefore));
        Assert.True(access.AllowsSessionFrom(DateTimeOffset.FromUnixTimeMilliseconds(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())));
        Assert.NotNull(await Service().AuthenticateAsync("ali@example.com", "yeniSifre99"));
        Assert.Null(await Service().AuthenticateAsync("ali@example.com", "sifre123"));
    }

    [Theory]
    [InlineData(null, "yeniSifre99", "yeniSifre99", "Mevcut şifreniz hatalı.")]
    [InlineData("yanlis", "yeniSifre99", "yeniSifre99", "Mevcut şifreniz hatalı.")]
    [InlineData("sifre123", "kisa", "kisa", "en az 8")]
    [InlineData("sifre123", "yeniSifre99", "baskaSifre99", "aynı değil")]
    [InlineData("sifre123", "sifre123", "sifre123", "mevcut şifrenizle aynı")]
    public async Task Rejects_invalid_requests_without_changing_anything(string? current, string next, string repeat, string message)
    {
        var ex = await Assert.ThrowsAsync<AppException>(() => Service().ChangePasswordAsync(_ali.Id, current, next, repeat));
        Assert.Contains(message, ex.Message);
        Assert.Equal("hash:sifre123", _ali.PasswordHash);
        Assert.Null(_ali.PasswordChangedAt);
    }

    [Fact]
    public async Task Google_account_sets_first_password_without_current_one()
    {
        Assert.False(_google.HasPassword);
        await Service().ChangePasswordAsync(_google.Id, null, "ilkSifrem1", null);

        Assert.True(_google.HasPassword);
        Assert.NotNull(await Service().AuthenticateAsync("ayse@gmail.com", "ilkSifrem1"));
        Assert.Equal("google-sub-1", _google.GoogleSubject); // Google bağlantısı sürer
    }

    [Theory]
    [InlineData("05551234567")]
    [InlineData("0555 123 45 67")]
    [InlineData("5551234567")]
    [InlineData("+90 555 123 45 67")]
    [InlineData(" ALI@example.com ")]
    public async Task Signs_in_with_email_or_registered_phone(string login)
    {
        var auth = await Service().AuthenticateAsync(login, "sifre123");
        Assert.Equal(_ali.Id, auth?.Id);
    }

    [Theory]
    [InlineData("05551234567", "yanlis")]
    [InlineData("05550000000", "sifre123")]
    [InlineData("12345", "sifre123")]
    [InlineData("", "sifre123")]
    public async Task Phone_sign_in_fails_for_wrong_password_or_unknown_number(string login, string password) =>
        Assert.Null(await Service().AuthenticateAsync(login, password));

    [Fact]
    public async Task Phone_sign_in_on_google_only_account_points_to_google_button()
    {
        var ex = await Assert.ThrowsAsync<AppException>(() => Service().AuthenticateAsync("05559876543", "herhangi"));
        Assert.Contains("Google", ex.Message);
    }

    private sealed class Customers : ICustomerRepository
    {
        public readonly List<Customer> Items = [];
        public Task<Customer?> GetAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Items.FirstOrDefault(c => c.Id == id));
        public Task<Customer?> GetByEmailAsync(Email email, CancellationToken ct = default) => Task.FromResult(Items.FirstOrDefault(c => c.Email == email));
        public Task<Customer?> GetByGoogleSubjectAsync(string googleSubject, CancellationToken ct = default) => Task.FromResult(Items.FirstOrDefault(c => c.GoogleSubject == googleSubject));
        public Task<bool> EmailExistsAsync(Email email, CancellationToken ct = default) => Task.FromResult(Items.Any(c => c.Email == email));
        public Task<bool> PhoneExistsAsync(PhoneNumber phone, Guid? exceptCustomerId = null, CancellationToken ct = default) => Task.FromResult(false);
        public Task<IReadOnlyList<Customer>> ListByPhoneAsync(PhoneNumber phone, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Customer>>(Items.Where(c => c.Phone == phone && !c.IsDeleted).OrderBy(c => !c.IsEmailConfirmed).ToList());
        public Task<Customer?> GetByReferralCodeAsync(string referralCode, CancellationToken ct = default) => Task.FromResult<Customer?>(null);
        public Task<bool> ReferralCodeExistsAsync(string referralCode, CancellationToken ct = default) => Task.FromResult(false);
        public Task<int> CountReferredAsync(Guid referrerId, CancellationToken ct = default) => Task.FromResult(0);
        public Task<IReadOnlyList<Customer>> ListUnconfirmedRegisteredAsync(DateTime fromUtc, DateTime toUtc, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Customer>>([]);
        public void Add(Customer customer) => Items.Add(customer);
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
