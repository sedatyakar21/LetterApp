using MektupApp.Application.Abstractions;
using MektupApp.Domain.Letters;
using MektupApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MektupApp.Infrastructure.Carriers;

/// <summary>Taşıyıcı başına sıradaki barkod seri numarasını tutan sayaç (sadece altyapı tablosu).</summary>
public sealed class BarcodeCounter
{
    public string Carrier { get; set; } = string.Empty;
    public long NextSerial { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

/// <summary>
/// PTT'nin tahsis ettiği aralıktan sıradaki barkodu üretir. Sayaç veritabanında tutulur;
/// eşzamanlı iki istek aynı numarayı alamaz (RowVersion çakışmasında yeniden denenir).
/// Kullanılmayan (ör. PTT'nin reddettiği) numaralar tekrar verilmez; bu kasıtlıdır.
/// </summary>
public sealed class BarcodeAllocator(AppDbContext db, IOptions<PttOptions> options) : IBarcodeAllocator
{
    private const int MaxAttempts = 5;

    /// <summary>Taahhütlü sayaç eski "PTT" anahtarını korur; APS'nin kendi sayacı vardır.</summary>
    internal static string CounterKey(PostalService service) => service == PostalService.Aps ? "PTT-APS" : "PTT";

    public async Task<string> NextAsync(PostalService service, CancellationToken ct = default)
    {
        var o = options.Value.BarcodeFor(service);
        var label = service == PostalService.Aps ? "APS" : "Taahhütlü";
        var section = service == PostalService.Aps ? "Ptt:ApsBarcode" : "Ptt:Barcode";
        if (o.RangeEnd <= 0 || o.RangeEnd < o.RangeStart)
            throw new AppException($"PTT {label} barkod aralığı tanımlı değil. {section} ayarlarını girin.");

        var key = CounterKey(service);
        for (var attempt = 1; ; attempt++)
        {
            var counter = await db.Set<BarcodeCounter>().FirstOrDefaultAsync(c => c.Carrier == key, ct);
            if (counter is null)
            {
                counter = new BarcodeCounter { Carrier = key, NextSerial = o.RangeStart };
                db.Add(counter);
            }
            if (counter.NextSerial < o.RangeStart) counter.NextSerial = o.RangeStart; // aralık değiştiyse
            if (counter.NextSerial > o.RangeEnd)
                throw new AppException($"PTT {label} barkod aralığı doldu. PTT'den yeni aralık alıp {section} ayarlarını güncelleyin.");

            var serial = counter.NextSerial;
            counter.NextSerial++;
            try
            {
                await db.SaveChangesAsync(ct);
                return Format(o, serial);
            }
            catch (DbUpdateException) when (attempt < MaxAttempts)
            {
                // Başka bir istek aynı anda sayacı ilerletti: güncel değeri okuyup tekrar dene.
                db.Entry(counter).State = EntityState.Detached;
            }
        }
    }

    internal static string Format(BarcodeOptions o, long serial) => o.Format.ToUpperInvariant() switch
    {
        "PTT13" => TrackingCode.BuildPtt13(serial),
        "CARGO" => TrackingCode.Normalize($"{o.Prefix}{serial:00000000000}"),
        _ => TrackingCode.BuildS10(o.Prefix, serial, o.Suffix)
    };
}
