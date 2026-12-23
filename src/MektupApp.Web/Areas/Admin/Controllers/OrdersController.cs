using MektupApp.Application.Abstractions;
using MektupApp.Application.Admin;
using MektupApp.Application.Letters;
using MektupApp.Domain.Letters;
using MektupApp.Web.Areas.Admin.Models;
using MektupApp.Web.Models;
using Microsoft.AspNetCore.Mvc;

namespace MektupApp.Web.Areas.Admin.Controllers;

/// <summary>Sipariş (mektup) yönetimi: listeleme, arama, basım / postalama / teslim ve iptal.</summary>
public class OrdersController(IAdminQueries queries, FulfillmentService fulfillment, CarrierShippingService shipping,
    MektupApp.Application.Payments.PaymentService payments) : AdminControllerBase
{
    /// <param name="tumu">"Tümü" sekmesi; durum verilmezse "Taslak" sekmesi açılır.</param>
    public async Task<IActionResult> Index(LetterStatus? status, string? q, bool tumu = false, int page = 1, CancellationToken ct = default)
    {
        if (status is null && !tumu) status = LetterStatus.Draft;
        var result = await queries.SearchLettersAsync(new LetterSearchCriteria(status, q, Page: page), ct);
        var counts = await queries.CountLettersByStatusAsync(ct);
        await SetCarrierInfoAsync(ct);
        return View(new OrdersIndexViewModel { Result = result, Counts = counts, Status = status, Query = q });
    }

    public async Task<IActionResult> Details(Guid id, CancellationToken ct)
    {
        var letter = await fulfillment.GetAsync(id, ct);
        var customer = await queries.GetCustomerAsync(letter.CustomerId, ct);
        await SetCarrierInfoAsync(ct);
        return View(new OrderDetailsViewModel
        {
            Letter = letter,
            Customer = customer,
            Payments = await payments.ListForLetterAsync(id, ct),
            BankTransfer = await payments.GetBankTransferInstructionsAsync(id, null, ct)
        });
    }

    /// <summary>Havale / EFT hesaba geçti: sipariş ödenmiş sayılır, müşteriye "sipariş alındı" bildirimi gider.</summary>
    [HttpPost]
    public async Task<IActionResult> ConfirmBankTransfer(Guid id, CancellationToken ct)
    {
        await payments.ConfirmBankTransferAsync(id, ct);
        return BackWith("Havale / EFT onaylandı; sipariş ödendi olarak işaretlendi.", DetailsUrl(id));
    }

    /// <summary>Havale / EFT gelmedi: sipariş müşterinin taslaklarına döner.</summary>
    [HttpPost]
    public async Task<IActionResult> RejectBankTransfer(Guid id, string? reason, CancellationToken ct)
    {
        await payments.RejectBankTransferAsync(id, reason, ct);
        return BackWith("Havale / EFT reddedildi; sipariş müşterinin taslaklarına döndü.", DetailsUrl(id));
    }

    /// <summary>PTT'de gönderi kaydı açar ve takip numarasını alır (zarfa basılır); mektup Basımda kalır.</summary>
    [HttpPost]
    public async Task<IActionResult> RegisterWithCarrier(Guid id, PostalService service, CancellationToken ct)
    {
        var barcode = await shipping.RegisterAsync(id, service, ct);
        return BackWith($"{shipping.CarrierName} kaydı ({ServiceLabel(service)}) açıldı, takip no: {barcode}. Zarfı basıp {shipping.CarrierName}'ye teslim edince \"Postaya Ver\"e basın.", DetailsUrl(id));
    }

    [HttpPost]
    public async Task<IActionResult> RegisterManyWithCarrier(Guid[] ids, PostalService service, CancellationToken ct)
    {
        if (ids.Length == 0) throw new AppException("Lütfen en az bir sipariş seçin.");
        var result = await shipping.RegisterManyAsync(ids, service, ct);
        if (result.Errors.Count > 0)
            TempData["Error"] = $"{result.Errors.Count} mektup için takip numarası alınamadı: {string.Join(" · ", result.Errors.Distinct().Take(3))}";
        return BackWith($"{result.Shipped} mektup için {shipping.CarrierName} takip numarası ({ServiceLabel(service)}) alındı; mektuplar Basımda.", Url.Action(nameof(Index), new { status = LetterStatus.InProduction })!);
    }

    /// <summary>Takip numarası alınmış mektup PTT'ye teslim edildi: durum Kargoda olur, müşteriye bildirim gider.</summary>
    [HttpPost]
    public async Task<IActionResult> HandOver(Guid id, CancellationToken ct)
    {
        var code = await shipping.HandOverAsync(id, ct);
        return BackWith($"Mektup postaya verildi (takip no: {code}); müşteriye bildirim gönderildi.", DetailsUrl(id));
    }

    [HttpPost]
    public async Task<IActionResult> HandOverMany(Guid[] ids, CancellationToken ct)
    {
        if (ids.Length == 0) throw new AppException("Lütfen en az bir sipariş seçin.");
        var result = await shipping.HandOverManyAsync(ids, ct);
        if (result.Errors.Count > 0)
            TempData["Error"] = $"{result.Errors.Count} mektup postaya verilemedi: {string.Join(" · ", result.Errors.Distinct().Take(3))}";
        return BackWith($"{result.Shipped} mektup postaya verildi.", Url.Action(nameof(Index), new { status = LetterStatus.InProduction })!);
    }

    /// <summary>PTT'deki gönderi kaydını siler (şubede kabul edilmeden önce); takip numarası kalkar, mektup Basımda olur.</summary>
    [HttpPost]
    public async Task<IActionResult> CancelCarrierShipment(Guid id, CancellationToken ct)
    {
        var code = await shipping.CancelShipmentAsync(id, ct);
        return BackWith($"{shipping.CarrierName} kaydı ({code}) iptal edildi; mektup Basımda ve yeniden takip numarası alınabilir.", DetailsUrl(id));
    }

    private static string ServiceLabel(PostalService service) => service == PostalService.Aps ? "APS" : "taahhütlü";

    /// <summary>Mektubun hareketlerini taşıyıcıdan hemen çeker (arka plan senkronizasyonunu beklemeden).</summary>
    [HttpPost]
    public async Task<IActionResult> SyncCarrier(Guid id, CancellationToken ct)
    {
        var r = await shipping.SyncAsync(id, ct);
        var message = r.Error is not null ? $"{shipping.CarrierName} sorgusu: {r.Error}"
            : r.Delivered ? "Mektup teslim edilmiş; durum güncellendi."
            : r.NewMovement ? "Yeni hareket kaydedildi."
            : "Yeni hareket yok.";
        return BackWith(message, DetailsUrl(id));
    }

    private async Task SetCarrierInfoAsync(CancellationToken ct)
    {
        var enabled = await shipping.IsIntegrationEnabledAsync(ct);
        ViewBag.CarrierName = shipping.CarrierName;
        ViewBag.CarrierEnabled = enabled;
        ViewBag.CarrierLabel = enabled ? shipping.EnvironmentLabel : $"{shipping.CarrierName} entegrasyonu kapalı";
        ViewBag.CarrierIsSimulation = shipping.IsSimulation;
    }

    /// <summary>
    /// Baskı sayfası: tek sipariş (/Print/{id}) veya listeden seçilen siparişler (?ids=..&amp;ids=..).
    /// Her siparişin adres etiketi, mektubu, fotoğrafları ve belgeleri (PDF'ler dahil) sırayla basılır.
    /// </summary>
    public async Task<IActionResult> Print(Guid? id, [FromQuery] Guid[] ids, [FromServices] WeightService weightService, CancellationToken ct)
    {
        const int max = 50;
        var all = (id is { } single ? ids.Prepend(single) : ids).Distinct().ToList();
        if (all.Count == 0) throw new AppException("Lütfen yazdırmak için en az bir sipariş seçin.");
        if (all.Count > max) throw new AppException($"Tek seferde en fazla {max} sipariş yazdırılabilir.");

        var letters = new List<LetterDetailsDto>();
        foreach (var letterId in all) letters.Add(await fulfillment.GetAsync(letterId, ct));

        // Zarfa basılan tahmini ağırlık (yönetim panelindeki birim ağırlıklardan).
        var unit = await weightService.GetCurrentAsync(ct);
        ViewBag.Weights = letters.ToDictionary(l => l.Id, l => WeightService.Estimate(l, unit));
        // PTT entegrasyonu kapalıyken zarfa ağırlık ve barkod basılmaz (gönderi PTT kaydıyla verilmiyor).
        ViewBag.CarrierEnabled = await shipping.IsIntegrationEnabledAsync(ct);
        return View(letters);
    }

    [HttpPost]
    public async Task<IActionResult> StartProduction(Guid id, CancellationToken ct)
    {
        await fulfillment.StartProductionAsync(id, ct);
        return BackWith("Mektup basıma alındı.", DetailsUrl(id));
    }

    [HttpPost]
    public async Task<IActionResult> StartProductionMany(Guid[] ids, CancellationToken ct)
    {
        if (ids.Length == 0) throw new AppException("Lütfen en az bir sipariş seçin.");
        var count = await fulfillment.StartProductionManyAsync(ids, ct);
        return BackWith($"{count} mektup basıma alındı.", Url.Action(nameof(Index))!);
    }

    [HttpPost]
    public async Task<IActionResult> Ship(Guid id, ShipInput input, CancellationToken ct)
    {
        await fulfillment.ShipAsync(id, input.TrackingCode, ct);
        return BackWith("Mektup postaya verildi, müşteriye SMS gönderildi.", DetailsUrl(id));
    }

    [HttpPost]
    public async Task<IActionResult> Deliver(Guid id, CancellationToken ct)
    {
        await fulfillment.MarkDeliveredAsync(id, ct);
        return BackWith("Mektup teslim edildi olarak işaretlendi.", DetailsUrl(id));
    }

    /// <summary>Alıcı / gönderen (iade) adresini, cezaevi alıcısında baba adı ve koğuşu düzeltir; mektup postaya verilene kadar.</summary>
    [HttpPost]
    public async Task<IActionResult> ChangeAddresses(Guid id, AddressInput recipientAddress, AddressInput senderAddress,
        string? recipientDetail, string? recipientFatherName, string? recipientWard, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            throw new AppException("Lütfen alıcı ve gönderen adresini eksiksiz girin (il, ilçe ve adres).");
        await fulfillment.ChangeDeliveryInfoAsync(id, recipientAddress.ToDto(), senderAddress.ToDto(),
            recipientDetail, recipientFatherName, recipientWard, ct);
        return BackWith("Alıcı / gönderen bilgileri güncellendi.", DetailsUrl(id) + "#adresler");
    }

    [HttpPost]
    public async Task<IActionResult> Cancel(Guid id, string? reason, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new AppException("İptal nedeni girin.");
        await fulfillment.CancelAsync(id, reason, ct);
        return BackWith("Sipariş iptal edildi; ödeme yapıldıysa iade bildirimi gönderildi.", DetailsUrl(id));
    }

    /// <summary>Siparişe dönüşmemiş taslağı siler (sipariş kayıtları silinmez, iptal edilir).</summary>
    [HttpPost]
    public async Task<IActionResult> Delete(Guid id, Guid? returnCustomerId, CancellationToken ct)
    {
        await fulfillment.DeleteDraftAsync(id, ct);
        var back = returnCustomerId is { } cid
            ? Url.Action(nameof(CustomersController.Details), "Customers", new { id = cid })!
            : Url.Action(nameof(Index), new { status = LetterStatus.Draft })!;
        return BackWith("Taslak mektup silindi.", back);
    }

    /// <summary>Siparişe bir ya da birden çok fatura yükler; müşteri mektup detayında görür (tek anlık bildirim).</summary>
    [HttpPost]
    [RequestSizeLimit(Letter.MaxInvoices * FulfillmentService.MaxInvoiceBytes + 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = Letter.MaxInvoices * FulfillmentService.MaxInvoiceBytes + 1024 * 1024)]
    public async Task<IActionResult> AddInvoice(Guid id, List<IFormFile>? invoice, CancellationToken ct)
    {
        var files = (invoice ?? []).Where(f => f.Length > 0).ToList();
        if (files.Count == 0) throw new AppException("Lütfen en az bir fatura dosyası seçin.");
        var streams = files.Select(f => f.OpenReadStream()).ToList();
        try
        {
            await fulfillment.AddInvoicesAsync(id,
                files.Select((f, i) => new InvoiceUpload(streams[i], f.FileName, f.Length)).ToList(), ct);
        }
        finally
        {
            foreach (var s in streams) await s.DisposeAsync();
        }
        var what = files.Count == 1 ? "Fatura eklendi" : $"{files.Count} fatura eklendi";
        return BackWith($"{what}; müşteri mektup detayında görebilir. Uygulamayı kullanıyorsa anlık bildirim gönderildi.", DetailsUrl(id) + "#faturalar");
    }

    [HttpPost]
    public async Task<IActionResult> RemoveInvoice(Guid id, Guid invoiceId, CancellationToken ct)
    {
        await fulfillment.RemoveInvoiceAsync(id, invoiceId, ct);
        return BackWith("Fatura silindi.", DetailsUrl(id) + "#faturalar");
    }

    public async Task<IActionResult> Invoice(Guid id, Guid invoiceId, [FromServices] LetterService letters, CancellationToken ct)
    {
        var file = await letters.OpenInvoiceAsync(id, invoiceId, Guid.Empty, isAdmin: true, ct);
        return file is null ? NotFound() : MektupApp.Web.Infrastructure.InvoiceFiles.Serve(this, file.Value.Stream, file.Value.FileName);
    }

    private string DetailsUrl(Guid id) => Url.Action(nameof(Details), new { id })!;
}
