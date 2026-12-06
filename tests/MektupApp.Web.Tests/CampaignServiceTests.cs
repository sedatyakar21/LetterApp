using MektupApp.Application.Abstractions;
using MektupApp.Application.Campaigns;
using MektupApp.Domain.Campaigns;

namespace MektupApp.Web.Tests;

/// <summary>Üyeye özel indirimler: yalnızca o üyeye, kampanya listelerinin en önünde gösterilir.</summary>
public class CampaignServiceTests
{
    private static readonly DateOnly Today = TurkeyCalendar.Today;
    private readonly Repo _repo = new();
    private readonly Guid _ali = Guid.NewGuid();
    private readonly Guid _ayse = Guid.NewGuid();

    private CampaignService Service() => new(_repo, null!, new UnitOfWork(), null!);

    private Campaign Add(string title, CampaignAudience audience = CampaignAudience.Everyone, Guid? target = null,
        int sortOrder = 0, int? usageLimit = null, bool publish = true)
    {
        var c = Campaign.Create(title, "Özet", "", Today.AddDays(-1), Today.AddDays(10));
        c.SetDiscount(CampaignDiscountType.Percentage, 10, null);
        c.SetAudience(audience, null, usageLimit, target);
        c.SetSortOrder(sortOrder);
        if (publish) c.Publish();
        _repo.Items.Add(c);
        return c;
    }

    [Fact]
    public async Task Personal_discount_is_listed_first_only_for_its_member()
    {
        Add("Herkese 1", sortOrder: 0);
        Add("Herkese 2", sortOrder: 1);
        Add("Ali'ye özel", CampaignAudience.SpecificCustomer, _ali, sortOrder: 50);
        Add("Ayşe'ye özel", CampaignAudience.SpecificCustomer, _ayse);

        var forAli = await Service().ListCurrentAsync(_ali);
        Assert.Equal(["Ali'ye özel", "Herkese 1", "Herkese 2"], forAli.Select(c => c.Title));

        var forAliHome = await Service().ListActiveAsync(_ali);
        Assert.Equal("Ali'ye özel", forAliHome[0].Title);

        var forVisitor = await Service().ListCurrentAsync(null);
        Assert.Equal(["Herkese 1", "Herkese 2"], forVisitor.Select(c => c.Title));
    }

    [Fact]
    public async Task Used_up_or_unpublished_personal_discount_is_not_listed()
    {
        var used = Add("Kullanıldı", CampaignAudience.SpecificCustomer, _ali, usageLimit: 1);
        Add("Taslak", CampaignAudience.SpecificCustomer, _ali, publish: false);
        _repo.Uses.Add(new CampaignUse(used.Id, Today));

        Assert.Empty(await Service().ListCurrentAsync(_ali));
    }

    [Fact]
    public async Task Personal_campaign_page_opens_only_for_its_member()
    {
        var c = Add("Ali'ye özel", CampaignAudience.SpecificCustomer, _ali);

        Assert.NotNull(await Service().GetBySlugAsync(c.Slug, includeDrafts: false, _ali));
        Assert.Null(await Service().GetBySlugAsync(c.Slug, includeDrafts: false, _ayse));
        Assert.Null(await Service().GetBySlugAsync(c.Slug, includeDrafts: false));
    }

    [Fact]
    public async Task Mobile_app_offer_is_the_first_public_active_app_only_campaign()
    {
        Assert.Null(await Service().GetMobileAppOfferAsync());

        Add("Herkese");                                                     // uygulamaya özel değil
        Add("Ali'ye özel", CampaignAudience.SpecificCustomer, _ali).SetMobileAppOnly(true); // gizli
        Add("Taslak", publish: false).SetMobileAppOnly(true);
        var app = Add("Uygulamadan yaz", sortOrder: 2);
        app.SetMobileAppOnly(true);
        app.SetDiscount(CampaignDiscountType.Percentage, 20, null);
        Add("Sonraki", sortOrder: 5).SetMobileAppOnly(true);

        var offer = await Service().GetMobileAppOfferAsync();
        Assert.NotNull(offer);
        Assert.Equal("Uygulamadan yaz", offer.Title);
        Assert.Equal("%20 indirim", offer.Headline);
    }

    [Theory]
    [InlineData(CampaignDiscountType.Percentage, 12.5, "%12,5 indirim")]
    [InlineData(CampaignDiscountType.FixedAmount, 50, "50 ₺ indirim")]
    [InlineData(CampaignDiscountType.FreeScent, 0, "ücretsiz koku")]
    public void Offer_headline_reads_naturally(CampaignDiscountType type, decimal value, string expected) =>
        Assert.Equal(expected, CampaignService.OfferHeadline(type, value));

    private sealed class Repo : ICampaignRepository
    {
        public readonly List<Campaign> Items = [];
        public readonly List<CampaignUse> Uses = [];

        public Task<Campaign?> GetAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Items.FirstOrDefault(c => c.Id == id));
        public Task<Campaign?> GetBySlugAsync(string slug, CancellationToken ct = default) => Task.FromResult(Items.FirstOrDefault(c => c.Slug == slug));
        public Task<bool> SlugExistsAsync(string slug, Guid? exceptId, CancellationToken ct = default) =>
            Task.FromResult(Items.Any(c => c.Slug == slug && c.Id != exceptId));
        public Task<IReadOnlyList<Campaign>> ListCurrentAsync(DateOnly today, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Campaign>>(Items.Where(c => c.IsPublished && (c.EndDate is null || c.EndDate >= today)).ToList());
        public Task<IReadOnlyList<Campaign>> ListEndedAsync(DateOnly today, int maxCount, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Campaign>>([]);
        public Task<IReadOnlyList<Campaign>> ListAllAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Campaign>>(Items);
        public Task<IReadOnlyList<Campaign>> ListForCustomerAsync(Guid customerId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Campaign>>(Items.Where(c => c.TargetCustomerId == customerId).ToList());
        public Task<IReadOnlyList<CampaignUse>> ListUsesAsync(Guid customerId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<CampaignUse>>(Uses);
        public void Add(Campaign campaign) => Items.Add(campaign);
        public void Remove(Campaign campaign) => Items.Remove(campaign);
    }

    private sealed class UnitOfWork : IUnitOfWork
    {
        public Task<int> SaveChangesAsync(CancellationToken ct = default) => Task.FromResult(0);
    }
}
