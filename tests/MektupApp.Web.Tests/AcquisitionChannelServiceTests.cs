using MektupApp.Application.Abstractions;
using MektupApp.Application.Customers;
using MektupApp.Domain.Common;
using MektupApp.Domain.Customers;

namespace MektupApp.Web.Tests;

/// <summary>"Bizi nereden duydunuz?" seçeneklerinin yönetimi.</summary>
public class AcquisitionChannelServiceTests
{
    private readonly FakeChannels _repo = new();
    private AcquisitionChannelService Service() => new(_repo, new NoUnitOfWork());

    public AcquisitionChannelServiceTests()
    {
        _repo.Add(AcquisitionChannelOption.Create(AcquisitionChannel.SocialMedia, "Sosyal medya", 10));
        _repo.Add(AcquisitionChannelOption.Create(AcquisitionChannel.Friend, "Arkadaş", 30));
    }

    [Fact]
    public async Task New_option_gets_a_key_from_its_name_and_appears_in_order()
    {
        await Service().CreateAsync(new("Televizyon / Gazete", 20, true));
        await Service().CreateAsync(new("Gizli", 5, false));

        var active = await Service().ListActiveAsync();
        Assert.Equal(["Sosyal medya", "Televizyon / Gazete", "Arkadaş"], active.Select(o => o.Name));
        Assert.Equal("TelevizyonGazete", active[1].Key);

        // Aynı ad tekrar eklenemez; adı farklı ama kodu çakışan seçenek numaralı kod alır.
        await Assert.ThrowsAsync<AppException>(() => Service().CreateAsync(new("televizyon / gazete", 1, true)));
        await Service().CreateAsync(new("Televizyon Gazete", 1, true));
        Assert.Contains(_repo.Items, o => o.Key == "TelevizyonGazete2");
    }

    [Theory]
    [InlineData("Instagram", "Instagram")]
    [InlineData("Çiçekçi Şükrü", "CicekciSukru")]
    [InlineData("2. el site", "S2elsite")]
    [InlineData("!!!", "Secenek")]
    public void Key_is_ascii_letters_and_digits(string name, string key) =>
        Assert.Equal(key, AcquisitionChannelOption.KeyFromName(name));

    [Fact]
    public async Task Friend_cannot_be_deactivated_or_deleted_but_can_be_renamed()
    {
        var friend = _repo.Items.Single(o => o.IsFriend);
        await Assert.ThrowsAsync<DomainException>(() => Service().SetActiveAsync(friend.Id, false));
        await Assert.ThrowsAsync<AppException>(() => Service().DeleteAsync(friend.Id));

        await Service().UpdateAsync(friend.Id, new("Arkadaş tavsiyesi", 30, true));
        Assert.Equal("Arkadaş tavsiyesi", friend.Name);
        Assert.Equal(AcquisitionChannel.Friend, friend.Key);
    }

    [Fact]
    public async Task Used_option_cannot_be_deleted_only_deactivated()
    {
        var social = _repo.Items.Single(o => o.Key == AcquisitionChannel.SocialMedia);
        _repo.UsedKeys.Add(social.Key);

        await Assert.ThrowsAsync<AppException>(() => Service().DeleteAsync(social.Id));
        await Service().SetActiveAsync(social.Id, false);
        Assert.DoesNotContain(await Service().ListActiveAsync(), o => o.Key == social.Key);
        Assert.Equal("Sosyal medya", (await Service().NamesAsync())[social.Key]);   // eski üyelerde ad görünmeye devam eder

        var id = await Service().CreateAsync(new("Kullanılmayan", 50, true));
        await Service().DeleteAsync(id);
        Assert.DoesNotContain(_repo.Items, o => o.Id == id);
    }

    // ---------------- sahteler ----------------

    internal sealed class FakeChannels : IAcquisitionChannelRepository
    {
        public readonly List<AcquisitionChannelOption> Items = [];
        public readonly HashSet<string> UsedKeys = [];
        public Task<IReadOnlyList<AcquisitionChannelOption>> ListAsync(bool activeOnly, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<AcquisitionChannelOption>>(Items.Where(o => !activeOnly || o.IsActive)
                .OrderBy(o => o.SortOrder).ThenBy(o => o.Name).ToList());
        public Task<AcquisitionChannelOption?> GetAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Items.FirstOrDefault(o => o.Id == id));
        public Task<AcquisitionChannelOption?> GetByKeyAsync(string key, CancellationToken ct = default) => Task.FromResult(Items.FirstOrDefault(o => o.Key == key));
        public Task<bool> IsUsedAsync(string key, CancellationToken ct = default) => Task.FromResult(UsedKeys.Contains(key));
        public Task<bool> NameExistsAsync(string name, Guid? exceptId, CancellationToken ct = default) =>
            Task.FromResult(Items.Any(o => string.Equals(o.Name, name, StringComparison.CurrentCultureIgnoreCase) && o.Id != exceptId));
        public void Add(AcquisitionChannelOption option) => Items.Add(option);
        public void Remove(AcquisitionChannelOption option) => Items.Remove(option);
    }

    private sealed class NoUnitOfWork : IUnitOfWork
    {
        public Task<int> SaveChangesAsync(CancellationToken ct = default) => Task.FromResult(0);
    }
}
