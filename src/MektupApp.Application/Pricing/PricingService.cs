using MektupApp.Application.Abstractions;
using MektupApp.Application.Postcards;
using MektupApp.Domain.Letters;

namespace MektupApp.Application.Pricing;

public sealed record PricingInfoDto(PriceList Prices, DateTime UpdatedAt, string? UpdatedBy);

/// <summary>Ekstralar adımında sunulan takvim: ayarlar, metinler ve yüklenen dosyalar.</summary>
/// <param name="HasPreview">Önizleme görseli yüklü mü (açmak için gerekir).</param>
/// <param name="PrintFileName">Basılacak dosyanın özgün adı (yüklenmediyse null).</param>
/// <param name="UpdatedAt">Görseller son değiştiğinde (adreslerde önbellek sürümü).</param>
public sealed record CalendarOfferDto(
    bool Enabled,
    decimal Price,
    int FreeMinExtras,
    string Title,
    string? TitleOverride,
    string? Description,
    bool HasPreview,
    string? PrintFileName,
    DateTime? UpdatedAt,
    decimal VatRate)
{
    /// <summary>Müşteriye sunulur: açık ve önizleme görseli var.</summary>
    public bool Offered => Enabled && HasPreview;
    public bool AlwaysFree => Price <= 0;
}

/// <summary>Geçerli fiyat listesini okur ve yönetim panelinden güncellenmesini sağlar.</summary>
public sealed class PricingService(IPricingSettingsRepository settings, IUnitOfWork unitOfWork, PriceList defaults, IFileStorage files)
{
    public static readonly IReadOnlyList<string> AllowedCalendarPrintExtensions = [".pdf", ".jpg", ".jpeg", ".png"];
    public const long MaxCalendarPrintBytes = 30 * 1024 * 1024;

    public async Task<PriceList> GetCurrentAsync(CancellationToken ct = default) =>
        (await settings.GetAsync(ct))?.Prices ?? defaults;

    public async Task<PricingInfoDto> GetInfoAsync(CancellationToken ct = default)
    {
        var s = await settings.GetAsync(ct);
        return s is null
            ? new PricingInfoDto(defaults, DateTime.MinValue, null)
            : new PricingInfoDto(s.Prices, s.UpdatedAt, s.UpdatedBy);
    }

    public async Task UpdateAsync(PriceList prices, string updatedBy, CancellationToken ct = default)
    {
        var s = await LoadOrCreateAsync(ct);
        s.Update(prices, updatedBy);
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>İlk açılışta fiyat kaydı yoksa yapılandırmadaki varsayılanlarla oluşturur.</summary>
    public async Task EnsureInitializedAsync(CancellationToken ct = default)
    {
        if (await settings.GetAsync(ct) is not null) return;
        settings.Add(PricingSettings.Create(defaults));
        await unitOfWork.SaveChangesAsync(ct);
    }

    // ---------------- Takvim ----------------

    public async Task<CalendarOfferDto> GetCalendarAsync(CancellationToken ct = default)
    {
        var s = await settings.GetAsync(ct);
        var p = s?.Prices ?? defaults;
        return new CalendarOfferDto(p.CalendarEnabled, p.Calendar, p.CalendarFreeMinExtras,
            s?.CalendarTitleText ?? PricingSettings.DefaultCalendarTitle, s?.CalendarTitle, s?.CalendarDescription,
            s?.CalendarPreviewKey is not null, s?.CalendarPrintFileName, s?.CalendarUpdatedAt, p.VatRate);
    }

    public async Task UpdateCalendarAsync(bool enabled, decimal price, int freeMinExtras, string? title, string? description,
        string updatedBy, CancellationToken ct = default)
    {
        var s = await LoadOrCreateAsync(ct);
        s.SetCalendar(enabled, price, freeMinExtras, title, description, updatedBy);
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>Müşteriye gösterilen önizleme görseli (JPG / PNG / WEBP, en çok 5 MB).</summary>
    public async Task ReplaceCalendarPreviewAsync(Stream image, string fileName, long length, CancellationToken ct = default)
    {
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        if (!PostcardService.AllowedImageExtensions.Contains(ext))
            throw new AppException("Önizleme görseli JPG, PNG veya WEBP olmalıdır.");
        var buffer = await ReadAsync(image, length, PostcardService.MaxImageBytes, "Önizleme görseli en fazla 5 MB olabilir.", ct);
        await using (buffer)
        {
            if (!ImageSignature.Matches(buffer.GetBuffer().AsSpan(0, (int)Math.Min(buffer.Length, 1024)), ext))
                throw new AppException("Dosya içeriği bir görsel değil ya da uzantısıyla uyuşmuyor.");
            var s = await LoadOrCreateAsync(ct);
            var key = await files.SaveAsync(buffer, ext, ct);
            var old = s.ReplaceCalendarPreview(key);
            await unitOfWork.SaveChangesAsync(ct);
            if (old is not null) await files.DeleteAsync(old, ct);
        }
    }

    /// <summary>Basılacak takvim dosyası (PDF, JPG, PNG; en çok 30 MB).</summary>
    public async Task ReplaceCalendarPrintAsync(Stream content, string fileName, long length, CancellationToken ct = default)
    {
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        if (!AllowedCalendarPrintExtensions.Contains(ext))
            throw new AppException("Baskı dosyası PDF, JPG veya PNG olmalıdır.");
        var buffer = await ReadAsync(content, length, MaxCalendarPrintBytes, "Baskı dosyası en fazla 30 MB olabilir.", ct);
        await using (buffer)
        {
            var head = buffer.GetBuffer().AsSpan(0, (int)Math.Min(buffer.Length, 1024));
            var valid = ext == ".pdf" ? head.StartsWith("%PDF"u8) : ImageSignature.Matches(head, ext);
            if (!valid) throw new AppException("Dosya içeriği uzantısıyla uyuşmuyor.");
            var s = await LoadOrCreateAsync(ct);
            var key = await files.SaveAsync(buffer, ext, ct);
            var old = s.ReplaceCalendarPrint(key, fileName);
            await unitOfWork.SaveChangesAsync(ct);
            if (old is not null) await files.DeleteAsync(old, ct);
        }
    }

    public async Task<(Stream Stream, string Key)?> OpenCalendarPreviewAsync(CancellationToken ct = default) =>
        await OpenAsync((await settings.GetAsync(ct))?.CalendarPreviewKey, ct);

    /// <returns>Dosya, anahtarı (uzantı için) ve özgün adı; yüklenmediyse null.</returns>
    public async Task<(Stream Stream, string Key, string FileName)?> OpenCalendarPrintAsync(CancellationToken ct = default)
    {
        var s = await settings.GetAsync(ct);
        return await OpenAsync(s?.CalendarPrintKey, ct) is { } f ? (f.Stream, f.Key, s!.CalendarPrintFileName ?? "takvim") : null;
    }

    private async Task<(Stream Stream, string Key)?> OpenAsync(string? key, CancellationToken ct)
    {
        if (key is null) return null;
        var stream = await files.OpenAsync(key, ct);
        return stream is null ? null : (stream, key);
    }

    private static async Task<MemoryStream> ReadAsync(Stream content, long length, long max, string tooLarge, CancellationToken ct)
    {
        if (length is <= 0 || length > max) throw new AppException(tooLarge);
        var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, ct);
        if (buffer.Length == 0 || buffer.Length > max)
        {
            await buffer.DisposeAsync();
            throw new AppException(tooLarge);
        }
        buffer.Position = 0;
        return buffer;
    }

    private async Task<PricingSettings> LoadOrCreateAsync(CancellationToken ct)
    {
        if (await settings.GetAsync(ct) is { } s) return s;
        s = PricingSettings.Create(defaults);
        settings.Add(s);
        return s;
    }
}
