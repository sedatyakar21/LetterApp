using MektupApp.Application.Abstractions;
using MektupApp.Application.Admin;
using MektupApp.Application.Customers;
using MektupApp.Application.Letters;
using MektupApp.Application.Loyalty;
using MektupApp.Application.Payments;
using MektupApp.Application.Pricing;
using MektupApp.Domain.Letters;
using Microsoft.Extensions.DependencyInjection;

namespace MektupApp.Application;

public static class DependencyInjection
{
    /// <param name="defaultPrices">Veritabanında fiyat kaydı yokken kullanılacak varsayılan fiyatlar.</param>
    public static IServiceCollection AddApplication(this IServiceCollection services, PriceList defaultPrices)
    {
        services.AddSingleton(defaultPrices);
        services.AddSingleton<LetterPricingPolicy>();

        services.AddScoped<PricingService>();
        services.AddScoped<LetterService>();
        services.AddScoped<FulfillmentService>();
        services.AddScoped<CarrierShippingService>();
        services.AddScoped<WeightService>();
        services.AddScoped<AccountService>();
        services.AddScoped<PasswordResetService>();
        services.AddScoped<ContactChangeService>();
        services.AddScoped<RegistrationService>();
        services.AddScoped<AccountDeletionService>();
        services.AddScoped<DeletedAccountFingerprints>();
        services.AddScoped<Legal.LegalDocumentService>();
        services.AddScoped<CustomerAdminService>();
        services.AddScoped<LoyaltyService>();
        services.AddScoped<CheckoutCalculator>();
        services.AddScoped<PaymentService>();
        services.AddScoped<Blog.BlogService>();
        services.AddScoped<Campaigns.CampaignService>();
        services.AddScoped<Reviews.ReviewService>();
        services.AddScoped<Reviews.BlogCommentService>();
        services.AddScoped<Prisons.PrisonService>();
        services.AddScoped<Counters.CounterService>();
        services.AddScoped<Postcards.PostcardService>();
        services.AddScoped<Scents.ScentService>();
        services.AddScoped<Customers.AcquisitionChannelService>();
        services.AddScoped<Expenses.ExpenseService>();
        services.AddScoped<Payments.PaymentInvoiceService>();
        services.AddScoped<Letters.OrderConfirmationService>();
        services.AddScoped<Support.ContactMessageService>();
        services.AddScoped<Letters.LetterColorService>();
        services.AddScoped<Payments.BankTransferService>();
        services.AddSingleton<Seo.SeoCache>();
        services.AddScoped<Seo.SeoService>();

        // Yeni üyelik daha önce silinmiş bir hesapla eşleşiyorsa ona bağlanır (bildirimlerden önce çalışır).
        services.AddScoped<IDomainEventHandler<MektupApp.Domain.Customers.CustomerRegistered>, ReturningMemberHandler>();

        // Bildirimler: olaylar kuyruğa SMS / e-posta / anlık bildirim ekler, arka plan servisi gönderir.
        services.AddScoped<Notifications.NotificationTemplates>();
        services.AddScoped<Notifications.PushDeviceService>();
        services.AddScoped<Notifications.PushBroadcastService>();
        services.AddScoped<Notifications.PushTemplateService>();
        services.AddScoped<Notifications.NotificationService>();
        services.AddScoped<Notifications.NotificationDispatcher>();
        services.AddScoped<Notifications.NotificationAdminService>();
        services.AddScoped<Notifications.UnconfirmedRegistrationAlert>();
        services.AddScoped<Notifications.BirthdayReminder>();
        services.AddScoped<Radio.RadioService>();
        services.AddScoped<Radio.SongRequestForwarder>();
        services.AddScoped<Radio.SongRequestReviewService>();
        services.AddScoped<Notifications.EmailTemplateService>();
        services.AddScoped<IDomainEventHandler<MektupApp.Domain.Customers.CustomerRegistered>, Notifications.NotificationEventHandlers>();
        services.AddScoped<IDomainEventHandler<LetterPaid>, Notifications.NotificationEventHandlers>();
        services.AddScoped<IDomainEventHandler<LetterShipped>, Notifications.NotificationEventHandlers>();
        services.AddScoped<IDomainEventHandler<LetterDelivered>, Notifications.NotificationEventHandlers>();
        services.AddScoped<IDomainEventHandler<LetterCancelledAfterPayment>, Notifications.NotificationEventHandlers>();
        services.AddScoped<IDomainEventHandler<LetterInvoiceAdded>, Notifications.NotificationEventHandlers>();
        services.AddScoped<IDomainEventHandler<BankTransferOrderPlaced>, Notifications.NotificationEventHandlers>();
        // Yöneticiye e-posta: yeni üyelik, yeni sipariş (ödenen ya da havale bekleyen).
        services.AddScoped<IDomainEventHandler<MektupApp.Domain.Customers.CustomerRegistered>, Notifications.AdminNotificationHandlers>();
        services.AddScoped<IDomainEventHandler<LetterPaid>, Notifications.AdminNotificationHandlers>();
        services.AddScoped<IDomainEventHandler<BankTransferOrderPlaced>, Notifications.AdminNotificationHandlers>();

        // MektupPuan: postaya verilen mektupta puan kazanımı, iptalde kullanılan puanın iadesi.
        services.AddScoped<IDomainEventHandler<LetterShipped>, LoyaltyEventHandlers>();
        services.AddScoped<IDomainEventHandler<LetterCancelledAfterPayment>, LoyaltyEventHandlers>();

        // Ödemesi alınmış mektup iptal edilince ödeme sağlayıcısında (PayTR) iade.
        services.AddScoped<IDomainEventHandler<LetterCancelledAfterPayment>, PaymentRefundHandler>();
        return services;
    }
}
