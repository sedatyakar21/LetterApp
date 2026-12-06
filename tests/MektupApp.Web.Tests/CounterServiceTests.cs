using System.Text;
using MektupApp.Application.Abstractions;
using MektupApp.Application.Counters;
using MektupApp.Domain.Counters;

namespace MektupApp.Web.Tests;

public class CounterServiceTests
{
    private static readonly Guid Ayse = Guid.NewGuid();
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0, 16, 1, 2, 3];
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0];

    private readonly Repo _repo = new();
    private readonly Files _files = new();
    private CounterService Service() => new(_repo, _files, new UnitOfWork());

    private static SaveCounterCommand Cmd(string top = "Sensiz") =>
        new(new DateTime(2025, 3, 1, 21, 0, 0, DateTimeKind.Utc), CounterMode.Since, top, "Geçti", "❤️", "😔");

    [Fact]
    public async Task Save_creates_once_then_updates_the_same_counter()
    {
        var s = Service();
        Assert.Null(await s.GetAsync(Ayse));
        await s.SaveAsync(Ayse, Cmd());
        var dto = await s.SaveAsync(Ayse, Cmd("Seni özledim"));
        Assert.Single(_repo.Items);
        Assert.Equal("Seni özledim", dto.TopText);
        Assert.Equal(DateTimeKind.Utc, dto.Date.Kind);
        Assert.False(dto.HasImage);
    }

    [Fact]
    public async Task Image_requires_a_saved_counter() =>
        await Assert.ThrowsAsync<AppException>(() => Service().SetImageAsync(Ayse, new MemoryStream(Jpeg), Jpeg.Length));

    [Fact]
    public async Task Non_image_content_is_rejected_even_if_small()
    {
        var s = Service();
        await s.SaveAsync(Ayse, Cmd());
        var html = Encoding.ASCII.GetBytes("<html><script>alert(1)</script>");
        await Assert.ThrowsAsync<AppException>(() => s.SetImageAsync(Ayse, new MemoryStream(html), html.Length));
        Assert.Empty(_files.Stored);
    }

    [Fact]
    public async Task Too_large_image_is_rejected() =>
        await Assert.ThrowsAsync<AppException>(() => Service().SetImageAsync(Ayse, Stream.Null, CounterService.MaxImageBytes + 1));

    [Fact]
    public async Task Replacing_image_deletes_old_file_and_changes_version()
    {
        var s = Service();
        await s.SaveAsync(Ayse, Cmd());
        var first = await s.SetImageAsync(Ayse, new MemoryStream(Jpeg), Jpeg.Length);
        var second = await s.SetImageAsync(Ayse, new MemoryStream(Png), Png.Length);

        Assert.NotEqual(first.ImageVersion, second.ImageVersion);
        Assert.Single(_files.Stored);
        Assert.EndsWith(".png", _files.Stored.Keys.Single());
        var image = await s.OpenImageAsync(Ayse);
        Assert.Equal("image/png", image!.Value.ContentType);
    }

    [Fact]
    public async Task Image_is_served_only_to_its_owner()
    {
        var s = Service();
        await s.SaveAsync(Ayse, Cmd());
        await s.SetImageAsync(Ayse, new MemoryStream(Jpeg), Jpeg.Length);
        Assert.NotNull(await s.OpenImageAsync(Ayse));
        Assert.Null(await s.OpenImageAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task Removing_image_or_counter_deletes_the_file()
    {
        var s = Service();
        await s.SaveAsync(Ayse, Cmd());
        await s.SetImageAsync(Ayse, new MemoryStream(Jpeg), Jpeg.Length);
        var dto = await s.RemoveImageAsync(Ayse);
        Assert.False(dto.HasImage);
        Assert.Empty(_files.Stored);

        await s.SetImageAsync(Ayse, new MemoryStream(Jpeg), Jpeg.Length);
        await s.DeleteAsync(Ayse);
        Assert.Empty(_repo.Items);
        Assert.Empty(_files.Stored);
        await s.DeleteAsync(Ayse); // olmayan sayacı silmek hata vermez
    }

    private sealed class Repo : ILoveCounterRepository
    {
        public List<LoveCounter> Items { get; } = [];
        public Task<LoveCounter?> GetByCustomerAsync(Guid customerId, CancellationToken ct = default) =>
            Task.FromResult(Items.FirstOrDefault(c => c.CustomerId == customerId));
        public void Add(LoveCounter counter) => Items.Add(counter);
        public void Remove(LoveCounter counter) => Items.Remove(counter);
    }

    private sealed class Files : IFileStorage
    {
        public Dictionary<string, byte[]> Stored { get; } = [];
        public async Task<string> SaveAsync(Stream content, string extension, CancellationToken ct = default)
        {
            using var ms = new MemoryStream();
            await content.CopyToAsync(ms, ct);
            var key = $"{Guid.NewGuid():N}{extension}";
            Stored[key] = ms.ToArray();
            return key;
        }
        public Task<Stream?> OpenAsync(string key, CancellationToken ct = default) =>
            Task.FromResult<Stream?>(Stored.TryGetValue(key, out var b) ? new MemoryStream(b) : null);
        public Task DeleteAsync(string key, CancellationToken ct = default)
        {
            Stored.Remove(key);
            return Task.CompletedTask;
        }
    }

    private sealed class UnitOfWork : IUnitOfWork
    {
        public Task<int> SaveChangesAsync(CancellationToken ct = default) => Task.FromResult(0);
    }
}
