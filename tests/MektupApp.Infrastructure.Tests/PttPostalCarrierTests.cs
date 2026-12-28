using System.Net;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;
using MektupApp.Application.Abstractions;
using MektupApp.Infrastructure.Carriers;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace MektupApp.Infrastructure.Tests;

/// <summary>
/// PTT adapter'ı gerçek servise gitmeden test edilir: istekler sahte bir HTTP handler'da yakalanır
/// ve PTT'nin yayınladığı WSDL içindeki XML şemasına karşı doğrulanır.
/// </summary>
public class PttPostalCarrierTests
{
    private const string Kabul = "http://kabul.ptt.gov.tr";
    private const string Takip = "http://takip.ptt.gov.tr";

    private static readonly PttOptions Options = new()
    {
        Enabled = true,
        UseTestEnvironment = true,
        CustomerId = 123456,
        Username = "PttWs",
        Password = "test-sifre"
    };

    private static CarrierShipmentRequest SampleRequest() => new(
        Guid.NewGuid(),
        "RR100000003TR",
        "ABC123DEF456",
        new CarrierParty("Ayşe Yılmaz", "3. Piyade Tugayı - Askeri Posta 1", "Merkez", "Erzurum", "25000"),
        new CarrierParty("Ali Veli", "Atatürk Cad. 1", "Nilüfer", "Bursa", "16110", "5551234567", "ali@example.com"),
        WeightGrams: 25);

    [Fact]
    public async Task Create_shipment_request_is_valid_against_ptt_wsdl_schema()
    {
        var handler = new CapturingHandler(SoapResponse(Kabul, "kabulEkle2Response",
            "<ns:return><ax:aciklama>BASARILI</ax:aciklama><ax:dongu><ax:barkod>RR100000003TR</ax:barkod>" +
            "<ax:donguAciklama>OK</ax:donguAciklama><ax:donguHataKodu>1</ax:donguHataKodu><ax:donguSonuc>true</ax:donguSonuc>" +
            "</ax:dongu><ax:hataKodu>1</ax:hataKodu></ns:return>", Kabul + "/xsd"));
        var carrier = Create(handler);

        var result = await carrier.CreateShipmentAsync(SampleRequest());

        Assert.True(result.Succeeded, result.Error);
        Assert.Equal("RR100000003TR", result.Barcode);
        Assert.StartsWith("MEKTUP-", result.CarrierReference);

        Assert.Equal("https://pttws.ptt.gov.tr/PttVeriYuklemeTest/services/Sorgu", handler.Url);
        Assert.Equal("urn:kabulEkle2", handler.SoapAction);

        var operation = ExtractOperation(handler.Body!, "kabulEkle2");
        ValidateAgainstWsdl("PttVeriYuklemeTest.wsdl", operation);

        var input = operation.Elements().Single();
        Assert.Equal(["dongu", "dosyaAdi", "gonderiTip", "gonderiTur", "kullanici", "musteriId", "sifre"],
            input.Elements().Select(e => e.Name.LocalName));
        var item = input.Elements().First();
        Assert.Equal("Ayşe Yılmaz", item.Elements().Single(e => e.Name.LocalName == "aliciAdi").Value);
        Assert.Equal("25", item.Elements().Single(e => e.Name.LocalName == "agirlik").Value);
        // İl / ilçe ayrı alanlarda da gider, adres satırının sonunda da.
        Assert.Equal("3. Piyade Tugayı - Askeri Posta 1 Merkez/Erzurum", item.Elements().Single(e => e.Name.LocalName == "aAdres").Value);
        Assert.Equal(("Erzurum", "Merkez"), (item.Elements().Single(e => e.Name.LocalName == "aliciIlAdi").Value,
            item.Elements().Single(e => e.Name.LocalName == "aliciIlceAdi").Value));
        Assert.Equal("Atatürk Cad. 1 Nilüfer/Bursa", item.Descendants().Single(e => e.Name.LocalName == "gonderici_adresi").Value);
    }

    [Theory]
    [InlineData("Atatürk Cad. 1", "Nilüfer", "Bursa", "Atatürk Cad. 1 Nilüfer/Bursa")]
    [InlineData("Atatürk Cad. 1 NİLÜFER/BURSA", "Nilüfer", "Bursa", "Atatürk Cad. 1 NİLÜFER/BURSA")] // zaten yazılmış: tekrar edilmez
    [InlineData("  Kışla Sok. 3  ", "", "Ankara", "Kışla Sok. 3 Ankara")]
    [InlineData("Kışla Sok. 3", null, null, "Kışla Sok. 3")]
    public void Address_line_ends_with_district_and_city(string line, string? district, string? city, string expected) =>
        Assert.Equal(expected, PttPostalCarrier.WithDistrictAndCity(new CarrierParty("Ad Soyad", line, district!, city!, null)));

    [Fact]
    public async Task Create_shipment_reports_ptt_rejection()
    {
        var handler = new CapturingHandler(SoapResponse(Kabul, "kabulEkle2Response",
            "<ns:return><ax:aciklama>HATALI</ax:aciklama><ax:dongu><ax:barkod>RR100000003TR</ax:barkod>" +
            "<ax:donguAciklama>Barkod numarası size tahsis edilmemiş</ax:donguAciklama><ax:donguHataKodu>-2</ax:donguHataKodu>" +
            "<ax:donguSonuc>false</ax:donguSonuc></ax:dongu><ax:hataKodu>-1</ax:hataKodu></ns:return>", Kabul + "/xsd"));

        var result = await Create(handler).CreateShipmentAsync(SampleRequest());

        Assert.False(result.Succeeded);
        Assert.Equal("Barkod numarası size tahsis edilmemiş", result.Error);
    }

    private static string Row(string barcode, bool ok, string text) =>
        $"<ax:dongu><ax:barkod>{barcode}</ax:barkod><ax:donguAciklama>{text}</ax:donguAciklama>" +
        $"<ax:donguHataKodu>{(ok ? 1 : -2)}</ax:donguHataKodu><ax:donguSonuc>{(ok ? "true" : "false")}</ax:donguSonuc></ax:dongu>";

    [Fact]
    public async Task Multiple_shipments_go_in_a_single_request()
    {
        var handler = new CapturingHandler(SoapResponse(Kabul, "kabulEkle2Response",
            "<ns:return><ax:aciklama>BASARILI</ax:aciklama>" + Row("RR100000003TR", true, "OK") + Row("RR100000017TR", true, "OK") +
            Row("RR100000025TR", true, "OK") + "<ax:hataKodu>1</ax:hataKodu></ns:return>", Kabul + "/xsd"));
        string[] codes = ["RR100000003TR", "RR100000017TR", "RR100000025TR"];

        var results = await Create(handler).CreateShipmentsAsync(codes.Select(c => SampleRequest() with { Barcode = c }).ToList());

        Assert.Equal(1, handler.Calls);
        var operation = ExtractOperation(handler.Body!, "kabulEkle2");
        ValidateAgainstWsdl("PttVeriYuklemeTest.wsdl", operation);
        var items = operation.Elements().Single().Elements().Where(e => e.Name.LocalName == "dongu").ToList();
        Assert.Equal(codes, items.Select(i => i.Elements().Single(e => e.Name.LocalName == "barkodNo").Value));
        Assert.All(results, r => Assert.True(r.Succeeded, r.Error));
        Assert.Equal(codes, results.Select(r => r.Barcode));
        Assert.Single(results.Select(r => r.CarrierReference).Distinct()); // aynı dosyaAdi: iptalde gerekir
    }

    [Fact]
    public async Task Batch_keeps_accepted_rows_when_some_are_rejected()
    {
        // Satırlar barkodla eşleşir (PTT farklı sırada döndürse de).
        var handler = new CapturingHandler(SoapResponse(Kabul, "kabulEkle2Response",
            "<ns:return><ax:aciklama>HATALI</ax:aciklama>" + Row("RR100000017TR", false, "Adres eksik") + Row("RR100000003TR", true, "OK") +
            "<ax:hataKodu>-1</ax:hataKodu></ns:return>", Kabul + "/xsd"));

        var results = await Create(handler).CreateShipmentsAsync(
            [SampleRequest() with { Barcode = "RR100000003TR" }, SampleRequest() with { Barcode = "RR100000017TR" }]);

        Assert.True(results[0].Succeeded, results[0].Error);
        Assert.False(results[1].Succeeded);
        Assert.Equal("Adres eksik", results[1].Error);
    }

    [Fact]
    public async Task Cancel_shipment_request_is_valid_against_ptt_wsdl_schema()
    {
        var handler = new CapturingHandler(SoapResponse(Kabul, "barkodVeriSilResponse",
            "<ns:return><ax:aciklama>BASARILI</ax:aciklama><ax:hataKodu>1</ax:hataKodu></ns:return>", Kabul + "/xsd"));

        var result = await Create(handler).CancelShipmentAsync("2791994100002", "MEKTUP-20261222-ABC");

        Assert.True(result.Succeeded, result.Error);
        Assert.Equal("urn:barkodVeriSil", handler.SoapAction);
        var operation = ExtractOperation(handler.Body!, "barkodVeriSil");
        ValidateAgainstWsdl("PttVeriYuklemeTest.wsdl", operation);
        var input = operation.Elements().Single();
        Assert.Equal(["barcode", "dosyaAdi", "musteriId", "sifre"], input.Elements().Select(e => e.Name.LocalName));
        Assert.Equal("MEKTUP-20261222-ABC", input.Elements().Single(e => e.Name.LocalName == "dosyaAdi").Value);
    }

    [Fact]
    public async Task Cancel_shipment_reports_ptt_rejection()
    {
        var handler = new CapturingHandler(SoapResponse(Kabul, "barkodVeriSilResponse",
            "<ns:return><ax:aciklama>Kabulü yapılmış gönderi silinemez</ax:aciklama><ax:hataKodu>-1</ax:hataKodu></ns:return>", Kabul + "/xsd"));

        var result = await Create(handler).CancelShipmentAsync("2791994100002", "MEKTUP-1");

        Assert.False(result.Succeeded);
        Assert.Equal("Kabulü yapılmış gönderi silinemez", result.Error);
    }

    [Fact]
    public async Task Tracking_request_is_valid_and_delivery_is_detected()
    {
        var handler = new CapturingHandler(SoapResponse(Takip, "gonderiSorguResponse",
            "<ns:return><ax:BARNO>RR100000003TR</ax:BARNO><ax:TESALAN>AYŞE YILMAZ</ax:TESALAN>" +
            "<ax:dongu><ax:IMERK>ERZURUM DAĞITIM</ax:IMERK><ax:ISLEM>TESLİM EDİLDİ</ax:ISLEM><ax:ITARIH>07/11/2026 14:30:00</ax:ITARIH><ax:siraNo>3</ax:siraNo></ax:dongu>" +
            "<ax:dongu><ax:IMERK>BURSA PİM</ax:IMERK><ax:ISLEM>KABUL EDİLDİ</ax:ISLEM><ax:ITARIH>06/11/2026 09:00:00</ax:ITARIH><ax:siraNo>1</ax:siraNo></ax:dongu>" +
            "<ax:sonucAciklama>BASARILI</ax:sonucAciklama><ax:sonucKodu>1</ax:sonucKodu></ns:return>", Takip + "/xsd"));
        var carrier = Create(handler);

        var result = await carrier.TrackAsync("RR100000003TR");

        Assert.Equal("https://pttws.ptt.gov.tr/GonderiTakipV2Test/services/Sorgu", handler.Url);
        Assert.Equal("urn:gonderiSorgu", handler.SoapAction);
        ValidateAgainstWsdl("GonderiTakipV2Test.wsdl", ExtractOperation(handler.Body!, "gonderiSorgu"));

        Assert.True(result.Found);
        Assert.True(result.Delivered);
        Assert.Equal("AYŞE YILMAZ", result.DeliveredTo);
        Assert.Equal(["KABUL EDİLDİ", "TESLİM EDİLDİ"], result.Movements.Select(m => m.Description)); // siraNo'ya göre sıralı
        Assert.Equal(new DateTime(2026, 11, 7, 11, 30, 0, DateTimeKind.Utc), result.Latest!.At);      // TR saati → UTC
    }

    [Fact]
    public async Task Tracking_movements_are_oldest_first_even_when_sira_no_starts_from_the_newest()
    {
        // siraNo 1 en yeni hareket; aynı gün içindeki sıra da ters gelir.
        var handler = new CapturingHandler(SoapResponse(Takip, "gonderiSorguResponse",
            "<ns:return>" +
            "<ax:dongu><ax:IMERK>KADIKÖY</ax:IMERK><ax:ISLEM>DAĞITIMA ÇIKARILDI</ax:ISLEM><ax:ITARIH>28/12/2026</ax:ITARIH><ax:siraNo>1</ax:siraNo></ax:dongu>" +
            "<ax:dongu><ax:IMERK>ÜMRANİYE</ax:IMERK><ax:ISLEM>GÖNDERİLDİ</ax:ISLEM><ax:ITARIH>27/12/2026</ax:ITARIH><ax:siraNo>2</ax:siraNo></ax:dongu>" +
            "<ax:dongu><ax:IMERK>ÜMRANİYE</ax:IMERK><ax:ISLEM>KABUL EDİLDİ</ax:ISLEM><ax:ITARIH>27/12/2026</ax:ITARIH><ax:siraNo>3</ax:siraNo></ax:dongu>" +
            "<ax:sonucKodu>1</ax:sonucKodu></ns:return>", Takip + "/xsd"));

        var result = await Create(handler).TrackAsync("RR100000003TR");

        Assert.Equal(["KABUL EDİLDİ", "GÖNDERİLDİ", "DAĞITIMA ÇIKARILDI"], result.Movements.Select(m => m.Description));
        Assert.Equal("DAĞITIMA ÇIKARILDI", result.Latest!.Description);
    }

    [Fact]
    public async Task Tracking_uses_the_movement_time_when_ptt_sends_it()
    {
        var handler = new CapturingHandler(SoapResponse(Takip, "gonderiSorguResponse",
            "<ns:return>" +
            "<ax:dongu><ax:IKODU>1</ax:IKODU><ax:IMERK>ÜMRANİYE</ax:IMERK><ax:ISAAT>16:32:18</ax:ISAAT><ax:ISLEM>Kabul Edildi</ax:ISLEM><ax:ITARIH>25/12/2026</ax:ITARIH><ax:siraNo>1</ax:siraNo></ax:dongu>" +
            "<ax:dongu><ax:IKODU>2</ax:IKODU><ax:IMERK>BİTLİS</ax:IMERK><ax:ISAAT>20:29:19</ax:ISAAT><ax:ISLEM>Gönderinin Geliş Kaydı Yapıldı</ax:ISLEM><ax:ITARIH>28/12/2026</ax:ITARIH><ax:siraNo>2</ax:siraNo></ax:dongu>" +
            "<ax:sonucAciklama>islem basarili</ax:sonucAciklama><ax:sonucKodu>10</ax:sonucKodu></ns:return>", Takip + "/xsd"));

        var result = await Create(handler).TrackAsync("2890091600054");

        Assert.Equal(new DateTime(2026, 12, 25, 13, 32, 18, DateTimeKind.Utc), result.Movements[0].At); // TR → UTC
        Assert.Equal(new DateTime(2026, 12, 28, 17, 29, 19, DateTimeKind.Utc), result.Latest!.At);
        Assert.Equal("BİTLİS", result.Latest.Location);
    }

    [Fact]
    public async Task Tracking_in_transit_is_not_delivered()
    {
        var handler = new CapturingHandler(SoapResponse(Takip, "gonderiSorguResponse",
            "<ns:return><ax:dongu><ax:IMERK>BURSA PİM</ax:IMERK><ax:ISLEM>KABUL EDİLDİ</ax:ISLEM><ax:ITARIH>06.11.2026 09:00</ax:ITARIH><ax:siraNo>1</ax:siraNo></ax:dongu>" +
            "<ax:sonucKodu>1</ax:sonucKodu></ns:return>", Takip + "/xsd"));

        var result = await Create(handler).TrackAsync("RR100000003TR");

        Assert.True(result.Found);
        Assert.False(result.Delivered);
        Assert.Equal("BURSA PİM", result.Latest!.Location);
    }

    [Fact]
    public async Task Tracking_ignores_empty_rows_before_acceptance()
    {
        // Kabulden önce PTT işlemi boş bir satır döndürebilir: hareket sayılmaz (yoksa kayıt iptal edilemez).
        var handler = new CapturingHandler(SoapResponse(Takip, "gonderiSorguResponse",
            "<ns:return><ax:BARNO>2791994100002</ax:BARNO><ax:dongu><ax:IMERK></ax:IMERK><ax:ISLEM> </ax:ISLEM><ax:siraNo>1</ax:siraNo></ax:dongu>" +
            "<ax:sonucAciklama>BASARILI</ax:sonucAciklama><ax:sonucKodu>1</ax:sonucKodu></ns:return>", Takip + "/xsd"));

        var result = await Create(handler).TrackAsync("2791994100002");

        Assert.False(result.Found);
        Assert.Empty(result.Movements);
        Assert.False(result.Delivered);
    }

    [Fact]
    public async Task Soap_fault_is_returned_as_error_without_throwing()
    {
        var fault = "<soapenv:Envelope xmlns:soapenv=\"http://schemas.xmlsoap.org/soap/envelope/\"><soapenv:Body><soapenv:Fault>" +
                    "<faultcode>soapenv:Server</faultcode><faultstring>Kullanici adi veya sifre hatali</faultstring>" +
                    "</soapenv:Fault></soapenv:Body></soapenv:Envelope>";
        var result = await Create(new CapturingHandler(fault, HttpStatusCode.InternalServerError)).TrackAsync("RR100000003TR");

        Assert.False(result.Found);
        Assert.Equal("Kullanici adi veya sifre hatali", result.Error);
    }

    [Theory]
    [InlineData("TESLİM EDİLDİ", true)]
    [InlineData("Teslim edildi", true)]
    [InlineData("TESLİM EDİLEMEDİ - ADRESTE BULUNAMADI", false)]
    [InlineData("DAĞITIMA ÇIKARILDI", false)]
    public void Delivery_text_detection(string text, bool expected) =>
        Assert.Equal(expected, PttPostalCarrier.IsDeliveredText(text));

    [Fact]
    public void Barcode_formats()
    {
        Assert.Equal("RR100000003TR", BarcodeAllocator.Format(new BarcodeOptions(), 10_000_000));
        Assert.Equal("KP00000001234", BarcodeAllocator.Format(new BarcodeOptions { Format = "Cargo", Prefix = "KP" }, 1234));
    }

    [Fact]
    public void Ptt13_barcodes_cover_the_contract_range_with_13_digits()
    {
        // PTT'nin verdiği aralık: 279199410000X - 279199419999X (10.000 adet).
        var o = new BarcodeOptions { Format = "Ptt13", RangeStart = 279_199_410_000, RangeEnd = 279_199_419_999 };

        Assert.Equal("2791994100002", BarcodeAllocator.Format(o, o.RangeStart));
        var last = BarcodeAllocator.Format(o, o.RangeEnd);
        Assert.Equal(13, last.Length);
        Assert.StartsWith("279199419999", last);
        Assert.Equal(10_000, o.RangeEnd - o.RangeStart + 1);
    }

    [Theory]
    [InlineData(PostalService.Registered, "TAAHHUT")]
    [InlineData(PostalService.Aps, "NORMAL")]
    public async Task Shipment_kind_follows_postal_service(PostalService service, string expected)
    {
        var handler = new CapturingHandler(SoapResponse(Kabul, "kabulEkle2Response",
            "<ns:return><ax:hataKodu>1</ax:hataKodu></ns:return>", Kabul + "/xsd"));

        await Create(handler).CreateShipmentAsync(SampleRequest() with { Service = service });

        var input = ExtractOperation(handler.Body!, "kabulEkle2").Elements().Single();
        Assert.Equal(expected, input.Elements().Single(e => e.Name.LocalName == "gonderiTip").Value);
    }

    [Fact]
    public void Aps_and_registered_use_separate_barcode_ranges_and_counters()
    {
        var o = new PttOptions { ApsBarcode = new BarcodeOptions { Prefix = "KA", RangeStart = 50_000_000, RangeEnd = 59_999_999 } };

        Assert.Same(o.Barcode, o.BarcodeFor(PostalService.Registered));
        Assert.Same(o.ApsBarcode, o.BarcodeFor(PostalService.Aps));
        Assert.Equal("PTT", BarcodeAllocator.CounterKey(PostalService.Registered)); // mevcut sayaç korunur
        Assert.Equal("PTT-APS", BarcodeAllocator.CounterKey(PostalService.Aps));
        Assert.StartsWith("KA5", BarcodeAllocator.Format(o.ApsBarcode, 50_000_000));
    }

    [Fact]
    public async Task Aps_without_configured_range_is_rejected_before_any_barcode_is_used()
    {
        var allocator = new BarcodeAllocator(null!, Microsoft.Extensions.Options.Options.Create(new PttOptions()));

        var ex = await Assert.ThrowsAnyAsync<Exception>(() => allocator.NextAsync(PostalService.Aps));
        Assert.Contains("APS barkod aralığı tanımlı değil", ex.Message);
    }

    // ---------------- yardımcılar ----------------

    private static PttPostalCarrier Create(HttpMessageHandler handler) =>
        new(new HttpClient(handler), Microsoft.Extensions.Options.Options.Create(Options), NullLogger<PttPostalCarrier>.Instance);

    private static string SoapResponse(string ns, string element, string inner, string axNs) =>
        $"<?xml version='1.0' encoding='UTF-8'?><soapenv:Envelope xmlns:soapenv=\"http://schemas.xmlsoap.org/soap/envelope/\">" +
        $"<soapenv:Body><ns:{element} xmlns:ns=\"{ns}\" xmlns:ax=\"{axNs}\">{inner}</ns:{element}></soapenv:Body></soapenv:Envelope>";

    private static XElement ExtractOperation(string soapXml, string operation)
    {
        var doc = XDocument.Parse(soapXml);
        Assert.Equal("Envelope", doc.Root!.Name.LocalName);
        return doc.Descendants().Single(e => e.Name.LocalName == operation);
    }

    /// <summary>WSDL içindeki xs:schema bölümlerini yükleyip SOAP gövdesindeki işlemi doğrular.</summary>
    private static void ValidateAgainstWsdl(string wsdlFile, XElement operation)
    {
        var wsdl = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Fixtures", wsdlFile));
        XNamespace xs = "http://www.w3.org/2001/XMLSchema";
        var schemas = new XmlSchemaSet();
        foreach (var schema in wsdl.Descendants(xs + "schema"))
        {
            // WSDL kök elemanındaki namespace tanımlarını şemaya taşı (ör. ax21:, ax22: önekleri).
            foreach (var attr in wsdl.Root!.Attributes().Where(a => a.IsNamespaceDeclaration))
                if (schema.Attribute(attr.Name) is null) schema.SetAttributeValue(attr.Name, attr.Value);
            using var reader = schema.CreateReader();
            schemas.Add(XmlSchema.Read(reader, null)!);
        }
        schemas.Compile();

        var errors = new List<string>();
        new XDocument(new XElement(operation)).Validate(schemas, (_, e) => errors.Add(e.Message));
        Assert.True(errors.Count == 0, "WSDL şema hataları:\n" + string.Join("\n", errors));
    }

    private sealed class CapturingHandler(string responseXml, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        public string? Url { get; private set; }
        public string? SoapAction { get; private set; }
        public string? Body { get; private set; }
        public int Calls { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            Url = request.RequestUri!.ToString();
            SoapAction = request.Headers.TryGetValues("SOAPAction", out var v) ? v.Single() : null;
            Body = await request.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(status) { Content = new StringContent(responseXml, Encoding.UTF8, "text/xml") };
        }
    }
}
