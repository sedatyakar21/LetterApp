using MektupApp.Application.Abstractions;
using MektupApp.Application.Customers;
using MektupApp.Domain.Customers;
using Microsoft.Extensions.Logging.Abstractions;

namespace MektupApp.Web.Tests;

/// <summary>Hesabını silip aynı bilgilerle yeniden üye olan kişi eski hesabına bağlanır.</summary>
public class ReturningMemberTests
{
    private readonly Fingerprints _store = new();
    private readonly Customers _customers = new();
    private readonly DateTime _now = DateTime.UtcNow;

    private DeletedAccountFingerprints Service(string key = "test-key") =>
        new(_store, new AccountDeletionOptions { FingerprintKey = key, FingerprintRetentionDays = 730 });

    private ReturningMemberHandler Handler() => new(_customers, Service(), new UnitOfWork(), NullLogger<ReturningMemberHandler>.Instance);

    private Customer Add(string email, string phone, string? google = null)
    {
        var c = google is null
            ? Customer.Register("Ayşe Yılmaz", new Email(email), new PhoneNumber(phone), "hash")
            : Customer.RegisterWithGoogle("Ayşe Yılmaz", new Email(email), new PhoneNumber(phone), google);
        _customers.Items.Add(c);
        return c;
    }

    private Customer Delete(Customer c)
    {
        Service().Remember(c, _now);
        c.DeleteAccount(_now);
        return c;
    }

    [Fact]
    public void Hashes_do_not_contain_personal_data_and_depend_on_the_key()
    {
        var a = Service().Compute("ayse@example.com", "5551234567", "google-sub");
        Assert.Equal(3, a.Count);
        Assert.All(a, x => Assert.Equal(64, x.Hash.Length));
        Assert.DoesNotContain(a, x => x.Hash.Contains("ayse") || x.Hash.Contains("5551234567"));
        Assert.NotEqual(a[0].Hash, Service("other-key").Compute("ayse@example.com", null, null)[0].Hash);
        // Gmail noktası / +etiket aynı kişi sayılır.
        Assert.Equal(Service().Compute("a.yse+x@gmail.com", null, null)[0].Hash, Service().Compute("ayse@googlemail.com", null, null)[0].Hash);
    }

    [Fact]
    public async Task Same_email_after_deletion_links_to_old_account()
    {
        var old = Delete(Add("ayse@example.com", "05551234567"));
        Assert.Equal(2, _store.Items.Count); // e-posta + telefon; kişisel bilgi yok

        var again = Add("ayse@example.com", "05559990000");
        await Handler().HandleAsync(new CustomerRegistered(again.Id), CancellationToken.None);

        Assert.Equal(old.Id, again.PreviousCustomerId);
    }

    [Fact]
    public async Task Same_phone_or_google_account_also_links()
    {
        var byPhone = Delete(Add("eski@example.com", "05551234567"));
        var phoneAgain = Add("yeni@example.com", "05551234567");
        await Handler().HandleAsync(new CustomerRegistered(phoneAgain.Id), CancellationToken.None);
        Assert.Equal(byPhone.Id, phoneAgain.PreviousCustomerId);

        var byGoogle = Delete(Add("g1@example.com", "05552223344", google: "sub-1"));
        var googleAgain = Add("g2@example.com", "05553334455", google: "sub-1");
        await Handler().HandleAsync(new CustomerRegistered(googleAgain.Id), CancellationToken.None);
        Assert.Equal(byGoogle.Id, googleAgain.PreviousCustomerId);
    }

    [Fact]
    public async Task Different_person_or_expired_fingerprint_is_not_linked()
    {
        Delete(Add("ayse@example.com", "05551234567"));
        var other = Add("baska@example.com", "05557778899");
        await Handler().HandleAsync(new CustomerRegistered(other.Id), CancellationToken.None);
        Assert.Null(other.PreviousCustomerId);

        _store.ExpireAll();
        var late = Add("ayse@example.com", "05551234567");
        await Handler().HandleAsync(new CustomerRegistered(late.Id), CancellationToken.None);
        Assert.Null(late.PreviousCustomerId);
        Assert.Empty(_store.Items); // süresi dolanlar temizlendi
    }

    [Fact]
    public async Task Links_to_most_recently_deleted_account()
    {
        var first = Delete(Add("ayse@example.com", "05551234567"));
        var second = Add("ayse@example.com", "05551234567");
        await Handler().HandleAsync(new CustomerRegistered(second.Id), CancellationToken.None);
        Assert.Equal(first.Id, second.PreviousCustomerId);
        _store.Shift(TimeSpan.FromMinutes(-1)); // ilk silme daha önce
        Delete(second);

        var third = Add("ayse@example.com", "05551234567");
        await Handler().HandleAsync(new CustomerRegistered(third.Id), CancellationToken.None);
        Assert.Equal(second.Id, third.PreviousCustomerId);
    }

    private sealed class Fingerprints : IDeletedAccountFingerprintRepository
    {
        public readonly List<DeletedAccountFingerprint> Items = [];

        public Task<IReadOnlyList<DeletedAccountFingerprint>> FindAsync(IReadOnlyCollection<string> hashes, DateTime now, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<DeletedAccountFingerprint>>(Items.Where(f => hashes.Contains(f.Hash) && f.ExpiresAt > now).ToList());

        public void Add(DeletedAccountFingerprint fingerprint) => Items.Add(fingerprint);

        public Task<int> PurgeExpiredAsync(DateTime now, CancellationToken ct = default) =>
            Task.FromResult(Items.RemoveAll(f => f.ExpiresAt <= now));

        public void ExpireAll()
        {
            foreach (var f in Items) Set(f, nameof(f.ExpiresAt), DateTime.UtcNow.AddSeconds(-1));
        }

        public void Shift(TimeSpan by)
        {
            foreach (var f in Items) Set(f, nameof(f.CreatedAt), f.CreatedAt + by);
        }

        private static void Set(DeletedAccountFingerprint f, string property, DateTime value) =>
            typeof(DeletedAccountFingerprint).GetProperty(property)!.SetValue(f, value);
    }

    private sealed class Customers : ICustomerRepository
    {
        public readonly List<Customer> Items = [];
        public Task<Customer?> GetAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Items.FirstOrDefault(c => c.Id == id));
        public Task<Customer?> GetByEmailAsync(Email email, CancellationToken ct = default) => Task.FromResult(Items.FirstOrDefault(c => c.Email == email));
        public Task<Customer?> GetByGoogleSubjectAsync(string googleSubject, CancellationToken ct = default) =>
            Task.FromResult(Items.FirstOrDefault(c => c.GoogleSubject == googleSubject));
        public Task<bool> EmailExistsAsync(Email email, CancellationToken ct = default) => Task.FromResult(Items.Any(c => c.Email == email));
        public Task<bool> PhoneExistsAsync(PhoneNumber phone, Guid? exceptCustomerId = null, CancellationToken ct = default) => Task.FromResult(false);
        public Task<IReadOnlyList<Customer>> ListByPhoneAsync(PhoneNumber phone, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Customer>>([]);
        public Task<Customer?> GetByReferralCodeAsync(string referralCode, CancellationToken ct = default) => Task.FromResult<Customer?>(null);
        public Task<bool> ReferralCodeExistsAsync(string referralCode, CancellationToken ct = default) => Task.FromResult(false);
        public Task<int> CountReferredAsync(Guid referrerId, CancellationToken ct = default) => Task.FromResult(0);
        public Task<IReadOnlyList<Customer>> ListUnconfirmedRegisteredAsync(DateTime fromUtc, DateTime toUtc, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Customer>>([]);
        public void Add(Customer customer) => Items.Add(customer);
    }

    private sealed class UnitOfWork : IUnitOfWork
    {
        public Task<int> SaveChangesAsync(CancellationToken ct = default) => Task.FromResult(0);
    }
}
