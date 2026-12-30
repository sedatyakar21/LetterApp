using MektupApp.Domain.Common;
using MektupApp.Domain.Letters;
using MektupApp.Domain.Radio;

namespace MektupApp.Domain.Tests;

public class SongRequestTests
{
    private static readonly PostalAddress Address = new("Atatürk Cad. 1", "Kadıköy", "İstanbul", null);

    private static Letter NewLetter() =>
        Letter.CreateDraft(Guid.NewGuid(), "Ali", Address, new Recipient("Veli", RecipientType.Standard, null, Address));

    // İstek alan "Gece Kuşu" Pazartesi 21:00 ve Cuma 14:30 (Türkiye saati); "Haberler" istek almaz. İletim yayından 60 dk önce.
    private static RadioStation Radio(bool active = true) => RadioStation.Create("Radyo Umut", "0555 123 45 67", 60,
        [
            new RadioProgram("Gece Kuşu", true, [new RadioSlot(DayOfWeek.Monday, new TimeOnly(21, 0)), new RadioSlot(DayOfWeek.Friday, new TimeOnly(14, 30))]),
            new RadioProgram("Haberler", false, [new RadioSlot(DayOfWeek.Tuesday, new TimeOnly(12, 0))])
        ], 10, active);

    private static DateTime TrUtc(int y, int m, int d, int h, int min) => TurkeyTime.ToUtc(new DateTime(y, m, d, h, min, 0));

    [Theory]
    [InlineData("0555 123 45 67")]
    [InlineData("+90 555 123 45 67")]
    [InlineData("5551234567")]
    public void Phone_is_normalized(string phone) => Assert.Equal("5551234567", RadioStation.NormalizePhone(phone));

    [Fact]
    public void Landline_phone_is_rejected() => Assert.Throws<DomainException>(() => RadioStation.NormalizePhone("0212 123 45 67"));

    [Fact]
    public void Times_are_parsed_sorted_and_deduplicated()
    {
        var times = RadioSlot.ParseTimes("23.30, 21:00 21:00");
        Assert.Equal([new TimeOnly(21, 0), new TimeOnly(23, 30)], times);
        Assert.Equal("21:00, 23:30", RadioSlot.FormatTimes(times));
        Assert.Equal([new TimeOnly(9, 0)], RadioSlot.ParseTimes("9"));
        Assert.Throws<DomainException>(() => RadioSlot.ParseTimes("25:00"));
        Assert.Throws<DomainException>(() => RadioSlot.ParseTimes("akşam"));
    }

    [Fact]
    public void Active_radio_needs_a_program_that_takes_requests()
    {
        Assert.Throws<DomainException>(() => RadioStation.Create("Radyo", "05551234567", 60, [], 0, isActive: true));
        Assert.Throws<DomainException>(() => RadioStation.Create("Radyo", "05551234567", 60,
            [new RadioProgram("Haberler", false, [new RadioSlot(DayOfWeek.Monday, new TimeOnly(9, 0))])], 0, isActive: true));
        // İstek alan program saatsiz olamaz; aynı saat iki istek programında olamaz.
        Assert.Throws<DomainException>(() => RadioStation.Create("Radyo", "05551234567", 60, [new RadioProgram("Gece", true, [])], 0, false));
        var slot = new RadioSlot(DayOfWeek.Monday, new TimeOnly(21, 0));
        Assert.Throws<DomainException>(() => RadioStation.Create("Radyo", "05551234567", 60,
            [new RadioProgram("A", true, [slot]), new RadioProgram("B", true, [slot])], 0));
    }

    [Fact]
    public void Programs_round_trip_and_only_request_programs_give_slots()
    {
        var r = Radio();
        Assert.Equal(["Gece Kuşu", "Haberler"], r.Programs.Select(p => p.Name));
        Assert.False(r.Programs[1].AcceptsRequests);
        Assert.Equal(2, r.Slots.Count);
        Assert.DoesNotContain(new RadioSlot(DayOfWeek.Tuesday, new TimeOnly(12, 0)), r.Slots);
    }

    [Fact]
    public void Upcoming_air_times_skip_slots_too_close_to_forwarding()
    {
        var r = Radio();
        // 2026-12-28 Pazartesi 19:50: 21:00 yayınının iletimi 20:00'de, 15 dk'dan az kaldı → bu hafta sunulmaz.
        var now = TrUtc(2026, 12, 28, 19, 50);
        var times = r.UpcomingAirTimes(now);
        Assert.Equal(new RadioAirTime(TrUtc(2027, 1, 1, 14, 30), "Gece Kuşu"), times[0]);   // Cuma
        Assert.Equal(TrUtc(2027, 1, 4, 21, 0), times[1].AirAtUtc);    // sonraki Pazartesi (Salı haberleri istek almaz)
        Assert.All(times, t => Assert.True(t.AirAtUtc <= now.AddDays(RadioStation.OfferDays + 1)));
        Assert.False(r.IsSelectableAirTime(TrUtc(2026, 12, 28, 21, 0), now));
        Assert.False(r.IsSelectableAirTime(TrUtc(2026, 12, 29, 12, 0), now));
        Assert.Equal("Gece Kuşu", r.FindSelectableAirTime(TrUtc(2027, 1, 1, 14, 30), now)?.Program);
        // 19:40'ta (iletime 20 dk) aynı akşamın yayını seçilebilir.
        Assert.Equal(TrUtc(2026, 12, 28, 21, 0), r.UpcomingAirTimes(TrUtc(2026, 12, 28, 19, 40))[0].AirAtUtc);
    }

    [Fact]
    public void Inactive_radio_has_no_selectable_time()
    {
        var r = Radio(active: false);
        Assert.False(r.IsSelectableAirTime(TrUtc(2027, 1, 1, 14, 30), TrUtc(2026, 12, 28, 10, 0)));
    }

    [Fact]
    public void Request_cleans_text_and_builds_song_text()
    {
        var air = TrUtc(2027, 1, 1, 14, 30);
        var req = new LetterSongRequest(Guid.NewGuid(), "Radyo Umut", "  Gesi   Bağları ", "  ", "Sevgilerle\r\nAyşe", air, air.AddHours(-1));
        Assert.Equal("Gesi Bağları", req.Song);
        Assert.Null(req.Artist);
        Assert.Equal("Sevgilerle Ayşe", req.Message);
        Assert.Equal("Gesi Bağları", req.SongText);
        Assert.True(req.SameSlot(req.RadioId, air));
        Assert.Throws<DomainException>(() => new LetterSongRequest(Guid.NewGuid(), "R", "Şarkı", null, null, air, air.AddMinutes(1)));
    }

    [Fact]
    public void Request_is_priced_and_due_only_after_payment()
    {
        var air = TrUtc(2027, 1, 1, 14, 30);
        var letter = NewLetter();
        letter.WriteContent("Merhaba");
        letter.SetSongRequest(new LetterSongRequest(Guid.NewGuid(), "Radyo Umut", "Gesi Bağları", "Neşet Ertaş", null, air, air.AddHours(-1)));
        Assert.Equal(SongRequestStatus.Pending, letter.SongRequestStatus);

        var line = new LetterPricingPolicy().Calculate(letter, PaymentMethod.Card, new PriceList { SongRequest = 40m }).Lines
            .Single(l => l.Description == "Radyo istek parça");
        Assert.Equal(40m, line.Amount.Amount);

        Assert.False(letter.IsSongRequestDue(air));          // ödenmedi
        var before = air.AddDays(-1);
        Assert.False(letter.CanReviewSongRequest(before));   // ödenmeden onaylanamaz
        letter.MarkPaid(new Money(290), PaymentMethod.Card, "REF");
        Assert.False(letter.IsSongRequestDue(air.AddMinutes(-30))); // onaylanmadı
        letter.ApproveSongRequest("admin@ornek.com", before);
        Assert.Equal(SongRequestStatus.Approved, letter.SongRequestStatus);
        Assert.False(letter.IsSongRequestDue(air.AddHours(-2))); // iletim zamanı gelmedi
        Assert.True(letter.IsSongRequestDue(air.AddMinutes(-30)));

        letter.MarkSongRequestForwarded("WhatsApp");
        Assert.Equal(SongRequestStatus.Forwarded, letter.SongRequestStatus);
        Assert.False(letter.IsSongRequestDue(air));
        Assert.Contains(letter.History, h => h.Note.Contains("Radyo Umut"));
    }

    [Fact]
    public void Rejected_request_is_never_forwarded_and_customer_sees_reason()
    {
        var air = TrUtc(2027, 1, 1, 14, 30);
        var letter = NewLetter();
        letter.WriteContent("Merhaba");
        letter.SetSongRequest(new LetterSongRequest(Guid.NewGuid(), "Radyo Umut", "Şarkı", null, null, air, air.AddHours(-1)));
        letter.MarkPaid(new Money(290), PaymentMethod.Card, "REF");

        Assert.Throws<DomainException>(() => letter.RejectSongRequest(" ", "admin", air.AddDays(-1)));
        letter.RejectSongRequest("Uygunsuz ifade", "admin", air.AddDays(-1));
        Assert.Equal(SongRequestStatus.Rejected, letter.SongRequestStatus);
        Assert.False(letter.IsSongRequestDue(air.AddMinutes(-30)));
        Assert.False(letter.IsSongRequestExpiredUnapproved(air.AddMinutes(1)));
        Assert.Contains(letter.History, h => h.Note.Contains("iletilmedi: Uygunsuz ifade"));
        Assert.Throws<DomainException>(() => letter.ApproveSongRequest("admin", air.AddDays(-1)));
    }

    [Fact]
    public void Unapproved_request_expires_at_air_time()
    {
        var air = TrUtc(2027, 1, 1, 14, 30);
        var letter = NewLetter();
        letter.WriteContent("Merhaba");
        letter.SetSongRequest(new LetterSongRequest(Guid.NewGuid(), "Radyo Umut", "Şarkı", null, null, air, air.AddHours(-1)));
        letter.MarkPaid(new Money(290), PaymentMethod.Card, "REF");
        Assert.False(letter.IsSongRequestExpiredUnapproved(air.AddMinutes(-1)));
        Assert.True(letter.IsSongRequestExpiredUnapproved(air));
        Assert.Throws<DomainException>(() => letter.ApproveSongRequest("admin", air)); // yayın saati geçti
    }

    [Fact]
    public void Removing_request_clears_status()
    {
        var air = TrUtc(2027, 1, 1, 14, 30);
        var letter = NewLetter();
        letter.SetSongRequest(new LetterSongRequest(Guid.NewGuid(), "Radyo Umut", "Şarkı", null, null, air, air));
        letter.SetSongRequest(null);
        Assert.Null(letter.SongRequest);
        Assert.Equal(SongRequestStatus.None, letter.SongRequestStatus);
        Assert.DoesNotContain(new LetterPricingPolicy().Calculate(letter, PaymentMethod.Card, new PriceList { SongRequest = 40m }).Lines,
            l => l.Description == "Radyo istek parça");
    }
}
