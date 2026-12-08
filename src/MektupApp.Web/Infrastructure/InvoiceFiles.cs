using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Net.Http.Headers;

namespace MektupApp.Web.Infrastructure;

/// <summary>
/// Fatura dosyasını tarayıcıda açılacak şekilde sunar. HTML / XML faturalar (e-Arşiv / e-Fatura) sitenin kendi adresinden
/// açıldığı için içlerindeki betikler çalıştırılmaz: Content-Security-Policy "sandbox" sayfayı ayrı, yetkisiz bir köke
/// koyar (çerezlere / oturuma erişemez, form gönderemez); yalnızca satır içi stiller ve gömülü (data:) görseller yüklenir.
/// </summary>
public static class InvoiceFiles
{
    private static readonly FileExtensionContentTypeProvider ContentTypes = new();

    private const string MarkupPolicy =
        "sandbox; default-src 'none'; style-src 'unsafe-inline'; img-src data:; font-src data:";

    public static IActionResult Serve(ControllerBase controller, Stream stream, string fileName)
    {
        var response = controller.Response;
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        if (!ContentTypes.TryGetContentType(fileName, out var contentType)) contentType = "application/octet-stream";
        if (ext is ".html" or ".htm" or ".xml")
        {
            response.Headers.ContentSecurityPolicy = MarkupPolicy;
            if (ext == ".xml") contentType = "text/xml";
        }
        response.Headers.XContentTypeOptions = "nosniff";
        response.Headers.CacheControl = "private, no-store";
        // Tarayıcıda açılsın; kaydedilirse asıl dosya adı kullanılsın (Türkçe karakterler için filename* de yazılır).
        var disposition = new ContentDispositionHeaderValue("inline");
        disposition.SetHttpFileName(fileName);
        response.Headers.ContentDisposition = disposition.ToString();
        return controller.File(stream, contentType);
    }
}
