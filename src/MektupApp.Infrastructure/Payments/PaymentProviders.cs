using MektupApp.Application.Abstractions;
using MektupApp.Domain.Payments;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MektupApp.Infrastructure.Payments;

/// <summary>Bilgileri tanımlı (kullanılabilir) sağlayıcılar ve varsayılanı (appsettings → Payment:Provider).</summary>
public sealed class PaymentProviderCatalog(IReadOnlyList<(string Key, Type Type)> entries, string defaultKey)
{
    public const string Simulation = "Simulation";
    public const string PayTr = "PayTR";
    public const string PttAkilliEsnaf = "PttAkilliEsnaf";
    public const string Iyzico = "Iyzico";
    public const string Garanti = "Garanti";

    public IReadOnlyList<(string Key, Type Type)> Entries { get; } = entries;
    public string DefaultKey { get; } = defaultKey;

    public Type? TypeOf(string? key) =>
        key is null ? null : Entries.FirstOrDefault(e => e.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Type;

    public string? Normalize(string? key) =>
        key is null ? null : Entries.Select(e => e.Key).FirstOrDefault(k => k.Equals(key, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Yönetimden seçilen aktif sağlayıcının bellekteki kopyası (her istekte veritabanına gidilmez). Seçim değişince hemen,
/// başka sunucu örneklerinde yapılan değişiklik ise <see cref="PaymentProviderSelectionRefresher"/> ile en geç 1 dk'da güncellenir.
/// </summary>
public sealed class PaymentProviderSelection
{
    private volatile Snapshot? _current;

    public sealed record Snapshot(string ActiveKey, DateTime UpdatedAt, string? UpdatedBy);

    public Snapshot? Current => _current;

    public void Set(Snapshot? snapshot) => _current = snapshot;
}

public sealed class PaymentProviders(
    IServiceProvider services,
    PaymentProviderCatalog catalog,
    PaymentProviderSelection selection,
    IPaymentProviderSettingsRepository settings,
    IUnitOfWork unitOfWork,
    ILogger<PaymentProviders> logger) : IPaymentProviders
{
    private IPaymentProvider? _active;

    /// <summary>Kayıttaki seçim artık tanımlı değilse (bilgileri silindi) varsayılana düşülür.</summary>
    private string ActiveKey => catalog.Normalize(selection.Current?.ActiveKey) ?? catalog.DefaultKey;

    // İstek boyunca aynı sağlayıcı kullanılır (seçim istek ortasında değişse bile).
    public IPaymentProvider Active => _active ??= Resolve(catalog.TypeOf(ActiveKey)!);

    public IPaymentProvider? Get(string key) => catalog.TypeOf(key) is { } type ? Resolve(type) : null;

    public IPaymentProvider? ForPayment(string providerName)
    {
        if (Active.Name == providerName) return Active;
        foreach (var (_, type) in catalog.Entries)
            if (Resolve(type) is { } p && p.Name == providerName) return p;
        return null;
    }

    public Task<PaymentProviderSelectionDto> GetSelectionAsync(CancellationToken ct = default)
    {
        var current = selection.Current;
        var available = catalog.Entries.Select(e => Resolve(e.Type))
            .Select((p, i) => new PaymentProviderOption(catalog.Entries[i].Key, p.Name, p.EnvironmentLabel, p.IsSimulation))
            .ToList();
        string? warning = null;
        if (current is not null && catalog.Normalize(current.ActiveKey) is null)
            warning = $"Seçili sağlayıcının (\"{current.ActiveKey}\") bilgileri sunucuda tanımlı değil; varsayılan ({catalog.DefaultKey}) kullanılıyor.";
        return Task.FromResult(new PaymentProviderSelectionDto(ActiveKey, available, current?.UpdatedAt, current?.UpdatedBy, warning));
    }

    public async Task SelectAsync(string key, string updatedBy, CancellationToken ct = default)
    {
        var normalized = catalog.Normalize(key)
                         ?? throw new AppException("Bu ödeme sağlayıcısının bilgileri sunucuda tanımlı değil.");
        var s = await settings.GetAsync(ct);
        if (s is null) settings.Add(s = PaymentProviderSettings.Create(normalized, updatedBy));
        else s.Select(normalized, updatedBy);
        await unitOfWork.SaveChangesAsync(ct);

        selection.Set(new PaymentProviderSelection.Snapshot(s.ActiveProvider, s.UpdatedAt, s.UpdatedBy));
        _active = null;
        logger.LogWarning("Ödeme sağlayıcısı değiştirildi: {Key} ({By})", normalized, updatedBy);
    }

    private IPaymentProvider Resolve(Type type) => (IPaymentProvider)services.GetRequiredService(type);
}

/// <summary>Açılışta ve dakikada bir, aktif sağlayıcı seçimini veritabanından okur.</summary>
public sealed class PaymentProviderSelectionRefresher(
    IServiceScopeFactory scopes, PaymentProviderSelection selection, ILogger<PaymentProviderSelectionRefresher> logger)
    : BackgroundService
{
    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        // İlk istekten önce yüklensin: aksi halde açılışta kısa süre varsayılan sağlayıcı kullanılırdı.
        await LoadAsync(cancellationToken);
        await base.StartAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
            await LoadAsync(stoppingToken);
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var s = await scope.ServiceProvider.GetRequiredService<IPaymentProviderSettingsRepository>().GetAsync(ct);
            selection.Set(s is null ? null : new PaymentProviderSelection.Snapshot(s.ActiveProvider, s.UpdatedAt, s.UpdatedBy));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Ödeme sağlayıcısı seçimi okunamadı; önceki seçim kullanılmaya devam ediyor.");
        }
    }
}
