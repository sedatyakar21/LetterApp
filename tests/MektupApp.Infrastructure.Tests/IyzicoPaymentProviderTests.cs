using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MektupApp.Application.Abstractions;
using MektupApp.Infrastructure.Payments;
using Microsoft.Extensions.Logging.Abstractions;

namespace MektupApp.Infrastructure.Tests;

/// <summary>
/// iyzico adapter'ı gerçek servise gitmeden test edilir. IYZWSv2 yetkilendirmesi ve yanıt imzası
/// (docs.iyzico.com → HMACSHA256 Auth, Response Signature Validation) testte bağımsız olarak yeniden hesaplanır.
/// Anahtarlar örnek amaçlıdır.
/// </summary>
public class IyzicoPaymentProviderTests
{
    private const string ApiKey = "sandbox-test-api-key";
    private const string SecretKey = "sandbox-test-secret-key";
    private const string Oid = "MK20261208120000ABCDEF12";

    private static IyzicoPaymentProvider Create(ScriptedHandler handler) =>
        new(new HttpClient(handler), Microsoft.Extensions.Options.Options.Create(new PaymentOptions
        {
            Provider = "Iyzico",
            Iyzico = new IyzicoOptions { ApiKey = ApiKey, SecretKey = SecretKey }
        }), NullLogger<IyzicoPaymentProvider>.Instance);

    private static string Hex(string data) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(SecretKey), Encoding.UTF8.GetBytes(data)));

    private static PaymentStartRequest SampleStart() => new(
        Oid, 290.50m,
        new PaymentBuyer("Ayşe Nur Yılmaz", "ayse@example.com", "05551234567", "Gül Sk. No:1 Nilüfer / Bursa", "::ffff:85.100.10.20",
            "Bursa", "c0ffee"),
        [new PaymentBasketItem("Mektup gönderimi - Ali Veli", 290.50m, 1)],
        "https://mektupapp.example/mektup/1/odeme/sonuc?oid=X&cerceve=1",
        "https://mektupapp.example/mektup/1/odeme/sonuc?oid=X&cerceve=1");

    /// <summary>Checkout form sonucu; imza alan sırası: paymentStatus:paymentId:currency:basketId:conversationId:paidPrice:price:token.</summary>
    private static string Retrieve(string paymentStatus = "SUCCESS", string basketId = Oid, string fraud = "1",
        string paidPrice = "290.50", bool badSignature = false, string status = "success")
    {
        var signature = Hex(string.Join(':', paymentStatus, "22416035", "TRY", basketId, basketId,
            IyzicoPaymentProvider.TrimAmount(paidPrice), "290.5", "tok-123"));
        if (badSignature) signature = Hex("başka");
        return $$"""
            {"status":"{{status}}","locale":"tr","conversationId":"{{basketId}}","price":290.50,"paidPrice":{{paidPrice}},
             "paymentId":"22416035","fraudStatus":{{fraud}},"basketId":"{{basketId}}","currency":"TRY","token":"tok-123",
             "paymentStatus":"{{paymentStatus}}","errorMessage":{{(paymentStatus == "FAILURE" ? "\"Kart limiti yetersiz\"" : "null")}},
             "signature":"{{signature}}"}
            """;
    }

    [Fact]
    public async Task Checkout_form_request_is_signed_and_matches_iyzico_spec()
    {
        var handler = new ScriptedHandler
        {
            ["/payment/iyzipos/checkoutform/initialize/auth/ecom"] = $$"""
                {"status":"success","conversationId":"{{Oid}}","token":"tok-123","tokenExpireTime":1800,
                 "paymentPageUrl":"https://sandbox-cpp.iyzipay.com?token=tok-123&lang=tr",
                 "signature":"{{Hex(Oid + ":tok-123")}}"}
                """
        };
        var result = await Create(handler).StartAsync(SampleStart());

        Assert.True(result.Succeeded, result.Error);
        Assert.Equal("https://sandbox-cpp.iyzipay.com?token=tok-123&lang=tr", result.FormUrl);

        var req = handler.Requests.Single();
        Assert.Equal("https://sandbox-api.iyzipay.com/payment/iyzipos/checkoutform/initialize/auth/ecom", req.Url);

        // IYZWSv2: base64("apiKey:..&randomKey:..&signature:" + hex(HMACSHA256(secret, rnd + path + body)))
        Assert.StartsWith("IYZWSv2 ", req.Authorization);
        var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(req.Authorization["IYZWSv2 ".Length..]));
        var rnd = req.Rnd;
        Assert.False(string.IsNullOrEmpty(rnd));
        Assert.Equal($"apiKey:{ApiKey}&randomKey:{rnd}&signature:{Hex(rnd + "/payment/iyzipos/checkoutform/initialize/auth/ecom" + req.Body)}", decoded);
        Assert.Contains("Ayşe", req.Body); // Türkçe karakterler kaçışsız (imza gönderilen metin üzerinden)

        var body = JsonDocument.Parse(req.Body).RootElement;
        Assert.Equal("290.5", body.GetProperty("price").GetString());
        Assert.Equal("290.5", body.GetProperty("paidPrice").GetString());
        Assert.Equal("TRY", body.GetProperty("currency").GetString());
        Assert.Equal(Oid, body.GetProperty("conversationId").GetString());
        Assert.Equal(Oid, body.GetProperty("basketId").GetString());
        Assert.Equal([1], body.GetProperty("enabledInstallments").EnumerateArray().Select(e => e.GetInt32()));
        Assert.Equal("https://mektupapp.example/odeme/iyzico/donus?oid=" + Oid + "&next=" +
                     Uri.EscapeDataString("https://mektupapp.example/mektup/1/odeme/sonuc?oid=X&cerceve=1"),
            body.GetProperty("callbackUrl").GetString());

        var buyer = body.GetProperty("buyer");
        Assert.Equal("c0ffee", buyer.GetProperty("id").GetString());
        Assert.Equal("Ayşe Nur", buyer.GetProperty("name").GetString());
        Assert.Equal("Yılmaz", buyer.GetProperty("surname").GetString());
        Assert.Equal("+905551234567", buyer.GetProperty("gsmNumber").GetString());
        Assert.Equal("85.100.10.20", buyer.GetProperty("ip").GetString());
        Assert.Equal("Bursa", buyer.GetProperty("city").GetString());
        Assert.Equal(11, buyer.GetProperty("identityNumber").GetString()!.Length);

        var item = body.GetProperty("basketItems").EnumerateArray().Single();
        Assert.Equal("290.5", item.GetProperty("price").GetString());   // kalemler toplamı = price
        Assert.Equal("PHYSICAL", item.GetProperty("itemType").GetString());
        Assert.Equal("Bursa", body.GetProperty("billingAddress").GetProperty("city").GetString());
    }

    [Fact]
    public async Task Initialize_error_is_reported()
    {
        var handler = new ScriptedHandler
        {
            ["/payment/iyzipos/checkoutform/initialize/auth/ecom"] =
                """{"status":"failure","errorCode":"1001","errorMessage":"api bilgileri bulunamadı"}"""
        };
        var result = await Create(handler).StartAsync(SampleStart());
        Assert.False(result.Succeeded);
        Assert.Contains("api bilgileri bulunamadı (kod 1001)", result.Error);
    }

    [Fact]
    public async Task Return_is_confirmed_by_retrieving_the_checkout_form()
    {
        var handler = new ScriptedHandler { ["/payment/iyzipos/checkoutform/auth/ecom/detail"] = Retrieve() };
        var n = await Create(handler).ConfirmReturnAsync(new Dictionary<string, string> { ["token"] = "tok-123", ["oid"] = Oid });

        Assert.NotNull(n);
        Assert.True(n.Success);
        Assert.Equal(Oid, n.MerchantOid);
        Assert.Equal(290.50m, n.TotalAmount);
        Assert.True(n.IsTest);
        var req = JsonDocument.Parse(handler.Requests.Single().Body).RootElement;
        Assert.Equal("tok-123", req.GetProperty("token").GetString());
    }

    [Fact]
    public async Task Failed_payment_is_reported_with_reason()
    {
        var handler = new ScriptedHandler { ["/payment/iyzipos/checkoutform/auth/ecom/detail"] = Retrieve("FAILURE", paidPrice: "0") };
        var n = await Create(handler).ConfirmReturnAsync(new Dictionary<string, string> { ["token"] = "tok-123", ["oid"] = Oid });
        Assert.NotNull(n);
        Assert.False(n.Success);
        Assert.Contains("Kart limiti yetersiz", n.FailureReason);
    }

    [Theory]
    [InlineData("INIT_THREEDS", "1", false, Oid)]     // 3D sürüyor
    [InlineData("SUCCESS", "0", false, Oid)]          // dolandırıcılık incelemesi
    [InlineData("SUCCESS", "1", true, Oid)]           // imza tutmuyor
    [InlineData("SUCCESS", "1", false, "MK20OTHER")]  // başka siparişin token'ı
    public async Task Uncertain_or_untrusted_results_are_not_decided(string paymentStatus, string fraud, bool badSignature, string basketId)
    {
        var handler = new ScriptedHandler
        {
            ["/payment/iyzipos/checkoutform/auth/ecom/detail"] = Retrieve(paymentStatus, basketId, fraud, badSignature: badSignature)
        };
        Assert.Null(await Create(handler).ConfirmReturnAsync(new Dictionary<string, string> { ["token"] = "tok-123", ["oid"] = Oid }));
    }

    [Fact]
    public async Task Error_echoing_the_order_does_not_fail_someone_elses_payment()
    {
        // Geçersiz token: iyzico isteğin conversationId'sini yankılayabilir; bu bir ödeme sonucu değildir.
        var handler = new ScriptedHandler
        {
            ["/payment/iyzipos/checkoutform/auth/ecom/detail"] =
                $$"""{"status":"failure","errorCode":"5135","errorMessage":"token geçersiz","conversationId":"{{Oid}}"}"""
        };
        Assert.Null(await Create(handler).ConfirmReturnAsync(new Dictionary<string, string> { ["token"] = "sahte", ["oid"] = Oid }));
    }

    [Fact]
    public async Task Query_uses_payment_detail_by_conversation_id()
    {
        var signature = Hex(string.Join(':', "22416035", "TRY", Oid, Oid, "290.5", "290.5"));
        var handler = new ScriptedHandler
        {
            ["/payment/detail"] = $$"""
                {"status":"success","paymentId":"22416035","price":290.5,"paidPrice":290.50,"currency":"TRY",
                 "basketId":"{{Oid}}","conversationId":"{{Oid}}","fraudStatus":1,"paymentStatus":"SUCCESS","signature":"{{signature}}"}
                """
        };
        var n = await Create(handler).QueryAsync(Oid);
        Assert.True(n?.Success);
        Assert.Equal(Oid, JsonDocument.Parse(handler.Requests.Single().Body).RootElement.GetProperty("paymentConversationId").GetString());
    }

    [Fact]
    public async Task Full_refund_cancels_first_then_refunds_if_cancel_is_refused()
    {
        var handler = new ScriptedHandler
        {
            ["/payment/detail"] = """{"status":"success","paymentId":"22416035","paidPrice":290.5,"basketId":"x"}""",
            ["/payment/cancel"] = """{"status":"failure","errorCode":"5093","errorMessage":"gün sonu alınmış"}""",
            ["/v2/payment/refund"] = """{"status":"success","paymentId":"22416035","price":290.5}"""
        };
        var result = await Create(handler).RefundAsync(Oid, 290.50m);

        Assert.True(result.Succeeded, result.Error);
        Assert.Equal(["/payment/detail", "/payment/cancel", "/v2/payment/refund"], handler.Requests.Select(r => new Uri(r.Url).AbsolutePath));
        var refund = JsonDocument.Parse(handler.Requests[^1].Body).RootElement;
        Assert.Equal("22416035", refund.GetProperty("paymentId").GetString());
        Assert.Equal("290.5", refund.GetProperty("price").GetString());
    }

    [Fact]
    public async Task Partial_refund_skips_cancel()
    {
        var handler = new ScriptedHandler
        {
            ["/payment/detail"] = """{"status":"success","paymentId":"22416035","paidPrice":290.5}""",
            ["/v2/payment/refund"] = """{"status":"success"}"""
        };
        Assert.True((await Create(handler).RefundAsync(Oid, 100m)).Succeeded);
        Assert.DoesNotContain(handler.Requests, r => r.Url.EndsWith("/payment/cancel"));
    }

    [Theory]
    [InlineData(290, "290.0")]
    [InlineData(290.5, "290.5")]
    [InlineData(12.05, "12.05")]
    public void Prices_use_iyzico_format(decimal amount, string expected) =>
        Assert.Equal(expected, IyzicoPaymentProvider.FormatPrice(amount));

    [Theory]
    [InlineData("05551234567", "+905551234567")]
    [InlineData("5551234567", "+905551234567")]
    [InlineData("+90 555 123 45 67", "+905551234567")]
    public void Phone_numbers_become_gsm_format(string phone, string expected) =>
        Assert.Equal(expected, IyzicoPaymentProvider.GsmNumber(phone));

    private sealed class ScriptedHandler : HttpMessageHandler
    {
        private readonly Dictionary<string, string> _responses = new(StringComparer.OrdinalIgnoreCase);
        public List<(string Url, string Body, string Authorization, string Rnd)> Requests { get; } = [];

        public string this[string path] { set => _responses[path] = value; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var url = request.RequestUri!.ToString();
            Requests.Add((url, await request.Content!.ReadAsStringAsync(ct),
                request.Headers.TryGetValues("Authorization", out var a) ? a.Single() : "",
                request.Headers.TryGetValues("x-iyzi-rnd", out var r) ? r.Single() : ""));
            return _responses.TryGetValue(request.RequestUri.AbsolutePath, out var json)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") }
                : new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("not found") };
        }
    }
}
