using MektupApp.Application.Abstractions;
using MektupApp.Application.Admin;
using MektupApp.Application.Loyalty;
using MektupApp.Application.Pricing;
using MektupApp.Domain.Loyalty;
using MektupApp.Domain.Customers;
using MektupApp.Domain.Letters;
using MektupApp.Domain.Payments;
using MektupApp.Infrastructure.Carriers;
using MektupApp.Infrastructure.Payments;
using MektupApp.Infrastructure.Persistence;
using MektupApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MektupApp.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config, string contentRoot)
    {
        services.AddScoped<DomainEventDispatcher>();
        var connectionString = config.GetConnectionString("Default")
            ?? throw new InvalidOperationException("'ConnectionStrings:Default' yapılandırılmamış.");
        services.AddDbContext<AppDbContext>(o => o.UseSqlServer(connectionString, sql =>
        {
            sql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName);
            sql.EnableRetryOnFailure(maxRetryCount: 5);
            // Letter, fotoğraf ve durum geçmişini otomatik yüklediği için JOIN patlamasını önle.
            sql.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery);
        }));
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<AppDbContext>());

        services.AddScoped<ILetterRepository, LetterRepository>();
        services.AddScoped<ICustomerRepository, CustomerRepository>();
        services.AddScoped<IPasswordResetRepository, PasswordResetRepository>();
        services.AddScoped<IContactChangeRepository, ContactChangeRepository>();
        services.AddScoped<IPendingRegistrationRepository, PendingRegistrationRepository>();
        services.AddScoped<MektupApp.Application.Customers.IAccountEraser, AccountEraser>();
        services.AddScoped<IDeletedAccountFingerprintRepository, DeletedAccountFingerprintRepository>();
        services.AddSingleton(config.GetSection(MektupApp.Application.Customers.AccountDeletionOptions.Section)
            .Get<MektupApp.Application.Customers.AccountDeletionOptions>() ?? new());
        services.AddScoped<MektupApp.Domain.Legal.ILegalDocumentRepository, LegalDocumentRepository>();
        services.AddScoped<MektupApp.Domain.Postcards.IPostcardRepository, PostcardRepository>();
        services.AddScoped<MektupApp.Domain.Scents.IScentRepository, ScentRepository>();
        services.AddScoped<MektupApp.Domain.Radio.IRadioStationRepository, RadioStationRepository>();
        services.AddScoped<MektupApp.Domain.Customers.IAcquisitionChannelRepository, AcquisitionChannelRepository>();
        services.AddScoped<MektupApp.Domain.Expenses.IExpenseRepository, ExpenseRepository>();
        services.AddScoped<MektupApp.Domain.Expenses.IExpenseCategoryRepository, ExpenseCategoryRepository>();
        services.AddScoped<MektupApp.Domain.Letters.IOrderConfirmationRepository, OrderConfirmationRepository>();
        services.AddScoped<MektupApp.Domain.Support.IContactMessageRepository, ContactMessageRepository>();
        services.AddScoped<MektupApp.Domain.Letters.ILetterColorRepository, LetterColorRepository>();
        services.AddScoped<IPricingSettingsRepository, PricingSettingsRepository>();
        services.AddScoped<MektupApp.Domain.Seo.ISeoSettingsRepository, SeoSettingsRepository>();
        services.AddScoped<IWeightSettingsRepository, WeightSettingsRepository>();
        services.AddScoped<ICarrierSettingsRepository, CarrierSettingsRepository>();
        services.AddScoped<IAdminQueries, AdminQueries>();
        services.AddScoped<MektupApp.Domain.Blog.IBlogPostRepository, BlogPostRepository>();
        services.AddScoped<MektupApp.Domain.Campaigns.ICampaignRepository, CampaignRepository>();
        services.AddScoped<MektupApp.Domain.Reviews.ICustomerReviewRepository, CustomerReviewRepository>();
        services.AddScoped<MektupApp.Domain.Reviews.IBlogCommentRepository, BlogCommentRepository>();
        services.AddScoped<ILoyaltyAccountRepository, LoyaltyAccountRepository>();
        services.AddScoped<ILoyaltySettingsRepository, LoyaltySettingsRepository>();
        services.AddScoped<MektupApp.Domain.Prisons.IPrisonRepository, PrisonRepository>();
        services.AddScoped<MektupApp.Domain.Counters.ILoveCounterRepository, LoveCounterRepository>();

        services.AddSingleton<IPasswordHasher, IdentityPasswordHasher>();
        AddNotifications(services, config);

        var uploads = Path.Combine(contentRoot, config["Storage:UploadsPath"] ?? "App_Data/uploads");
        services.AddSingleton<IFileStorage>(new LocalFileStorage(uploads));

        AddPostalCarrier(services, config);
        AddPaymentProvider(services, config);
        return services;
    }

    /// <summary>
    /// SMS: Netgsm bilgileri tanımlıysa Netgsm, değilse log'a yazan simülasyon.
    /// E-posta: SMTP sunucusu tanımlıysa SMTP, değilse simülasyon. Kuyruk her durumda arka planda işlenir.
    /// </summary>
    private static void AddNotifications(IServiceCollection services, IConfiguration config)
    {
        services.AddSingleton(config.GetSection(MektupApp.Application.Notifications.NotificationOptions.Section)
            .Get<MektupApp.Application.Notifications.NotificationOptions>() ?? new());
        services.AddScoped<MektupApp.Domain.Notifications.INotificationRepository, NotificationRepository>();
        services.AddScoped<MektupApp.Domain.Notifications.IPushDeviceRepository, PushDeviceRepository>();
        services.AddScoped<MektupApp.Domain.Notifications.IPushTemplateRepository, PushTemplateRepository>();
        services.AddScoped<MektupApp.Domain.Notifications.IEmailTemplateRepository, EmailTemplateRepository>();
        services.AddSingleton<MektupApp.Application.Notifications.IEmailTemplateOverrides, EmailTemplateOverrides>();

        var netgsmSection = config.GetSection(Notifications.NetgsmOptions.Section);
        services.Configure<Notifications.NetgsmOptions>(netgsmSection);
        var netgsm = netgsmSection.Get<Notifications.NetgsmOptions>() ?? new();
        if (netgsm.IsConfigured)
            services.AddHttpClient<ISmsSender, Notifications.NetgsmSmsSender>(c => c.Timeout = TimeSpan.FromSeconds(Math.Max(5, netgsm.TimeoutSeconds)));
        else
            services.AddSingleton<ISmsSender, Notifications.LoggingSmsSender>();

        // WhatsApp (üyelik onay kodu): Meta bilgileri tanımlıysa Cloud API, değilse log'a yazan simülasyon.
        var whatsAppSection = config.GetSection(Notifications.WhatsAppOptions.Section);
        services.Configure<Notifications.WhatsAppOptions>(whatsAppSection);
        var whatsApp = whatsAppSection.Get<Notifications.WhatsAppOptions>() ?? new();
        if (whatsApp.IsConfigured)
            services.AddHttpClient<IWhatsAppSender, Notifications.CloudApiWhatsAppSender>(c => c.Timeout = TimeSpan.FromSeconds(Math.Max(5, whatsApp.TimeoutSeconds)));
        else
            services.AddSingleton<IWhatsAppSender, Notifications.LoggingWhatsAppSender>();

        var smtpSection = config.GetSection(Notifications.SmtpOptions.Section);
        services.Configure<Notifications.SmtpOptions>(smtpSection);
        if ((smtpSection.Get<Notifications.SmtpOptions>() ?? new()).IsConfigured)
            services.AddSingleton<IEmailSender, Notifications.SmtpEmailSender>();
        else
            services.AddSingleton<IEmailSender, Notifications.LoggingEmailSender>();

        // Anlık bildirim: Firebase hizmet hesabı tanımlıysa FCM, değilse log'a yazan simülasyon.
        var fcmSection = config.GetSection(Notifications.FcmOptions.Section);
        services.Configure<Notifications.FcmOptions>(fcmSection);
        var fcm = fcmSection.Get<Notifications.FcmOptions>() ?? new();
        if (fcm.IsConfigured)
        {
            // Erişim anahtarı önbellekte tutulduğu için tek örnek; HttpClient fabrikadan alınır.
            services.AddHttpClient(nameof(Notifications.FcmPushSender), c => c.Timeout = TimeSpan.FromSeconds(Math.Max(5, fcm.TimeoutSeconds)));
            services.AddSingleton<IPushSender>(sp => new Notifications.FcmPushSender(
                sp.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(Notifications.FcmPushSender)),
                sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<Notifications.FcmOptions>>(),
                sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<Notifications.FcmPushSender>>()));
        }
        else
            services.AddSingleton<IPushSender, Notifications.LoggingPushSender>();

        services.AddHostedService<Notifications.NotificationSenderService>();
        services.AddHostedService<Notifications.UnconfirmedRegistrationAlertService>();
        services.AddScoped<MektupApp.Application.Notifications.IBirthdayReminderStore, BirthdayReminderStore>();
        services.AddHostedService<Notifications.BirthdayReminderService>();
        // Radyo istek parça: zamanı gelen istekler radyonun WhatsApp hattına (şablon yoksa yöneticilere e-postayla) iletilir.
        services.AddScoped<MektupApp.Application.Radio.ISongRequestStore, SongRequestStore>();
        services.AddHostedService<Notifications.SongRequestForwardService>();
    }

    /// <summary>
    /// Bilgileri tanımlı tüm ödeme sağlayıcıları (iyzico, Garanti BBVA, PayTR, PTT Akıllı Esnaf) kaydedilir; yeni ödemelerde
    /// hangisinin kullanılacağı Yönetim → Ödeme Altyapısı'ndan seçilir (seçim yoksa Payment:Provider). Süresi dolan ödeme
    /// denemeleri arka planda kapatılır.
    /// </summary>
    private static void AddPaymentProvider(IServiceCollection services, IConfiguration config)
    {
        var section = config.GetSection(PaymentOptions.Section);
        services.Configure<PaymentOptions>(section);
        var payment = section.Get<PaymentOptions>() ?? new PaymentOptions();

        services.AddScoped<IPaymentRepository, PaymentRepository>();
        services.AddScoped<IBankTransferSettingsRepository, BankTransferSettingsRepository>();

        services.AddScoped<IPaymentProviderSettingsRepository, PaymentProviderSettingsRepository>();

        // Bilgileri tanımlı her sağlayıcı kaydedilir; hangisinin yeni ödemelerde kullanılacağı yönetimden seçilir.
        var entries = new List<(string Key, Type Type)>();
        var errors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        var iyzico = payment.Iyzico;
        if (!string.IsNullOrWhiteSpace(iyzico.ApiKey) && !string.IsNullOrWhiteSpace(iyzico.SecretKey))
        {
            services.AddHttpClient<IyzicoPaymentProvider>(c => c.Timeout = TimeSpan.FromSeconds(Math.Max(5, iyzico.HttpTimeoutSeconds)));
            entries.Add((PaymentProviderCatalog.Iyzico, typeof(IyzicoPaymentProvider)));
        }
        else errors[PaymentProviderCatalog.Iyzico] = "Payment:Iyzico:ApiKey / SecretKey tanımlı değil (Payment__Iyzico__ApiKey, Payment__Iyzico__SecretKey).";

        var garanti = payment.Garanti;
        if (!string.IsNullOrWhiteSpace(garanti.MerchantId) && !string.IsNullOrWhiteSpace(garanti.TerminalId)
            && !string.IsNullOrWhiteSpace(garanti.ProvisionPassword) && !string.IsNullOrWhiteSpace(garanti.StoreKey))
        {
            services.AddHttpClient<GarantiPaymentProvider>(c => c.Timeout = TimeSpan.FromSeconds(Math.Max(5, garanti.HttpTimeoutSeconds)));
            entries.Add((PaymentProviderCatalog.Garanti, typeof(GarantiPaymentProvider)));
        }
        else errors[PaymentProviderCatalog.Garanti] = "Payment:Garanti:MerchantId / TerminalId / ProvisionPassword / StoreKey tanımlı değil " +
                                                      "(appsettings.json veya Payment__Garanti__ProvisionPassword, Payment__Garanti__StoreKey).";

        var payTr = payment.PayTR;
        if (!string.IsNullOrWhiteSpace(payTr.MerchantId) && !string.IsNullOrWhiteSpace(payTr.MerchantKey) && !string.IsNullOrWhiteSpace(payTr.MerchantSalt))
        {
            services.AddHttpClient<PayTrPaymentProvider>(c => c.Timeout = TimeSpan.FromSeconds(Math.Max(5, payTr.HttpTimeoutSeconds)));
            entries.Add((PaymentProviderCatalog.PayTr, typeof(PayTrPaymentProvider)));
        }
        else errors[PaymentProviderCatalog.PayTr] = "Payment:PayTR:MerchantId / MerchantKey / MerchantSalt tanımlı değil (Payment__PayTR__MerchantKey vb.).";

        var ptt = payment.PttAkilliEsnaf;
        if (long.TryParse(ptt.ClientId, out _) && !string.IsNullOrWhiteSpace(ptt.ApiUser) && !string.IsNullOrWhiteSpace(ptt.ApiPass))
        {
            services.AddHttpClient<PttAkilliEsnafPaymentProvider>(c => c.Timeout = TimeSpan.FromSeconds(Math.Max(5, ptt.HttpTimeoutSeconds)));
            entries.Add((PaymentProviderCatalog.PttAkilliEsnaf, typeof(PttAkilliEsnafPaymentProvider)));
        }
        else errors[PaymentProviderCatalog.PttAkilliEsnaf] = "Payment:PttAkilliEsnaf:ClientId (sayı) / ApiUser / ApiPass tanımlı değil (Payment__PttAkilliEsnaf__ApiPass).";

        // Varsayılan (yönetimden seçim yapılmadıysa): Payment:Provider. Simülasyon yalnızca varsayılan simülasyonsa seçilebilir,
        // böylece canlı sunucuda yanlışlıkla "ücretsiz" ödemeye geçilemez.
        string defaultKey;
        if (payment.Provider.Equals(PaymentProviderCatalog.Simulation, StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(payment.Provider))
        {
            services.AddSingleton<SimulatedPaymentProvider>();
            entries.Add((PaymentProviderCatalog.Simulation, typeof(SimulatedPaymentProvider)));
            defaultKey = PaymentProviderCatalog.Simulation;
        }
        else
        {
            defaultKey = entries.Select(e => e.Key).FirstOrDefault(k => k.Equals(payment.Provider, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException(errors.TryGetValue(payment.Provider, out var why)
                    ? $"Payment:Provider = {payment.Provider} ama {why}"
                    : $"Payment:Provider = {payment.Provider} tanınmıyor (Iyzico, Garanti, PayTR, PttAkilliEsnaf veya Simulation).");
        }

        services.AddSingleton(new PaymentProviderCatalog(entries, defaultKey));
        services.AddSingleton<PaymentProviderSelection>();
        services.AddScoped<IPaymentProviders, PaymentProviders>();
        // Yeni ödemelerde kullanılacak (yönetimden seçilen) sağlayıcı.
        services.AddScoped(sp => sp.GetRequiredService<IPaymentProviders>().Active);
        services.AddHostedService<PaymentProviderSelectionRefresher>();

        services.AddHostedService<PaymentExpiryService>();
    }

    /// <summary>
    /// Ptt:Enabled = true ise gerçek PTT web servisleri, değilse simülasyon taşıyıcısı kullanılır.
    /// Her iki durumda da barkodlar Ptt:Barcode aralığından üretilir ve takip arka planda senkronize edilir.
    /// </summary>
    private static void AddPostalCarrier(IServiceCollection services, IConfiguration config)
    {
        var section = config.GetSection(PttOptions.Section);
        services.Configure<PttOptions>(section);
        var ptt = section.Get<PttOptions>() ?? new PttOptions();

        if (ptt.Enabled)
        {
            if (ptt.CustomerId <= 0 || string.IsNullOrWhiteSpace(ptt.Password))
                throw new InvalidOperationException(
                    "Ptt:Enabled = true ama Ptt:CustomerId / Ptt:Password tanımlı değil. " +
                    "Bilgileri user-secrets veya ortam değişkeni (Ptt__CustomerId, Ptt__Password) ile verin.");

            services.AddHttpClient<IPostalCarrier, PttPostalCarrier>(c =>
                c.Timeout = TimeSpan.FromSeconds(Math.Max(5, ptt.TimeoutSeconds)));
        }
        else
        {
            services.AddSingleton<IPostalCarrier, SimulatedPostalCarrier>();
        }

        services.AddScoped<IBarcodeAllocator, BarcodeAllocator>();
        services.AddHostedService<CarrierTrackingSyncService>();
    }

    /// <summary>
    /// Bekleyen migration'ları uygular, fiyat listesi yoksa varsayılanlarla oluşturur ve
    /// yapılandırmada tanımlıysa bir yönetici hesabı ekler.
    /// </summary>
    public static async Task InitializeDatabaseAsync(this IServiceProvider services, IConfiguration config)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync();
        await scope.ServiceProvider.GetRequiredService<PricingService>().EnsureInitializedAsync();
        await scope.ServiceProvider.GetRequiredService<LoyaltyService>().EnsureInitializedAsync();
        await scope.ServiceProvider.GetRequiredService<MektupApp.Application.Legal.LegalDocumentService>().EnsureDefaultsAsync();
        await SeedPrisonsAsync(scope.ServiceProvider);

        var adminEmail = config["Seed:AdminEmail"];
        var adminPassword = config["Seed:AdminPassword"];
        if (string.IsNullOrWhiteSpace(adminEmail) || string.IsNullOrWhiteSpace(adminPassword)) return;

        var email = new Email(adminEmail);
        if (await db.Customers.AnyAsync(c => c.Email == email)) return;

        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
        db.Customers.Add(Customer.Register("Yönetici", email, new PhoneNumber(config["Seed:AdminPhone"] ?? "5550000000"),
            hasher.Hash(adminPassword), isAdmin: true));
        await db.SaveChangesAsync();
        scope.ServiceProvider.GetRequiredService<ILogger<AppDbContext>>()
            .LogInformation("Yönetici hesabı oluşturuldu: {Email}", adminEmail);
    }

    /// <summary>
    /// Cezaevi tablosu boşsa Seed/cezaevleri.json'dan yükler (kaynak: cte.adalet.gov.tr, Kasım 2026).
    /// Sonraki değişiklikler yönetim panelinden yapılır; dosya tekrar okunmaz.
    /// </summary>
    private static async Task SeedPrisonsAsync(IServiceProvider sp)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Seed", "cezaevleri.json");
        if (!File.Exists(path)) return;
        await using var stream = File.OpenRead(path);
        var items = await System.Text.Json.JsonSerializer.DeserializeAsync<List<MektupApp.Application.Prisons.PrisonSeedItem>>(stream,
            new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];
        var added = await sp.GetRequiredService<MektupApp.Application.Prisons.PrisonService>().SeedIfEmptyAsync(items);
        if (added > 0)
            sp.GetRequiredService<ILogger<AppDbContext>>().LogInformation("Cezaevi listesi yüklendi: {Count} kurum", added);
    }
}
