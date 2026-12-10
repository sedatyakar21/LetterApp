using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using MektupApp.Application.Abstractions;
using MektupApp.Infrastructure.Payments;
using Microsoft.Extensions.Logging.Abstractions;

namespace MektupApp.Infrastructure.Tests;

/// <summary>
/// Garanti BBVA ortak ödeme sayfası adapter'ı gerçek servise gitmeden test edilir. Hash formülleri
/// (dev.garantibbva.com.tr → Ortak Ödeme Sayfası / Sipariş Sorgulama) testte bağımsız olarak yeniden hesaplanır.
/// Değerler Garanti'nin herkese açık test ortamı örnekleridir.
/// </summary>
public class GarantiPaymentProviderTests
{
    private const string MerchantId = "7000679";
    private const string TerminalId = "30691297";
    private const string Password = "123qweASD/";
    private const string RefundPassword = "refund-pass";
    private const string StoreKey = "12345678";
    private const string Oid = "MK20261209120000ABCDEF12";
    private const string ResultUrl = "https://mektupapp.example/mektup/1/odeme/sonuc?oid=MK20261209120000ABCDEF12";

    private static GarantiPaymentProvider Create(ScriptedHandler? handler = null) =>
        new(new HttpClient(handler ?? new ScriptedHandler()), Microsoft.Extensions.Options.Options.Create(new PaymentOptions
        {
            Provider = "Garanti",
            Garanti = new GarantiOptions
            {
                MerchantId = MerchantId, TerminalId = TerminalId, ProvisionPassword = Password,
                RefundPassword = RefundPassword, StoreKey = StoreKey
            }
        }), NullLogger<GarantiPaymentProvider>.Instance);

    private static string Sha1Upper(string s) => Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(s)));
    private static string Sha512Upper(string s) => Convert.ToHexString(SHA512.HashData(Encoding.UTF8.GetBytes(s)));

    private static string Inquiry(string code, string? status, string authAmount = "29050", string chargeType = "S") => $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <GVPSResponse><Mode>TEST</Mode>
          <Order><OrderID>{Oid}</OrderID><OrderInqResult><ChargeType>{chargeType}</ChargeType><AuthAmount>{authAmount}</AuthAmount>
            <Status>{status}</Status><RetrefNum>210707283285</RetrefNum><ReasonCode>51</ReasonCode><SysErrMsg></SysErrMsg></OrderInqResult></Order>
          <Transaction><Response><Source>HOST</Source><Code>{code}</Code><ReasonCode>{code}</ReasonCode><Message>{(code == "00" ? "Approved" : "Declined")}</Message>
            <ErrorMsg>{(code == "00" ? "" : "Siparis bulunamadi")}</ErrorMsg></Response></Transaction>
        </GVPSResponse>
        """;

    private static string Approved(string type) => $"""
        <GVPSResponse><Transaction><Response><Source>HOST</Source><Code>00</Code><ReasonCode>00</ReasonCode><Message>Approved</Message></Response></Transaction></GVPSResponse>
        """;

    private static string Rejected => """
        <GVPSResponse><Transaction><Response><Source>HOST</Source><Code>99</Code><ReasonCode>0214</ReasonCode><Message>Declined</Message><ErrorMsg>Gun sonu alindi</ErrorMsg></Response></Transaction></GVPSResponse>
        """;

    [Fact]
    public async Task Start_sends_customer_to_our_redirect_page_without_calling_the_bank()
    {
        var handler = new ScriptedHandler();
        var result = await Create(handler).StartAsync(new PaymentStartRequest(Oid, 290.50m,
            new PaymentBuyer("Ayşe Yılmaz", "ayse@example.com", "05551234567", "Bursa", "85.100.10.20"),
            [new PaymentBasketItem("Mektup", 290.50m, 1)], ResultUrl, ResultUrl));

        Assert.True(result.Succeeded);
        Assert.Equal($"https://mektupapp.example/odeme/garanti/yonlendir/{Oid}?next={Uri.EscapeDataString(ResultUrl)}", result.FormUrl);
        Assert.Empty(handler.Requests);
        // Banka sayfası ödeme adımında çerçevede açılır (sipariş özeti görünür kalır).
        Assert.True(Create().OpensInFrame);
    }

    [Fact]
    public void Payment_form_matches_garanti_spec_and_hash()
    {
        var form = Create().BuildForm(Oid, 290.50m, "ayse@example.com", "::ffff:85.100.10.20", ResultUrl);

        Assert.Equal(GarantiOptions.TestGatewayUrl, form.ActionUrl);
        var f = form.Fields;
        var returnUrl = f["successurl"];
        // Garanti adresteki "%" karakterlerini siler ve imza tutmaz: dönüş adresinde yüzde kodlaması olmamalı.
        Assert.DoesNotContain('%', returnUrl);
        Assert.StartsWith($"https://mektupapp.example/odeme/garanti/donus?oid={Oid}&n=", returnUrl);
        var n = returnUrl[(returnUrl.IndexOf("&n=", StringComparison.Ordinal) + 3)..];
        Assert.Equal("/mektup/1/odeme/sonuc?oid=" + Oid, GarantiPaymentProvider.DecodeNext(n));
        Assert.Equal("TEST", f["mode"]);
        Assert.Equal("512", f["apiversion"]);
        Assert.Equal("3D_OOS_PAY", f["secure3dsecuritylevel"]);
        Assert.Equal(TerminalId, f["terminalid"]);
        Assert.Equal(MerchantId, f["terminalmerchantid"]);
        Assert.Equal("PROVAUT", f["terminalprovuserid"]);
        Assert.Equal(Oid, f["orderid"]);
        Assert.Equal("29050", f["txnamount"]);                 // kuruş
        Assert.Equal("949", f["txncurrencycode"]);
        Assert.Equal("sales", f["txntype"]);
        Assert.Equal("", f["txninstallmentcount"]);
        Assert.Equal(returnUrl, f["successurl"]);
        Assert.Equal(returnUrl, f["errorurl"]);
        Assert.Equal("85.100.10.20", f["customeripaddress"]);
        Assert.Matches(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z$", f["txntimestamp"]);

        // Dokümandaki formül: hashedpassword = SHA1(şifre + "0" + terminalNo); hash = SHA512(... + storeKey + hashedpassword)
        var hashedPassword = Sha1Upper(Password + "0" + TerminalId);
        var expected = Sha512Upper(TerminalId + Oid + "29050" + "949" + returnUrl + returnUrl + "sales" + "" + StoreKey + hashedPassword);
        Assert.Equal(expected, f["secure3dhash"]);
    }

    [Fact]
    public async Task Return_is_confirmed_by_order_inquiry_not_by_browser_data()
    {
        var handler = new ScriptedHandler { ["orderinq"] = Inquiry("00", "APPROVED") };
        // Tarayıcıdan "başarısız" gelse bile bankadaki onaylı işlem esastır.
        var n = await Create(handler).ConfirmReturnAsync(new Dictionary<string, string>
        {
            ["orderid"] = Oid, ["procreturncode"] = "99", ["mdstatus"] = "1"
        });

        Assert.NotNull(n);
        Assert.True(n.Success);
        Assert.Equal(290.50m, n.TotalAmount);
        Assert.Equal(Oid, n.MerchantOid);
        Assert.True(n.IsTest);

        var req = handler.Requests.Single();
        Assert.Equal(GarantiOptions.TestApiUrl, req.Url);
        var x = req.Xml.Root!;
        Assert.Equal("orderinq", x.Element("Transaction")!.Element("Type")!.Value);
        Assert.Equal("PROVAUT", x.Element("Terminal")!.Element("ProvUserID")!.Value);
        Assert.Equal(Oid, x.Element("Order")!.Element("OrderID")!.Value);
        var amount = x.Element("Transaction")!.Element("Amount")!.Value;
        var expected = Sha512Upper(Oid + TerminalId + amount + "949" + Sha1Upper(Password + "0" + TerminalId));
        Assert.Equal(expected, x.Element("Terminal")!.Element("HashData")!.Value);
    }

    [Fact]
    public async Task Bank_error_return_without_approved_order_fails_the_attempt()
    {
        var handler = new ScriptedHandler { ["orderinq"] = Inquiry("99", null) };
        var n = await Create(handler).ConfirmReturnAsync(new Dictionary<string, string>
        {
            ["oid"] = Oid, ["mdstatus"] = "0", ["mderrormessage"] = "Kart dogrulanamadi"
        });

        Assert.NotNull(n);
        Assert.False(n.Success);
        Assert.Contains("Kart dogrulanamadi", n.FailureReason);
    }

    [Fact]
    public async Task Unknown_result_stays_open()
    {
        // Sipariş bankada yok ve tarayıcı hata bildirmiyor (ör. başarılı dönüş ama sorgu henüz göremiyor): karar verilmez.
        var handler = new ScriptedHandler { ["orderinq"] = Inquiry("99", null) };
        Assert.Null(await Create(handler).ConfirmReturnAsync(new Dictionary<string, string> { ["orderid"] = Oid, ["procreturncode"] = "00" }));
        Assert.Null(await Create(handler).QueryAsync(Oid));
        // Geçersiz sipariş no ile sorgu yapılmaz.
        Assert.Null(await Create(handler).ConfirmReturnAsync(new Dictionary<string, string> { ["orderid"] = "x'; drop" }));
    }

    [Fact]
    public async Task Declined_and_non_sale_orders()
    {
        var declined = await Create(new ScriptedHandler { ["orderinq"] = Inquiry("00", "DECLINED") }).QueryAsync(Oid);
        Assert.NotNull(declined);
        Assert.False(declined.Success);

        // Ön otorizasyon (WAITINGPOSTAUTH) gibi satış dışı durum: otomatik karar verilmez.
        Assert.Null(await Create(new ScriptedHandler { ["orderinq"] = Inquiry("00", "WAITINGPOSTAUTH") }).QueryAsync(Oid));
    }

    [Theory]
    [InlineData("//evil.example/x")]
    [InlineData("https://evil.example/")]
    [InlineData("not base64 !")]
    public void Return_target_must_be_a_local_path(string raw)
    {
        var encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(raw)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        Assert.Null(GarantiPaymentProvider.DecodeNext(encoded));
        Assert.Null(GarantiPaymentProvider.DecodeNext(raw));
    }

    [Theory]
    [InlineData("29050", 29050L)]
    [InlineData("290.50", 29050L)]
    [InlineData("290,50", 29050L)]
    [InlineData("", null)]
    public void Amounts_are_parsed_as_kurus(string raw, long? expected) =>
        Assert.Equal(expected, GarantiPaymentProvider.ParseKurus(raw));

    [Fact]
    public async Task Full_refund_voids_with_original_retref_using_refund_user()
    {
        var handler = new ScriptedHandler { ["orderinq"] = Inquiry("00", "APPROVED"), ["void"] = Approved("void") };
        var result = await Create(handler).RefundAsync(Oid, 290.50m);

        Assert.True(result.Succeeded, result.Error);
        var x = handler.Requests.Last().Xml.Root!;
        Assert.Equal("void", x.Element("Transaction")!.Element("Type")!.Value);
        Assert.Equal("PROVRFN", x.Element("Terminal")!.Element("ProvUserID")!.Value);
        Assert.Equal("210707283285", x.Element("Transaction")!.Element("OriginalRetrefNum")!.Value);
        Assert.Equal("29050", x.Element("Transaction")!.Element("Amount")!.Value);
        var expected = Sha512Upper(Oid + TerminalId + "29050" + "949" + Sha1Upper(RefundPassword + "0" + TerminalId));
        Assert.Equal(expected, x.Element("Terminal")!.Element("HashData")!.Value);
    }

    [Fact]
    public async Task Failed_void_falls_back_to_refund_and_partial_amount_refunds_directly()
    {
        var handler = new ScriptedHandler { ["orderinq"] = Inquiry("00", "APPROVED"), ["void"] = Rejected, ["refund"] = Approved("refund") };
        Assert.True((await Create(handler).RefundAsync(Oid, 290.50m)).Succeeded);
        Assert.Equal(["orderinq", "void", "refund"], handler.Requests.Select(r => r.Type));

        var partial = new ScriptedHandler { ["orderinq"] = Inquiry("00", "APPROVED"), ["refund"] = Approved("refund") };
        Assert.True((await Create(partial).RefundAsync(Oid, 100m)).Succeeded);
        Assert.Equal(["orderinq", "refund"], partial.Requests.Select(r => r.Type));
        Assert.Equal("10000", partial.Requests.Last().Xml.Root!.Element("Transaction")!.Element("Amount")!.Value);

        var rejected = new ScriptedHandler { ["orderinq"] = Inquiry("00", "APPROVED"), ["void"] = Rejected, ["refund"] = Rejected };
        var failed = await Create(rejected).RefundAsync(Oid, 290.50m);
        Assert.False(failed.Succeeded);
        Assert.Contains("Gun sonu alindi", failed.Error);
    }

    /// <summary>XML servisi: "data" form alanındaki isteğin Type'ına göre hazır yanıt döner.</summary>
    private sealed class ScriptedHandler : HttpMessageHandler
    {
        private readonly Dictionary<string, string> _responses = new(StringComparer.OrdinalIgnoreCase);
        public List<(string Url, string Type, XDocument Xml)> Requests { get; } = [];

        public string this[string type] { set => _responses[type] = value; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var form = await request.Content!.ReadAsStringAsync(ct);
            Assert.StartsWith("data=", form);
            var xml = XDocument.Parse(WebUtility.UrlDecode(form["data=".Length..]));
            var type = xml.Root!.Element("Transaction")!.Element("Type")!.Value;
            Requests.Add((request.RequestUri!.ToString(), type, xml));
            return _responses.TryGetValue(type, out var body)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body.Trim(), Encoding.UTF8, "text/xml") }
                : new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("not found") };
        }
    }
}
