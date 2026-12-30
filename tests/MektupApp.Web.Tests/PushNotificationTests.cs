using System.Text.Json;
using MektupApp.Application.Abstractions;
using MektupApp.Application.Notifications;
using MektupApp.Domain.Common;
using MektupApp.Domain.Customers;
using MektupApp.Domain.Notifications;
using Microsoft.Extensions.Logging.Abstractions;

namespace MektupApp.Web.Tests;

/// <summary>Bellek içi cihaz deposu (anlık bildirim testleri ve NotificationService kuran diğer testler için).</summary>
internal sealed class FakePushDevices : IPushDeviceRepository
{
    public List<PushDevice> Items { get; } = [];
    public Task<PushDevice?> GetByTokenAsync(string token, CancellationToken ct = default) =>
        Task.FromResult(Items.FirstOrDefault(d => d.Token == token));
    public Task<IReadOnlyList<PushDevice>> ListByCustomerAsync(Guid customerId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<PushDevice>>(Items.Where(d => d.CustomerId == customerId).ToList());
    public Task<int> CountAsync(CancellationToken ct = default) => Task.FromResult(Items.Count);
    /// <summary>Engellenmiş sayılan üyeler (gerçek depo üyenin IsActive alanına bakar).</summary>
    public HashSet<Guid> Blocked { get; } = [];
    public Task<IReadOnlyList<PushDevice>> ListForActiveCustomersAsync(IReadOnlyCollection<Guid>? customerIds, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<PushDevice>>(Items
            .Where(d => !Blocked.Contains(d.CustomerId) && (customerIds is null || customerIds.Contains(d.CustomerId))).ToList());
    public Task<(int Customers, int Devices)> CountActiveAsync(CancellationToken ct = default)
    {
        var active = Items.Where(d => !Blocked.Contains(d.CustomerId)).ToList();
        return Task.FromResult((active.Select(d => d.CustomerId).Distinct().Count(), active.Count));
    }
    public void Add(PushDevice device) => Items.Add(device);
    public void Remove(PushDevice device) => Items.Remove(device);
}

public class PushNotificationTests
{
    private static readonly NotificationTemplates Templates = new(new NotificationOptions { SiteUrl = "https://bimektubum.com" });

    // ---------------- alan modeli ----------------

    [Fact]
    public void Default_settings_enable_push_for_member_events_but_not_welcome()
    {
        var s = NotificationSettings.CreateDefault();
        Assert.Equal(NotificationSettings.DefaultPush, s.PushTypes);
        Assert.True(s.IsEnabled(NotificationChannel.Push, NotificationType.OrderPaid));
        Assert.True(s.IsEnabled(NotificationChannel.Push, NotificationType.LetterShipped));
        Assert.False(s.IsEnabled(NotificationChannel.Push, NotificationType.Welcome));
        Assert.False(s.IsEnabled(NotificationChannel.Push, NotificationType.None));
    }

    [Fact]
    public void Updating_sms_and_email_keeps_push_unless_given()
    {
        var s = NotificationSettings.CreateDefault();
        s.Update(NotificationType.OrderPaid, NotificationType.OrderPaid);
        Assert.Equal(NotificationSettings.DefaultPush, s.PushTypes);

        s.Update(NotificationType.OrderPaid, NotificationType.OrderPaid, NotificationType.LetterDelivered);
        Assert.Equal(NotificationType.LetterDelivered, s.PushTypes);
        Assert.False(s.IsEnabled(NotificationChannel.Push, NotificationType.OrderPaid));
    }

    [Fact]
    public void Push_notification_carries_device_token_title_and_data()
    {
        var token = new string('x', PushDevice.TokenMax);
        var n = Notification.Push(Guid.NewGuid(), NotificationType.OrderPaid, token, "Başlık", "Metin", "{\"screen\":\"letter\"}");
        Assert.Equal(NotificationChannel.Push, n.Channel);
        Assert.Equal(token, n.Recipient);
        Assert.Equal("Başlık", n.Subject);
        Assert.Equal("Metin", n.Body);
        Assert.Equal("{\"screen\":\"letter\"}", n.PushData);
    }

    // ---------------- cihaz kaydı ----------------

    [Fact]
    public async Task Register_adds_then_refreshes_and_moves_token_to_the_new_member()
    {
        var (service, devices, uow) = DeviceService();
        var ayse = Guid.NewGuid();
        var mehmet = Guid.NewGuid();

        await service.RegisterAsync(ayse, "  tok-1  ", PushPlatform.Android, "1.0.0+1");
        var device = Assert.Single(devices.Items);
        Assert.Equal("tok-1", device.Token);
        Assert.Equal(ayse, device.CustomerId);

        // Aynı telefonda başka üye giriş yaptı: kayıt ona geçer, ikinci kayıt oluşmaz.
        await service.RegisterAsync(mehmet, "tok-1", PushPlatform.Ios, "1.1.0+2");
        device = Assert.Single(devices.Items);
        Assert.Equal(mehmet, device.CustomerId);
        Assert.Equal(PushPlatform.Ios, device.Platform);
        Assert.Equal("1.1.0+2", device.AppVersion);
        Assert.Equal(2, uow.Saves);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public async Task Register_rejects_empty_token(string? token)
    {
        var (service, devices, _) = DeviceService();
        await Assert.ThrowsAsync<AppException>(() => service.RegisterAsync(Guid.NewGuid(), token, PushPlatform.Android, null));
        await Assert.ThrowsAsync<AppException>(() =>
            service.RegisterAsync(Guid.NewGuid(), new string('x', PushDevice.TokenMax + 1), PushPlatform.Android, null));
        Assert.Empty(devices.Items);
    }

    [Fact]
    public async Task Unregister_removes_only_the_owners_token()
    {
        var (service, devices, _) = DeviceService();
        var owner = Guid.NewGuid();
        await service.RegisterAsync(owner, "tok-1", PushPlatform.Android, null);

        await service.UnregisterAsync(Guid.NewGuid(), "tok-1");   // başkası: dokunulmaz
        await service.UnregisterAsync(owner, "olmayan");           // kayıt yok: sessizce geçer
        await service.UnregisterAsync(owner, null);
        Assert.Single(devices.Items);

        await service.UnregisterAsync(owner, "tok-1");
        Assert.Empty(devices.Items);
    }

    // ---------------- kuyruk ----------------

    [Fact]
    public async Task Enqueue_adds_one_push_per_device_with_screen_data()
    {
        var (service, store, customer, devices) = Notifications();
        devices.Add(PushDevice.Register(customer.Id, "tok-a", PushPlatform.Android, null));
        devices.Add(PushDevice.Register(customer.Id, "tok-b", PushPlatform.Ios, null));
        devices.Add(PushDevice.Register(Guid.NewGuid(), "baskasi", PushPlatform.Android, null));
        var letterId = Guid.NewGuid();

        await service.EnqueueAsync(customer.Id, Templates.OrderPaid(customer.FullName, "Mehmet Kaya", 50m, letterId));

        var pushes = store.Added.Where(n => n.Channel == NotificationChannel.Push).ToList();
        Assert.Equal(["tok-a", "tok-b"], pushes.Select(p => p.Recipient));
        var push = pushes[0];
        Assert.Equal(NotificationType.OrderPaid, push.Type);
        Assert.Equal(customer.Id, push.CustomerId);
        Assert.Contains("Siparişiniz alındı", push.Subject);
        Assert.Contains("Mehmet Kaya", push.Body);
        var data = JsonSerializer.Deserialize<Dictionary<string, string>>(push.PushData!)!;
        Assert.Equal("letter", data["screen"]);
        Assert.Equal(letterId.ToString(), data["letterId"]);
        Assert.Equal("OrderPaid", data["type"]);
        // SMS ve e-posta kanalları etkilenmez.
        Assert.Contains(store.Added, n => n.Channel == NotificationChannel.Email);
    }

    [Fact]
    public async Task Enqueue_skips_push_when_disabled_or_template_has_none()
    {
        var (service, store, customer, devices) = Notifications();
        devices.Add(PushDevice.Register(customer.Id, "tok-a", PushPlatform.Android, null));

        await service.EnqueueAsync(customer.Id, Templates.Welcome(customer.FullName, "ABC123"));   // hoş geldin: anlık yok
        store.Settings.Update(store.Settings.SmsTypes, store.Settings.EmailTypes, NotificationType.None);
        await service.EnqueueAsync(customer.Id, Templates.OrderPaid(customer.FullName, "Mehmet", 10m, Guid.NewGuid()));

        Assert.DoesNotContain(store.Added, n => n.Channel == NotificationChannel.Push);
    }

    [Fact]
    public async Task Invoice_added_sends_only_push_that_opens_the_letter()
    {
        var (service, store, customer, devices) = Notifications();
        devices.Add(PushDevice.Register(customer.Id, "tok-a", PushPlatform.Android, null));
        // Yönetici SMS / e-posta işaretlemiş olsa bile bu tür yalnızca anlık bildirimle gider (metni yok).
        store.Settings.Update(NotificationSettings.DefaultSms | NotificationType.InvoiceAdded,
            NotificationSettings.DefaultEmail | NotificationType.InvoiceAdded);
        var letterId = Guid.NewGuid();

        await service.EnqueueAsync(customer.Id, Templates.InvoiceAdded("Mehmet Kaya", letterId));

        var push = Assert.Single(store.Added);
        Assert.Equal(NotificationChannel.Push, push.Channel);
        Assert.Equal(NotificationType.InvoiceAdded, push.Type);
        Assert.Contains("Faturanız hazır", push.Subject);
        Assert.Contains("Mehmet Kaya", push.Body);
        var data = JsonSerializer.Deserialize<Dictionary<string, string>>(push.PushData!)!;
        Assert.Equal("letter", data["screen"]);
        Assert.Equal(letterId.ToString(), data["letterId"]);
    }

    [Fact]
    public void Invoice_push_is_on_by_default()
    {
        var s = NotificationSettings.CreateDefault();
        Assert.True(s.IsEnabled(NotificationChannel.Push, NotificationType.InvoiceAdded));
        Assert.False(s.IsEnabled(NotificationChannel.Sms, NotificationType.InvoiceAdded));
        Assert.False(s.IsEnabled(NotificationChannel.Email, NotificationType.InvoiceAdded));
    }

    [Fact]
    public async Task Bank_transfer_instructions_go_by_email_and_push_but_never_sms()
    {
        var (service, store, customer, devices) = Notifications();
        devices.Add(PushDevice.Register(customer.Id, "tok-a", PushPlatform.Android, null));
        // SMS işaretlense bile gitmez (IBAN ve uzun bilgi SMS'e uygun değil).
        store.Settings.Update(NotificationSettings.DefaultSms | NotificationType.BankTransferInstructions, NotificationSettings.DefaultEmail);
        var letterId = Guid.NewGuid();
        var due = new DateTime(2026, 12, 11, 11, 30, 0, DateTimeKind.Utc); // 14:30 Türkiye

        await service.EnqueueAsync(customer.Id, Templates.BankTransferInstructions(customer.FullName, "Mehmet Kaya",
            "Ziraat Bankası", "BiMektubum Ltd. Şti.", "TR33 0006 1005 1978 6457 8413 26", 289.75m, "SY548640", due, letterId));

        Assert.DoesNotContain(store.Added, n => n.Channel == NotificationChannel.Sms);
        var email = Assert.Single(store.Added, n => n.Channel == NotificationChannel.Email);
        Assert.Contains("SY548640", email.Subject);
        foreach (var text in new[] { "TR33 0006 1005 1978 6457 8413 26", "289,75 ₺", "SY548640", "11.12.2026 14:30", "Ziraat Bankası", "BiMektubum Ltd. Şti." })
        {
            Assert.Contains(text, email.Body);
            Assert.Contains(System.Net.WebUtility.HtmlEncode(text), email.HtmlBody);
        }
        Assert.Contains($"/mektup/{letterId}/odeme", email.HtmlBody);

        var push = Assert.Single(store.Added, n => n.Channel == NotificationChannel.Push);
        Assert.Equal(NotificationType.BankTransferInstructions, push.Type);
        Assert.Contains("SY548640", push.Subject);
        foreach (var text in new[] { "TR33 0006 1005 1978 6457 8413 26", "289,75 ₺", "SY548640", "11.12.2026 14:30" })
            Assert.Contains(text, push.Body);
        var data = JsonSerializer.Deserialize<Dictionary<string, string>>(push.PushData!)!;
        Assert.Equal("letter", data["screen"]);
        Assert.Equal(letterId.ToString(), data["letterId"]);
    }

    [Fact]
    public void Bank_transfer_instructions_are_on_by_default_for_email_and_push()
    {
        var s = NotificationSettings.CreateDefault();
        Assert.True(s.IsEnabled(NotificationChannel.Email, NotificationType.BankTransferInstructions));
        Assert.True(s.IsEnabled(NotificationChannel.Push, NotificationType.BankTransferInstructions));
        Assert.False(s.IsEnabled(NotificationChannel.Sms, NotificationType.BankTransferInstructions));
    }

    [Fact]
    public async Task Shipped_without_letter_opens_tracking_screen()
    {
        var (service, store, customer, devices) = Notifications();
        devices.Add(PushDevice.Register(customer.Id, "tok-a", PushPlatform.Android, null));
        await service.EnqueueAsync(customer.Id, Templates.LetterShipped(customer.FullName, "Mehmet", "RR123456789TR"));
        var data = JsonSerializer.Deserialize<Dictionary<string, string>>(
            store.Added.Single(n => n.Channel == NotificationChannel.Push).PushData!)!;
        Assert.Equal("tracking", data["screen"]);
        Assert.Equal("RR123456789TR", data["trackingCode"]);
        Assert.False(data.ContainsKey("letterId"));
    }

    // ---------------- gönderim ----------------

    [Fact]
    public async Task Dispatcher_sends_push_with_data_and_removes_device_on_permanent_failure()
    {
        var store = new Store();
        var devices = new FakePushDevices();
        var good = PushDevice.Register(Guid.NewGuid(), "tok-good", PushPlatform.Android, null);
        var dead = PushDevice.Register(Guid.NewGuid(), "tok-dead", PushPlatform.Android, null);
        devices.Add(good);
        devices.Add(dead);
        store.Add(Notification.Push(good.CustomerId, NotificationType.OrderPaid, "tok-good", "Başlık", "Metin", "{\"screen\":\"letter\"}"));
        store.Add(Notification.Push(dead.CustomerId, NotificationType.OrderPaid, "tok-dead", "Başlık", "Metin", null));
        var push = new Pusher(token => token == "tok-dead" ? SendResult.Fail("FCM 404 UNREGISTERED", permanent: true) : SendResult.Ok("m1"));
        var dispatcher = new NotificationDispatcher(store, new NoSms(), new NoEmail(), push, devices, new Uow(),
            NullLogger<NotificationDispatcher>.Instance);

        Assert.Equal(2, await dispatcher.SendDueAsync(10));

        var sent = Assert.Single(push.Sent);
        Assert.Equal(("tok-good", "Başlık", "Metin", "letter"), (sent.Token, sent.Title, sent.Body, sent.Data["screen"]));
        Assert.Equal(NotificationStatus.Sent, store.Added[0].Status);
        Assert.Equal(NotificationStatus.Failed, store.Added[1].Status);
        Assert.Equal([good], devices.Items);
    }

    [Fact]
    public async Task Dispatcher_keeps_device_on_temporary_failure()
    {
        var store = new Store();
        var devices = new FakePushDevices();
        var device = PushDevice.Register(Guid.NewGuid(), "tok", PushPlatform.Android, null);
        devices.Add(device);
        store.Add(Notification.Push(device.CustomerId, NotificationType.OrderPaid, "tok", "B", "M", null));
        var dispatcher = new NotificationDispatcher(store, new NoSms(), new NoEmail(),
            new Pusher(_ => SendResult.Fail("FCM 503 UNAVAILABLE")), devices, new Uow(), NullLogger<NotificationDispatcher>.Instance);

        await dispatcher.SendDueAsync(10);

        Assert.Single(devices.Items);
        Assert.NotEqual(NotificationStatus.Sent, store.Added[0].Status);
    }

    // ---------------- teslim: önce anlık bildirim, yoksa WhatsApp, o da olmazsa SMS ----------------

    private static (NotificationService Service, Store Store, Customer Customer, FakePushDevices Devices) DeliveredSetup(bool whatsAppTemplate)
    {
        var customer = Customer.Register("Ayşe Yılmaz", new Email("ayse@example.test"), new PhoneNumber("05551234567"), "hash");
        var store = new Store();
        var devices = new FakePushDevices();
        return (new NotificationService(store, new OneCustomer(customer), devices, new Uow(), new FakeWhatsApp(whatsAppTemplate)),
            store, customer, devices);
    }

    private static NotificationContent Delivered(Guid letterId) => Templates.LetterDelivered("Ayşe Yılmaz", "Mehmet Kaya", letterId);

    [Fact]
    public async Task Delivered_goes_only_by_push_when_member_has_a_device()
    {
        var (service, store, customer, devices) = DeliveredSetup(whatsAppTemplate: true);
        devices.Add(PushDevice.Register(customer.Id, "tok", PushPlatform.Android, null));

        await service.EnqueueAsync(customer.Id, Delivered(Guid.NewGuid()));

        Assert.Equal([NotificationChannel.Email, NotificationChannel.Push], store.Added.Select(n => n.Channel));
    }

    [Fact]
    public async Task Delivered_goes_by_whatsapp_template_when_member_has_no_device()
    {
        var (service, store, customer, _) = DeliveredSetup(whatsAppTemplate: true);
        var letterId = Guid.NewGuid();

        await service.EnqueueAsync(customer.Id, Delivered(letterId));

        Assert.Equal([NotificationChannel.WhatsApp, NotificationChannel.Email], store.Added.Select(n => n.Channel));
        var wa = store.Added[0];
        Assert.Equal(("5551234567", NotificationType.LetterDelivered), (wa.Recipient, wa.Type));
        Assert.Contains("teslim edildi", wa.Body); // SMS'e düşerse kullanılacak metin
        using var data = JsonDocument.Parse(wa.PushData!);
        Assert.Equal("LetterDelivered", data.RootElement.GetProperty("Template").GetString());
        Assert.Equal(["Ayşe", "Mehmet Kaya"], data.RootElement.GetProperty("Params").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal($"{letterId}/yorum", data.RootElement.GetProperty("Button").GetString());
    }

    [Fact]
    public async Task Delivered_falls_back_to_sms_without_whatsapp_template_or_when_rule_is_off()
    {
        var (service, store, customer, _) = DeliveredSetup(whatsAppTemplate: false);
        await service.EnqueueAsync(customer.Id, Delivered(Guid.NewGuid()));
        Assert.Equal([NotificationChannel.Sms, NotificationChannel.Email], store.Added.Select(n => n.Channel));

        // Kural kapalı: eski davranış (cihazı olsa da SMS + anlık).
        var (service2, store2, customer2, devices2) = DeliveredSetup(whatsAppTemplate: true);
        store2.Settings.Update(NotificationSettings.DefaultSms, NotificationSettings.DefaultEmail, whatsAppTypes: NotificationType.None);
        devices2.Add(PushDevice.Register(customer2.Id, "tok", PushPlatform.Android, null));
        await service2.EnqueueAsync(customer2.Id, Delivered(Guid.NewGuid()));
        Assert.Equal([NotificationChannel.Sms, NotificationChannel.Email, NotificationChannel.Push], store2.Added.Select(n => n.Channel));
    }

    [Fact]
    public void Whatsapp_setting_accepts_only_types_with_a_template()
    {
        var s = NotificationSettings.CreateDefault();
        Assert.True(s.IsEnabled(NotificationChannel.WhatsApp, NotificationType.LetterDelivered));
        s.Update(s.SmsTypes, s.EmailTypes, whatsAppTypes: NotificationType.OrderPaid | NotificationType.LetterDelivered);
        Assert.Equal(NotificationType.LetterDelivered, s.WhatsAppTypes);
        Assert.False(s.IsEnabled(NotificationChannel.WhatsApp, NotificationType.OrderPaid));
    }

    [Fact]
    public async Task Dispatcher_sends_whatsapp_and_falls_back_to_sms_when_it_permanently_fails()
    {
        var store = new Store();
        var customerId = Guid.NewGuid();
        var ok = Notification.WhatsApp(customerId, NotificationType.LetterDelivered, "5551112233", "SMS metni 1",
            NotificationService.WhatsAppData(new WhatsAppContent("LetterDelivered", ["Ayşe", "Mehmet"], "id-1"), smsFallback: true));
        var bad = Notification.WhatsApp(customerId, NotificationType.LetterDelivered, "5554445566", "SMS metni 2",
            NotificationService.WhatsAppData(new WhatsAppContent("LetterDelivered", ["Ali", "Veli"], "id-2"), smsFallback: true));
        store.Add(ok);
        store.Add(bad);
        var wa = new FakeWhatsApp(true, phone => phone == "5554445566"
            ? SendResult.Fail("WhatsApp 131026: numara WhatsApp kullanmıyor", permanent: true) : SendResult.Ok("wamid"));
        var dispatcher = new NotificationDispatcher(store, new NoSms(), new NoEmail(), new Pusher(_ => SendResult.Ok()),
            new FakePushDevices(), new Uow(), NullLogger<NotificationDispatcher>.Instance, wa);

        await dispatcher.SendDueAsync(10);

        Assert.Equal(("5551112233", "LetterDelivered", "Ayşe,Mehmet", "id-1"),
            (wa.Sent[0].Phone, wa.Sent[0].Template, string.Join(",", wa.Sent[0].Params), wa.Sent[0].Button));
        Assert.Equal(NotificationStatus.Sent, ok.Status);
        Assert.Equal(NotificationStatus.Failed, bad.Status);
        var sms = store.Added.Single(n => n.Channel == NotificationChannel.Sms);
        Assert.Equal(("5554445566", "SMS metni 2", customerId, NotificationType.LetterDelivered), (sms.Recipient, sms.Body, sms.CustomerId, sms.Type));
    }

    private sealed class FakeWhatsApp(bool hasTemplate, Func<string, SendResult>? result = null) : IWhatsAppSender
    {
        public List<(string Phone, string Template, IReadOnlyList<string> Params, string? Button)> Sent { get; } = [];
        public bool IsSimulation => false;
        public string ProviderName => "test";
        public Task<SendResult> SendCodeAsync(string phoneNumber, string code, CancellationToken ct = default) => throw new InvalidOperationException();
        public bool CanSendTemplate(string template) => hasTemplate;
        public Task<SendResult> SendTemplateAsync(string phoneNumber, string template, IReadOnlyList<string> bodyParams, string? buttonParam,
            CancellationToken ct = default)
        {
            Sent.Add((phoneNumber, template, bodyParams, buttonParam));
            return Task.FromResult(result?.Invoke(phoneNumber) ?? SendResult.Ok());
        }
    }

    // ---------------- duyuru (yönetimden elle) ----------------

    private static (PushBroadcastService Service, Store Store, FakePushDevices Devices, List<Customer> People) Broadcast()
    {
        var people = new List<Customer>
        {
            Customer.Register("Ayşe Yılmaz", new Email("ayse@example.test"), new PhoneNumber("05551234567"), "hash"),
            Customer.Register("Mehmet Kaya", new Email("mehmet@example.test"), new PhoneNumber("05551234568"), "hash"),
            Customer.Register("Zeynep Ak", new Email("zeynep@example.test"), new PhoneNumber("05551234569"), "hash")
        };
        var devices = new FakePushDevices();
        devices.Add(PushDevice.Register(people[0].Id, "ayse-tel", PushPlatform.Android, null));
        devices.Add(PushDevice.Register(people[0].Id, "ayse-tablet", PushPlatform.Ios, null));
        devices.Add(PushDevice.Register(people[1].Id, "mehmet-tel", PushPlatform.Android, null));
        // Zeynep'in cihazı yok.
        var store = new Store();
        return (new PushBroadcastService(store, devices, new People(people), new Uow()), store, devices, people);
    }

    [Fact]
    public async Task Broadcast_to_all_goes_to_every_active_members_devices()
    {
        var (service, store, devices, people) = Broadcast();
        devices.Blocked.Add(people[1].Id); // engelli üye

        var cmd = new PushBroadcastCommand("  İndirim 💌 ", " Tüm mektuplarda %20 ", PushBroadcastTarget.All, null, PushBroadcastScreen.Campaigns);
        var preview = await service.PrepareAsync(cmd);
        Assert.Equal((1, 2), (preview.Customers, preview.Devices));
        Assert.Empty(store.Added); // önizleme kuyruğa eklemez

        var sent = await service.SendAsync(cmd);
        Assert.Equal((1, 2), (sent.Customers, sent.Devices));
        Assert.Equal(["ayse-tel", "ayse-tablet"], store.Added.Select(n => n.Recipient));
        var n = store.Added[0];
        Assert.Equal((NotificationChannel.Push, NotificationType.Announcement), (n.Channel, n.Type));
        Assert.Equal(people[0].Id, n.CustomerId);
        Assert.Equal(("İndirim 💌", "Tüm mektuplarda %20"), (n.Subject, n.Body));
        var data = JsonSerializer.Deserialize<Dictionary<string, string>>(n.PushData!)!;
        Assert.Equal(("Announcement", "campaigns"), (data["type"], data["screen"]));
    }

    [Fact]
    public async Task Broadcast_to_selected_reports_unknown_and_deviceless_members()
    {
        var (service, store, _, _) = Broadcast();
        var cmd = new PushBroadcastCommand("Merhaba", "Yeni kartpostallar geldi", PushBroadcastTarget.Selected,
            "MEHMET@example.test; zeynep@example.test\nyok@example.test, gecersiz-adres, mehmet@example.test", PushBroadcastScreen.Home);

        var sent = await service.SendAsync(cmd);

        Assert.Equal((1, 1), (sent.Customers, sent.Devices));
        Assert.Equal(["yok@example.test", "gecersiz-adres"], sent.UnknownEmails);
        Assert.Equal(["zeynep@example.test"], sent.NoDeviceEmails);
        Assert.Equal("mehmet-tel", Assert.Single(store.Added).Recipient);
    }

    [Theory]
    [InlineData("", "Metin", PushBroadcastTarget.All, null)]
    [InlineData("Başlık", " ", PushBroadcastTarget.All, null)]
    [InlineData("Başlık", "Metin", PushBroadcastTarget.Selected, " ,; ")]
    public async Task Broadcast_requires_title_text_and_recipients(string title, string body, PushBroadcastTarget target, string? emails)
    {
        var (service, store, _, _) = Broadcast();
        await Assert.ThrowsAsync<AppException>(() => service.SendAsync(new PushBroadcastCommand(title, body, target, emails, PushBroadcastScreen.Home)));
        Assert.Empty(store.Added);
    }

    [Fact]
    public async Task Broadcast_rejects_long_texts_and_nothing_to_send()
    {
        var (service, store, _, _) = Broadcast();
        await Assert.ThrowsAsync<AppException>(() => service.SendAsync(new PushBroadcastCommand(
            new string('a', PushBroadcastService.TitleMax + 1), "Metin", PushBroadcastTarget.All, null, PushBroadcastScreen.Home)));
        await Assert.ThrowsAsync<AppException>(() => service.SendAsync(new PushBroadcastCommand(
            "Başlık", new string('a', PushBroadcastService.BodyMax + 1), PushBroadcastTarget.All, null, PushBroadcastScreen.Home)));
        // Seçilen üyenin cihazı yok: önizlemede görünür, gönderimde hata.
        var cmd = new PushBroadcastCommand("Başlık", "Metin", PushBroadcastTarget.Selected, "zeynep@example.test", PushBroadcastScreen.Home);
        Assert.Equal(0, (await service.PrepareAsync(cmd)).Devices);
        await Assert.ThrowsAsync<AppException>(() => service.SendAsync(cmd));
        Assert.Empty(store.Added);
    }

    [Theory]
    [InlineData(PushBroadcastScreen.Home, "home")]
    [InlineData(PushBroadcastScreen.Campaigns, "campaigns")]
    [InlineData(PushBroadcastScreen.Letters, "letters")]
    [InlineData(PushBroadcastScreen.Points, "points")]
    public void Broadcast_screens_match_the_mobile_app(PushBroadcastScreen screen, string key) =>
        Assert.Equal(key, PushBroadcastService.ScreenKey(screen));

    // ---------------- şablonlar ----------------

    [Fact]
    public async Task Templates_are_saved_listed_by_name_overwritten_by_name_and_deleted()
    {
        var repo = new FakePushTemplates();
        var uow = new Uow();
        var service = new PushTemplateService(repo, uow);

        var (kargo, updated) = await service.SaveAsync(" Kargoya verildi ", " Mektubun yolda 📬 ", "Mektubun PTT'ye\r\nteslim edildi.", PushBroadcastScreen.Letters);
        Assert.False(updated);
        await service.SaveAsync("Bayram", "İyi bayramlar", "Sevdiklerinize mektup yazın.", PushBroadcastScreen.Campaigns);

        var list = await service.ListAsync();
        Assert.Equal(["Bayram", "Kargoya verildi"], list.Select(t => t.Name));
        var t = list[1];
        Assert.Equal((kargo, "Mektubun yolda 📬", "Mektubun PTT'ye\nteslim edildi.", PushBroadcastScreen.Letters), (t.Id, t.Title, t.Body, t.Screen));

        // Aynı ad: yeni kayıt açılmaz, var olan güncellenir.
        var (again, updated2) = await service.SaveAsync("Kargoya verildi", "Yeni başlık", "Yeni metin", PushBroadcastScreen.Home);
        Assert.True(updated2);
        Assert.Equal(kargo, again);
        Assert.Equal(2, repo.Items.Count);
        Assert.Equal(("Yeni başlık", PushBroadcastScreen.Home), (repo.Items.Single(x => x.Id == kargo).Title, repo.Items.Single(x => x.Id == kargo).Screen));

        Assert.Equal("Bayram", await service.DeleteAsync(list[0].Id));
        Assert.Equal(["Kargoya verildi"], repo.Items.Select(x => x.Name));
        await Assert.ThrowsAsync<AppException>(() => service.DeleteAsync(Guid.NewGuid()));
        Assert.Equal(4, uow.Saves);
    }

    [Theory]
    [InlineData(" ", "Başlık", "Metin")]
    [InlineData("Ad", "", "Metin")]
    [InlineData("Ad", "Başlık", " ")]
    public async Task Template_requires_name_title_and_text(string name, string title, string body)
    {
        var repo = new FakePushTemplates();
        var service = new PushTemplateService(repo, new Uow());
        var ex = await Record.ExceptionAsync(() => service.SaveAsync(name, title, body, PushBroadcastScreen.Home));
        Assert.True(ex is AppException or DomainException);
        Assert.Empty(repo.Items);
    }

    [Fact]
    public void Template_rejects_long_texts_and_unknown_screen()
    {
        Assert.Throws<DomainException>(() => PushTemplate.Create(new string('a', PushTemplate.NameMax + 1), "B", "M", PushBroadcastScreen.Home));
        Assert.Throws<DomainException>(() => PushTemplate.Create("Ad", new string('a', PushBroadcastService.TitleMax + 1), "M", PushBroadcastScreen.Home));
        Assert.Throws<DomainException>(() => PushTemplate.Create("Ad", "B", new string('a', PushBroadcastService.BodyMax + 1), PushBroadcastScreen.Home));
        Assert.Throws<DomainException>(() => PushTemplate.Create("Ad", "B", "M", (PushBroadcastScreen)99));
    }

    private sealed class FakePushTemplates : IPushTemplateRepository
    {
        public List<PushTemplate> Items { get; } = [];
        public Task<IReadOnlyList<PushTemplate>> ListAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<PushTemplate>>(Items.OrderBy(t => t.Name, StringComparer.Ordinal).ToList());
        public Task<PushTemplate?> GetAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Items.FirstOrDefault(t => t.Id == id));
        public Task<PushTemplate?> GetByNameAsync(string name, CancellationToken ct = default) =>
            Task.FromResult(Items.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)));
        public void Add(PushTemplate template) => Items.Add(template);
        public void Remove(PushTemplate template) => Items.Remove(template);
    }

    // ---------------- yardımcılar ----------------

    private sealed class People(List<Customer> people) : ICustomerRepository
    {
        public Task<Customer?> GetByEmailAsync(Email email, CancellationToken ct = default) =>
            Task.FromResult(people.FirstOrDefault(c => c.Email.Value == email.Value));
        public Task<Customer?> GetAsync(Guid id, CancellationToken ct = default) => Task.FromResult(people.FirstOrDefault(c => c.Id == id));
        public Task<IReadOnlyList<Customer>> ListUnconfirmedRegisteredAsync(DateTime fromUtc, DateTime toUtc, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Customer>>([]);
        public Task<Customer?> GetByGoogleSubjectAsync(string googleSubject, CancellationToken ct = default) => Task.FromResult<Customer?>(null);
        public Task<bool> EmailExistsAsync(Email email, CancellationToken ct = default) => Task.FromResult(false);
        public Task<bool> PhoneExistsAsync(PhoneNumber phone, Guid? exceptCustomerId = null, CancellationToken ct = default) => Task.FromResult(false);
        public Task<IReadOnlyList<Customer>> ListByPhoneAsync(PhoneNumber phone, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Customer>>([]);
        public Task<Customer?> GetByReferralCodeAsync(string referralCode, CancellationToken ct = default) => Task.FromResult<Customer?>(null);
        public Task<bool> ReferralCodeExistsAsync(string referralCode, CancellationToken ct = default) => Task.FromResult(false);
        public Task<int> CountReferredAsync(Guid referrerId, CancellationToken ct = default) => Task.FromResult(0);
        public void Add(Customer c) => people.Add(c);
    }

    private static (PushDeviceService Service, FakePushDevices Devices, Uow Uow) DeviceService()
    {
        var devices = new FakePushDevices();
        var uow = new Uow();
        return (new PushDeviceService(devices, uow), devices, uow);
    }

    private static (NotificationService Service, Store Store, Customer Customer, FakePushDevices Devices) Notifications()
    {
        var customer = Customer.Register("Ayşe Yılmaz", new Email("ayse@example.test"), new PhoneNumber("05551234567"), "hash");
        var store = new Store();
        var devices = new FakePushDevices();
        return (new NotificationService(store, new OneCustomer(customer), devices, new Uow()), store, customer, devices);
    }

    private sealed class Uow : IUnitOfWork
    {
        public int Saves { get; private set; }
        public Task<int> SaveChangesAsync(CancellationToken ct = default) { Saves++; return Task.FromResult(0); }
    }

    private sealed class Store : INotificationRepository
    {
        public NotificationSettings Settings { get; } = NotificationSettings.CreateDefault();
        public List<Notification> Added { get; } = [];
        public Task<Notification?> GetAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Added.FirstOrDefault(n => n.Id == id));
        public Task<IReadOnlyList<Notification>> ListDueAsync(DateTime now, int maxCount, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Notification>>(Added.Where(n => n.Status == NotificationStatus.Pending).Take(maxCount).ToList());
        public Task<(IReadOnlyList<Notification> Items, int Total)> SearchAsync(NotificationChannel? channel, NotificationStatus? status,
            int page, int pageSize, CancellationToken ct = default) => Task.FromResult<(IReadOnlyList<Notification>, int)>((Added, Added.Count));
        public Task<NotificationSettings?> GetSettingsAsync(CancellationToken ct = default) => Task.FromResult<NotificationSettings?>(Settings);
        public Task<bool> ExistsForCustomerAsync(NotificationType type, Guid customerId, CancellationToken ct = default) => Task.FromResult(false);
        public void Add(Notification notification) => Added.Add(notification);
        public void AddSettings(NotificationSettings settings) { }
    }

    private sealed class OneCustomer(Customer customer) : ICustomerRepository
    {
        public Task<Customer?> GetAsync(Guid id, CancellationToken ct = default) => Task.FromResult(id == customer.Id ? customer : null);
        public Task<IReadOnlyList<Customer>> ListUnconfirmedRegisteredAsync(DateTime fromUtc, DateTime toUtc, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Customer>>([]);
        public Task<Customer?> GetByEmailAsync(Email email, CancellationToken ct = default) => Task.FromResult<Customer?>(null);
        public Task<Customer?> GetByGoogleSubjectAsync(string googleSubject, CancellationToken ct = default) => Task.FromResult<Customer?>(null);
        public Task<bool> EmailExistsAsync(Email email, CancellationToken ct = default) => Task.FromResult(false);
        public Task<bool> PhoneExistsAsync(PhoneNumber phone, Guid? exceptCustomerId = null, CancellationToken ct = default) => Task.FromResult(false);
        public Task<IReadOnlyList<Customer>> ListByPhoneAsync(PhoneNumber phone, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Customer>>([]);
        public Task<Customer?> GetByReferralCodeAsync(string referralCode, CancellationToken ct = default) => Task.FromResult<Customer?>(null);
        public Task<bool> ReferralCodeExistsAsync(string referralCode, CancellationToken ct = default) => Task.FromResult(false);
        public Task<int> CountReferredAsync(Guid referrerId, CancellationToken ct = default) => Task.FromResult(0);
        public void Add(Customer c) { }
    }

    private sealed class Pusher(Func<string, SendResult> result) : IPushSender
    {
        public List<(string Token, string Title, string Body, IReadOnlyDictionary<string, string> Data)> Sent { get; } = [];
        public bool IsSimulation => true;
        public string ProviderName => "test";
        public Task<SendResult> SendAsync(string deviceToken, string title, string body, IReadOnlyDictionary<string, string> data,
            CancellationToken ct = default)
        {
            var r = result(deviceToken);
            if (r.Success) Sent.Add((deviceToken, title, body, data));
            return Task.FromResult(r);
        }
    }

    private sealed class NoSms : ISmsSender
    {
        public bool IsSimulation => true;
        public string ProviderName => "test";
        public Task<SendResult> SendAsync(string phoneNumber, string message, CancellationToken ct = default) => throw new InvalidOperationException();
    }

    private sealed class NoEmail : IEmailSender
    {
        public bool IsSimulation => true;
        public string ProviderName => "test";
        public Task<SendResult> SendAsync(string to, string subject, string textBody, string htmlBody, CancellationToken ct = default) =>
            throw new InvalidOperationException();
    }
}
