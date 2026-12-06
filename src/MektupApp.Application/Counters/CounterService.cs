using MektupApp.Application.Abstractions;
using MektupApp.Domain.Counters;

namespace MektupApp.Application.Counters;

/// <param name="Date">Sayılan an (UTC).</param>
/// <param name="ImageVersion">Fotoğraf değiştikçe değişir (önbellek için); fotoğraf yoksa null.</param>
public sealed record CounterDto(DateTime Date, CounterMode Mode, string TopText, string BottomText,
    string TopEmoji, string BottomEmoji, string? ImageVersion, DateTime UpdatedAt)
{
    public bool HasImage => ImageVersion is not null;
}

public sealed record SaveCounterCommand(DateTime Date, CounterMode Mode, string? TopText, string? BottomText, string? TopEmoji, string? BottomEmoji);

/// <summary>
/// Üyenin özlem sayacı: web sitesi ve mobil uygulama aynı kaydı kullanır. Arka plan fotoğrafı herkese açık değildir;
/// yalnızca sahibine verilir.
/// </summary>
public sealed class CounterService(ILoveCounterRepository counters, IFileStorage files, IUnitOfWork unitOfWork)
{
    public const long MaxImageBytes = 5 * 1024 * 1024;

    public async Task<CounterDto?> GetAsync(Guid customerId, CancellationToken ct = default) =>
        await counters.GetByCustomerAsync(customerId, ct) is { } c ? ToDto(c) : null;

    public async Task<CounterDto> SaveAsync(Guid customerId, SaveCounterCommand cmd, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var counter = await counters.GetByCustomerAsync(customerId, ct);
        if (counter is null)
        {
            counter = LoveCounter.Create(customerId, cmd.Date, cmd.Mode, cmd.TopText, cmd.BottomText, cmd.TopEmoji, cmd.BottomEmoji, now);
            counters.Add(counter);
        }
        else
            counter.Update(cmd.Date, cmd.Mode, cmd.TopText, cmd.BottomText, cmd.TopEmoji, cmd.BottomEmoji, now);
        await unitOfWork.SaveChangesAsync(ct);
        return ToDto(counter);
    }

    /// <summary>Arka plan fotoğrafını değiştirir (JPG, PNG veya WEBP; en fazla 5 MB). Önce sayaç kaydedilmiş olmalıdır.</summary>
    public async Task<CounterDto> SetImageAsync(Guid customerId, Stream content, long length, CancellationToken ct = default)
    {
        if (length is <= 0 or > MaxImageBytes) throw new AppException("Fotoğraf boyutu en fazla 5 MB olabilir.");
        var counter = await LoadAsync(customerId, ct);

        // Uzantıya değil içeriğe bakılır: yalnızca gerçek JPG / PNG / WEBP kabul edilir.
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, ct);
        if (buffer.Length > MaxImageBytes) throw new AppException("Fotoğraf boyutu en fazla 5 MB olabilir.");
        var ext = ImageExtension(buffer.GetBuffer().AsSpan(0, (int)buffer.Length))
                  ?? throw new AppException("Sadece JPG, PNG veya WEBP fotoğraf yükleyebilirsiniz.");
        buffer.Position = 0;

        var key = await files.SaveAsync(buffer, ext, ct);
        string? old;
        try
        {
            old = counter.SetImage(key, DateTime.UtcNow);
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch
        {
            await files.DeleteAsync(key, ct);
            throw;
        }
        if (old is not null) await files.DeleteAsync(old, ct);
        return ToDto(counter);
    }

    public async Task<CounterDto> RemoveImageAsync(Guid customerId, CancellationToken ct = default)
    {
        var counter = await LoadAsync(customerId, ct);
        var old = counter.SetImage(null, DateTime.UtcNow);
        await unitOfWork.SaveChangesAsync(ct);
        if (old is not null) await files.DeleteAsync(old, ct);
        return ToDto(counter);
    }

    public async Task DeleteAsync(Guid customerId, CancellationToken ct = default)
    {
        if (await counters.GetByCustomerAsync(customerId, ct) is not { } counter) return;
        var image = counter.ImageKey;
        counters.Remove(counter);
        await unitOfWork.SaveChangesAsync(ct);
        if (image is not null) await files.DeleteAsync(image, ct);
    }

    /// <returns>Üyenin kendi sayacının fotoğrafı; yoksa null.</returns>
    public async Task<(Stream Stream, string ContentType)?> OpenImageAsync(Guid customerId, CancellationToken ct = default)
    {
        if (await counters.GetByCustomerAsync(customerId, ct) is not { ImageKey: { } key }) return null;
        var stream = await files.OpenAsync(key, ct);
        if (stream is null) return null;
        var contentType = Path.GetExtension(key).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".webp" => "image/webp",
            _ => "image/jpeg"
        };
        return (stream, contentType);
    }

    private async Task<LoveCounter> LoadAsync(Guid customerId, CancellationToken ct) =>
        await counters.GetByCustomerAsync(customerId, ct) ?? throw new AppException("Önce sayacınızı kaydedin.");

    /// <summary>Dosyanın ilk baytlarından fotoğraf türü (JPG / PNG / WEBP); tanınmazsa null.</summary>
    public static string? ImageExtension(ReadOnlySpan<byte> content)
    {
        foreach (var ext in (ReadOnlySpan<string>)[".jpg", ".png", ".webp"])
            if (Postcards.ImageSignature.Matches(content, ext)) return ext;
        return null;
    }

    private static CounterDto ToDto(LoveCounter c) => new(
        DateTime.SpecifyKind(c.Date, DateTimeKind.Utc), c.Mode,
        c.TopText ?? "", c.BottomText ?? "", c.TopEmoji ?? "", c.BottomEmoji ?? "",
        c.ImageKey is null ? null : Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(c.ImageKey)))[..12].ToLowerInvariant(),
        DateTime.SpecifyKind(c.UpdatedAt, DateTimeKind.Utc));
}
