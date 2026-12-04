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
    public void Unconfirmed_report_is_on_by_default_at_9_and_hour_is_validated()
    {
        var s = NotificationSettings.CreateDefault();
        Assert.Equal(["info@bimektubum.com"], s.AdminRecipients(NotificationType.AdminUnconfirmedDaily));
        Assert.Equal(9, s.UnconfirmedReportHour);

        s.UpdateAdmin("a@ornek.com", NotificationType.AdminUnconfirmedDaily, 23);
        Assert.Equal(23, s.UnconfirmedReportHour);
        s.UpdateAdmin("a@ornek.com", NotificationType.AdminUnconfirmedDaily);   // saat verilmezse değişmez
        Assert.Equal(23, s.UnconfirmedReportHour);
        Assert.Throws<DomainException>(() => s.UpdateAdmin("a@ornek.com", NotificationType.AdminUnconfirmedDaily, 24));
        Assert.Throws<DomainException>(() => s.UpdateAdmin("a@ornek.com", NotificationType.AdminUnconfirmedDaily, -1));
    }

    [Fact]
    public void Unconfirmed_report_window_is_the_24_hours_ending_at_the_last_report_hour_in_turkey_time()
    {
        var s = NotificationSettings.CreateDefault();
        s.UpdateAdmin("a@ornek.com", NotificationType.AdminUnconfirmedDaily, 9);
        static DateTime Tr(int day, int hour, int minute = 0) => TurkeyTime.ToUtc(new DateTime(2026, 12, day, hour, minute, 0));

        // Saat 09:00'dan sonra: dün 09:00 – bugün 09:00.
        Assert.Equal((Tr(3, 9), Tr(4, 9)), s.LatestUnconfirmedReportWindow(Tr(4, 9, 5)));
        Assert.Equal((Tr(3, 9), Tr(4, 9)), s.LatestUnconfirmedReportWindow(Tr(4, 23, 59)));
        // Henüz 09:00 olmadı: en son aralık dünkü.
        Assert.Equal((Tr(2, 9), Tr(3, 9)), s.LatestUnconfirmedReportWindow(Tr(4, 8, 59)));

        // Gece yarısı seçilirse aralık tam önceki takvim günü olur.
        s.UpdateAdmin("a@ornek.com", NotificationType.AdminUnconfirmedDaily, 0);
        Assert.Equal((Tr(3, 0), Tr(4, 0)), s.LatestUnconfirmedReportWindow(Tr(4, 0, 1)));
    }
}
