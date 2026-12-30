using System.Globalization;
using System.Text.Json;
using MektupApp.Domain.Common;

namespace MektupApp.Domain.Radio;

/// <summary>Programın haftalık yayın saati (Türkiye saatiyle).</summary>
public sealed record RadioSlot(DayOfWeek Day, TimeOnly Time)
{
    /// <summary>"21:00, 23:30" gibi virgülle ayrılmış saatleri okur (boş: saat yok). Hatalı saat <see cref="DomainException"/> verir.</summary>
    public static IReadOnlyList<TimeOnly> ParseTimes(string? text)
    {
        var result = new List<TimeOnly>();
        foreach (var part in (text ?? "").Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries))
        {
            var s = part.Trim().Replace('.', ':');
            if (!TimeOnly.TryParseExact(s, ["H:mm", "HH:mm", "%H"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var t))
                throw new DomainException($"\"{part.Trim()}\" geçerli bir saat değil. Saatleri 21:00 biçiminde, virgülle ayırarak yazın.");
            if (!result.Contains(t)) result.Add(t);
        }
        return result.Order().ToList();
    }

    public static string FormatTimes(IEnumerable<TimeOnly> times) =>
        string.Join(", ", times.Order().Select(t => t.ToString("HH:mm", CultureInfo.InvariantCulture)));
}

/// <summary>Radyonun programı: adı, istek parça alıp almadığı ve haftalık yayın saatleri.</summary>
public sealed record RadioProgram(string Name, bool AcceptsRequests, IReadOnlyList<RadioSlot> Slots)
{
    public const int NameMax = 80;
}

/// <summary>Müşteriye sunulan yayın: an (UTC) ve programın adı.</summary>
public sealed record RadioAirTime(DateTime AirAtUtc, string Program);

/// <summary>
/// İstek parça gönderilebilen radyo (yönetim → Radyolar). Radyonun programları girilir; müşteri yalnızca istek alan
/// programların yaklaşan yayın saatlerinden birini seçer. İstek, yayından <see cref="ForwardLeadMinutes"/> dakika önce
/// radyonun WhatsApp hattına iletilir.
/// </summary>
public sealed class RadioStation : AggregateRoot
{
    public const int NameMax = 80;
    public const int ScheduleMax = 4000;
    public const int MaxLeadMinutes = 7 * 24 * 60;
    public const int MaxPrograms = 20;
    public const int MaxSlots = 100;
    /// <summary>Müşteriye kaç günlük yayın saati sunulur.</summary>
    public const int OfferDays = 14;
    /// <summary>İletim zamanına bundan az kalmış yayın saati seçilemez (ödeme ve hazırlık payı).</summary>
    public static readonly TimeSpan MinPreparation = TimeSpan.FromMinutes(15);

    private RadioStation() { } // EF Core

    public string Name { get; private set; } = string.Empty;
    /// <summary>İsteklerin iletileceği WhatsApp numarası (5XXXXXXXXX).</summary>
    public string WhatsAppPhone { get; private set; } = string.Empty;
    public bool IsActive { get; private set; }
    public int SortOrder { get; private set; }
    /// <summary>İstek yayından kaç dakika önce radyoya iletilir.</summary>
    public int ForwardLeadMinutes { get; private set; }
    /// <summary>Programlar (JSON): [{"n":"Gece Kuşu","r":true,"s":["1@21:00","5@14:30"]}] (gün: 0 Pazar … 6 Cumartesi).</summary>
    public string Schedule { get; private set; } = "[]";
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    public IReadOnlyList<RadioProgram> Programs => ParseSchedule(Schedule);
    /// <summary>İstek alan programların yayın saatleri.</summary>
    public IReadOnlyList<RadioSlot> Slots => Programs.Where(p => p.AcceptsRequests).SelectMany(p => p.Slots).ToList();
    public TimeSpan ForwardLead => TimeSpan.FromMinutes(ForwardLeadMinutes);

    public static RadioStation Create(string name, string whatsAppPhone, int forwardLeadMinutes, IEnumerable<RadioProgram> programs,
        int sortOrder, bool isActive = true)
    {
        var r = new RadioStation { Id = Guid.NewGuid(), CreatedAt = DateTime.UtcNow };
        r.Update(name, whatsAppPhone, forwardLeadMinutes, programs, sortOrder, isActive);
        return r;
    }

    public void Update(string name, string whatsAppPhone, int forwardLeadMinutes, IEnumerable<RadioProgram> programs, int sortOrder, bool isActive)
    {
        Name = Guard.Required(name, "Radyo adı", NameMax);
        WhatsAppPhone = NormalizePhone(whatsAppPhone);
        if (forwardLeadMinutes is < 0 or > MaxLeadMinutes)
            throw new DomainException("İletim süresi 0 ile 7 gün arasında olmalıdır.");
        ForwardLeadMinutes = forwardLeadMinutes;

        var list = new List<RadioProgram>();
        foreach (var p in programs ?? [])
        {
            var programName = Guard.Required(p.Name, "Program adı", RadioProgram.NameMax);
            if (list.Any(x => string.Equals(x.Name, programName, StringComparison.CurrentCultureIgnoreCase)))
                throw new DomainException($"\"{programName}\" programı iki kez girilmiş.");
            var slots = (p.Slots ?? []).Distinct().OrderBy(s => s.Day).ThenBy(s => s.Time).ToList();
            if (p.AcceptsRequests && slots.Count == 0)
                throw new DomainException($"İstek alan \"{programName}\" programı için en az bir yayın saati girin.");
            list.Add(new RadioProgram(programName, p.AcceptsRequests, slots));
        }
        if (list.Count > MaxPrograms) throw new DomainException($"En fazla {MaxPrograms} program girilebilir.");
        var requestSlots = list.Where(p => p.AcceptsRequests).SelectMany(p => p.Slots).ToList();
        if (requestSlots.Count > MaxSlots) throw new DomainException($"İstek alan programlarda en fazla {MaxSlots} yayın saati olabilir.");
        if (requestSlots.GroupBy(s => s).FirstOrDefault(g => g.Count() > 1) is { } clash)
            throw new DomainException($"{CultureInfo.GetCultureInfo("tr-TR").DateTimeFormat.GetDayName(clash.Key.Day)} " +
                $"{clash.Key.Time:HH\\:mm} saati istek alan iki programda var; her saat tek programa ait olmalı.");
        if (isActive && requestSlots.Count == 0)
            throw new DomainException("Radyoyu açmak için istek alan en az bir program ve yayın saati girin.");

        Schedule = JsonSerializer.Serialize(list.Select(p => new StoredProgram(p.Name, p.AcceptsRequests,
            p.Slots.Select(s => $"{(int)s.Day}@{s.Time.ToString("HH:mm", CultureInfo.InvariantCulture)}").ToArray())));
        if (Schedule.Length > ScheduleMax) throw new DomainException("Program listesi çok uzun; bazı programları kısaltın.");
        SortOrder = sortOrder;
        IsActive = isActive;
        UpdatedAt = DateTime.UtcNow;
    }

    public void SetActive(bool active)
    {
        if (active && Slots.Count == 0) throw new DomainException("Radyoyu açmak için istek alan en az bir program ve yayın saati girin.");
        IsActive = active;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>İstek iletilme anı: yayın saatinden <see cref="ForwardLeadMinutes"/> önce.</summary>
    public DateTime ForwardAtFor(DateTime airAtUtc) => airAtUtc - ForwardLead;

    /// <summary>
    /// Müşteriye sunulan yaklaşan yayınlar (UTC, artan sırada): istek alan programların önümüzdeki <see cref="OfferDays"/>
    /// gündeki saatlerinden, iletim anına en az <see cref="MinPreparation"/> kalanlar.
    /// </summary>
    public IReadOnlyList<RadioAirTime> UpcomingAirTimes(DateTime nowUtc)
    {
        var programs = Programs.Where(p => p.AcceptsRequests).ToList();
        var today = TurkeyTime.FromUtc(nowUtc).Date;
        var result = new List<RadioAirTime>();
        for (var d = 0; d <= OfferDays; d++)
        {
            var day = today.AddDays(d);
            foreach (var p in programs)
                foreach (var s in p.Slots.Where(s => s.Day == day.DayOfWeek))
                {
                    var airUtc = TurkeyTime.ToUtc(day + s.Time.ToTimeSpan());
                    if (ForwardAtFor(airUtc) >= nowUtc + MinPreparation) result.Add(new RadioAirTime(airUtc, p.Name));
                }
        }
        return result.OrderBy(a => a.AirAtUtc).ToList();
    }

    /// <summary>Seçilebilir yayınsa programı, değilse null.</summary>
    public RadioAirTime? FindSelectableAirTime(DateTime airAtUtc, DateTime nowUtc)
    {
        if (!IsActive) return null;
        var air = DateTime.SpecifyKind(airAtUtc, DateTimeKind.Utc);
        return UpcomingAirTimes(nowUtc).FirstOrDefault(a => a.AirAtUtc == air);
    }

    public bool IsSelectableAirTime(DateTime airAtUtc, DateTime nowUtc) => FindSelectableAirTime(airAtUtc, nowUtc) is not null;

    /// <summary>05xx / +90 / boşluklu yazımları 5XXXXXXXXX biçimine çevirir.</summary>
    public static string NormalizePhone(string? phone)
    {
        var digits = new string((phone ?? "").Where(char.IsAsciiDigit).ToArray());
        if (digits.StartsWith("90") && digits.Length == 12) digits = digits[2..];
        if (digits.StartsWith('0') && digits.Length == 11) digits = digits[1..];
        if (digits.Length != 10 || digits[0] != '5')
            throw new DomainException("WhatsApp numarası 05XX XXX XX XX biçiminde bir cep telefonu olmalıdır.");
        return digits;
    }

    private sealed record StoredProgram(string N, bool R, string[] S);

    private static IReadOnlyList<RadioProgram> ParseSchedule(string schedule)
    {
        StoredProgram[]? stored;
        try { stored = JsonSerializer.Deserialize<StoredProgram[]>(string.IsNullOrWhiteSpace(schedule) ? "[]" : schedule); }
        catch (JsonException) { return []; }
        return (stored ?? []).Select(p => new RadioProgram(p.N, p.R, (p.S ?? []).Select(ParseSlot).OfType<RadioSlot>().ToList())).ToList();
    }

    private static RadioSlot? ParseSlot(string text)
    {
        var bits = text.Split('@');
        return bits.Length == 2 && int.TryParse(bits[0], out var day) && day is >= 0 and <= 6
               && TimeOnly.TryParseExact(bits[1], "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
            ? new RadioSlot((DayOfWeek)day, time) : null;
    }
}

public interface IRadioStationRepository
{
    Task<IReadOnlyList<RadioStation>> ListAsync(bool activeOnly, CancellationToken ct = default);
    Task<RadioStation?> GetAsync(Guid id, CancellationToken ct = default);
    /// <summary>Bu radyo bir mektupta istek parça olarak seçilmiş mi (seçilmişse silinemez, yalnızca kapatılır).</summary>
    Task<bool> IsUsedAsync(Guid id, CancellationToken ct = default);
    void Add(RadioStation station);
    void Remove(RadioStation station);
}
