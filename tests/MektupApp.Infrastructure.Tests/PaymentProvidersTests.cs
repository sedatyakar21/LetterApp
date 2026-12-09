using MektupApp.Application.Abstractions;
using MektupApp.Domain.Payments;
using MektupApp.Infrastructure.Payments;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace MektupApp.Infrastructure.Tests;

/// <summary>
/// Yönetimden seçilen ödeme sağlayıcısı: yeni ödemeler seçilenle başlar, başlamış ödemeler ve iadeler
/// ödemeyi alan sağlayıcıyla yürür; seçilenin bilgileri kaldırılırsa varsayılana düşülür.
/// </summary>
public class PaymentProvidersTests
{
    private sealed class FakeSettings : IPaymentProviderSettingsRepository
    {
        public PaymentProviderSettings? Stored { get; private set; }
        public Task<PaymentProviderSettings?> GetAsync(CancellationToken ct = default) => Task.FromResult(Stored);
        public void Add(PaymentProviderSettings settings) => Stored = settings;
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public int Saves { get; private set; }
        public Task<int> SaveChangesAsync(CancellationToken ct = default) => Task.FromResult(++Saves);
    }

    private static readonly PaymentOptions Options = new()
    {
        Provider = "Simulation",
        Garanti = new GarantiOptions { MerchantId = "7000679", TerminalId = "30691297", ProvisionPassword = "x", StoreKey = "y" }
    };

    private static (PaymentProviders Providers, PaymentProviderSelection Selection, FakeSettings Settings, FakeUnitOfWork Uow) Create(
        PaymentProviderSelection? selection = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddSingleton(Microsoft.Extensions.Options.Options.Create(Options));
        services.AddSingleton<SimulatedPaymentProvider>();
        services.AddTransient(sp => new GarantiPaymentProvider(new HttpClient(),
            sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<PaymentOptions>>(), NullLogger<GarantiPaymentProvider>.Instance));
        var sp = services.BuildServiceProvider();

        var catalog = new PaymentProviderCatalog(
        [
            (PaymentProviderCatalog.Garanti, typeof(GarantiPaymentProvider)),
            (PaymentProviderCatalog.Simulation, typeof(SimulatedPaymentProvider))
        ], PaymentProviderCatalog.Simulation);
        selection ??= new PaymentProviderSelection();
        var settings = new FakeSettings();
        var uow = new FakeUnitOfWork();
        return (new PaymentProviders(sp, catalog, selection, settings, uow, NullLogger<PaymentProviders>.Instance), selection, settings, uow);
    }

    [Fact]
    public void Without_a_selection_the_configured_default_is_active()
    {
        var (providers, _, _, _) = Create();
        Assert.IsType<SimulatedPaymentProvider>(providers.Active);
    }

    [Fact]
    public async Task Selecting_a_provider_persists_it_and_affects_new_requests()
    {
        var (providers, selection, settings, uow) = Create();
        await providers.SelectAsync("garanti", "admin@example.test");

        Assert.Equal(PaymentProviderCatalog.Garanti, settings.Stored!.ActiveProvider);   // anahtar normalize edilir
        Assert.Equal("admin@example.test", settings.Stored.UpdatedBy);
        Assert.Equal(1, uow.Saves);
        Assert.IsType<GarantiPaymentProvider>(providers.Active);

        // Aynı sunucudaki sonraki istekler (yeni kapsam) de seçimi görür.
        var (next, _, _, _) = Create(selection);
        Assert.IsType<GarantiPaymentProvider>(next.Active);

        var dto = await next.GetSelectionAsync();
        Assert.Equal(PaymentProviderCatalog.Garanti, dto.ActiveKey);
        Assert.Equal(["Garanti", "Simulation"], dto.Available.Select(a => a.Key));
        Assert.Null(dto.Warning);
    }

    [Fact]
    public async Task Unknown_or_unconfigured_provider_cannot_be_selected()
    {
        var (providers, _, settings, uow) = Create();
        await Assert.ThrowsAsync<AppException>(() => providers.SelectAsync("Iyzico", "admin"));
        Assert.Null(settings.Stored);
        Assert.Equal(0, uow.Saves);
    }

    [Fact]
    public async Task Selection_whose_credentials_were_removed_falls_back_to_default_with_warning()
    {
        var selection = new PaymentProviderSelection();
        selection.Set(new PaymentProviderSelection.Snapshot("Iyzico", DateTime.UtcNow, "admin"));
        var (providers, _, _, _) = Create(selection);

        Assert.IsType<SimulatedPaymentProvider>(providers.Active);
        var dto = await providers.GetSelectionAsync();
        Assert.Equal(PaymentProviderCatalog.Simulation, dto.ActiveKey);
        Assert.Contains("Iyzico", dto.Warning);
    }

    [Fact]
    public void Payments_are_routed_to_the_provider_that_took_them()
    {
        var selection = new PaymentProviderSelection();
        selection.Set(new PaymentProviderSelection.Snapshot("Simulation", DateTime.UtcNow, "admin"));
        var (providers, _, _, _) = Create(selection);

        // Aktif simülasyon olsa da Garanti ile başlamış ödeme Garanti'ye gider.
        Assert.IsType<GarantiPaymentProvider>(providers.ForPayment("Garanti BBVA"));
        Assert.IsType<SimulatedPaymentProvider>(providers.ForPayment("Simülasyon"));
        Assert.Null(providers.ForPayment("iyzico"));         // bilgileri tanımlı değil
        Assert.Null(providers.ForPayment(BankTransferSettings.ProviderName));
        Assert.Null(providers.Get("PayTR"));
    }
}
