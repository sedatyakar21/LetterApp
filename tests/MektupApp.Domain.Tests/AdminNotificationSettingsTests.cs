using MektupApp.Domain.Common;
using MektupApp.Domain.Notifications;

namespace MektupApp.Domain.Tests;

public class AdminNotificationSettingsTests
{
    [Fact]
    public void Defaults_send_both_admin_events_to_info_address()
    {
        var s = NotificationSettings.CreateDefault();
        Assert.Equal(["info@bimektubum.com"], s.AdminRecipients(NotificationType.AdminNewCustomer));
        Assert.Equal(["info@bimektubum.com"], s.AdminRecipients(NotificationType.AdminNewOrder));
    }

    [Fact]
    public void Addresses_are_validated_deduplicated_and_events_can_be_turned_off()
    {
        var s = NotificationSettings.CreateDefault();
        s.UpdateAdmin("a@ornek.com; b@ornek.com, A@ornek.com", NotificationType.AdminNewOrder | NotificationType.Welcome);
        Assert.Equal("a@ornek.com, b@ornek.com", s.AdminEmails);
        Assert.Equal(NotificationType.AdminNewOrder, s.AdminTypes); // müşteri türleri karışmaz
        Assert.Empty(s.AdminRecipients(NotificationType.AdminNewCustomer));
        Assert.Equal(2, s.AdminRecipients(NotificationType.AdminNewOrder).Count);

        Assert.Throws<DomainException>(() => s.UpdateAdmin("gecersiz-adres", NotificationType.AdminNewOrder));
        s.UpdateAdmin("", NotificationType.AdminNewOrder);
        Assert.Null(s.AdminEmails);
        Assert.Empty(s.AdminRecipients(NotificationType.AdminNewOrder));
    }

    [Fact]
    public void Unconfirmed_registration_alert_is_on_by_default_and_daily_report_is_gone()
    {
        var s = NotificationSettings.CreateDefault();
        Assert.Equal(["info@bimektubum.com"], s.AdminRecipients(NotificationType.AdminUnconfirmedRegistration));
        Assert.Equal(TimeSpan.FromMinutes(2), NotificationSettings.UnconfirmedAlertDelay);

        // Kaldırılan günlük rapor artık açılamaz.
        s.UpdateAdmin("a@ornek.com", NotificationType.AdminUnconfirmedDaily | NotificationType.AdminNewOrder);
        Assert.Equal(NotificationType.AdminNewOrder, s.AdminTypes);
        Assert.Empty(s.AdminRecipients(NotificationType.AdminUnconfirmedDaily));
    }
}
