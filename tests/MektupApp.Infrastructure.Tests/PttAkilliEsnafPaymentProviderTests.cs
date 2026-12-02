using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MektupApp.Application.Abstractions;
using MektupApp.Domain.Common;
using MektupApp.Infrastructure.Payments;
using Microsoft.Extensions.Logging.Abstractions;

namespace MektupApp.Infrastructure.Tests;

/// <summary>
/// PTT Akıllı Esnaf adapter'ı gerçek servise gitmeden test edilir. Hash formülü
/// (akilliesnaf.ptt.gov.tr/developer → Hash Üretimi) testte bağımsız olarak yeniden hesaplanır.
/// Değerler örnek amaçlıdır; gerçek PTT bilgileri değildir.
/// </summary>
public class PttAkilliEsnafPaymentProviderTests
{
    private const string ClientId = "1000000999";
    private const string ApiUser = "test_user";
    private const string ApiPass = "test-api-pass";
    private const string Oid = "MK20261202120000ABCDEF12";   // 24 karakter
    private const string OrderId = "261202120000ABCDEF12";   // PTT: en fazla 20

    private static PttAkilliEsnafPaymentProvider Create(ScriptedHandler handler) =>
        new(new HttpClient(handler), Microsoft.Extensions.Options.Options.Create(new PaymentOptions
        {
            Provider = "PttAkilliEsnaf",
            PttAkilliEsnaf = new PttAkilliEsnafOptions { ClientId = ClientId, ApiUser = ApiUser, ApiPass = ApiPass }
        }), NullLogger<PttAkilliEsnafPaymentProvider>.Instance);

    private static string ExpectedHash(string rnd, string timeSpan) =>
        Convert.ToBase64String(SHA512.HashData(Encoding.UTF8.GetBytes(ApiPass + ClientId + ApiUser + rnd + timeSpan)));

    private static PaymentStartRequest SampleStart() => new(
        Oid, 290.50m,
        new PaymentBuyer("Ayşe Yılmaz", "ayse@example.com", "05551234567", "Bursa", "85.100.10.20"),
        [new PaymentBasketItem("Mektup gönderimi - Ali Veli", 290.50m, 1)],
        "https://mektupapp.example/mektup/1/odeme/sonuc?oid=X&cerceve=1",
        "https://mektupapp.example/mektup/1/odeme/sonuc?oid=X&cerceve=1");

    private static string Inquiry(params object[] transactions) => JsonSerializer.Serialize(new
    {
        Count = transactions.Length, Transactions = transactions, Code = 0, Message = "Başarılı"
    });

    private static object Tx(string bankCode, int type = 1, long amount = 29050, string? date = null) => new
    {
        TransactionType = type, CreateDate = "20261202120100", OrderId, BankResponseCode = bankCode,
        BankResponseMessage = bankCode == "00" ? "Onaylandı" : "Yetersiz bakiye", Amount = amount, Currency = 949,
        TransactionDate = int.Parse(date ?? "20200101", CultureInfo.InvariantCulture), Code = 0
    };

    private static string Today => TurkeyTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture);

    [Fact]
    public async Task ThreeD_payment_request_matches_ptt_spec()
    {
        var handler = new ScriptedHandler { ["threeDPayment"] = """{"code":0,"message":"Başarılı","threeDSessionId":"SESS/123","transactionId":"9"}""" };
        var result = await Create(handler).StartAsync(SampleStart());

        Assert.True(result.Succeeded, result.Error);
        Assert.Equal("https://prepaeo.ptt.gov.tr/api/Payment/threeDSecure/SESS%2F123", result.FormUrl);

        var (url, body) = handler.Requests.Single();
        Assert.Equal("https://prepaeo.ptt.gov.tr/api/Payment/threeDPayment", url);
        Assert.Equal(long.Parse(ClientId), body.GetProperty("clientId").GetInt64());
        Assert.Equal(ApiUser, body.GetProperty("apiUser").GetString());
        Assert.Equal(29050, body.GetProperty("amount").GetInt64());          // kuruş
        Assert.Equal(949, body.GetProperty("currency").GetInt32());
        Assert.Equal(0, body.GetProperty("installmentCount").GetInt32());
        Assert.Equal(OrderId, body.GetProperty("orderId").GetString());
        Assert.True(body.GetProperty("orderId").GetString()!.Length <= 20);

        var rnd = body.GetProperty("rnd").GetString()!;
        var timeSpan = body.GetProperty("timeSpan").GetString()!;
        Assert.InRange(rnd.Length, 1, 24);
        Assert.Matches("^\\d{14}$", timeSpan);
        Assert.Equal(ExpectedHash(rnd, timeSpan), body.GetProperty("hash").GetString());

        var callback = new Uri(body.GetProperty("callbackUrl").GetString()!);
        Assert.Equal("https://mektupapp.example/odeme/ptt/donus", callback.GetLeftPart(UriPartial.Path));
        Assert.Contains("oid=" + Oid, callback.Query);
        Assert.Contains("next=" + Uri.EscapeDataString(SampleStart().SuccessUrl), callback.Query);
    }

    [Fact]
    public async Task ThreeD_payment_error_is_reported()
    {
        var handler = new ScriptedHandler { ["threeDPayment"] = """{"Code":997,"Message":"Hash Hatası"}""" };
        var result = await Create(handler).StartAsync(SampleStart());
        Assert.False(result.Succeeded);
        Assert.Null(result.FormUrl);
        Assert.Contains("Hash Hatası", result.Error);
    }

    [Fact]
    public async Task Return_is_confirmed_by_inquiry_not_by_posted_values()
    {
        var handler = new ScriptedHandler { ["inquiry"] = Inquiry(Tx("00")) };
        // Tarayıcıdan gelen form "başarısız" dese de karar sorgudan verilir.
        var form = new Dictionary<string, string> { ["OrderId"] = OrderId, ["BankResponseCode"] = "51" };

        var n = await Create(handler).ConfirmReturnAsync(form);

        Assert.NotNull(n);
        Assert.Equal(Oid, n!.MerchantOid);
        Assert.True(n.Success);
        Assert.Equal(290.50m, n.TotalAmount);
        Assert.True(n.IsTest);
        var (url, body) = handler.Requests.Single();
        Assert.EndsWith("/inquiry", url);
        Assert.Equal(OrderId, body.GetProperty("orderId").GetString());
    }

    [Fact]
    public async Task Declined_sale_is_failure_with_bank_message()
    {
        var n = await Create(new ScriptedHandler { ["inquiry"] = Inquiry(Tx("51")) }).QueryAsync(Oid);
        Assert.NotNull(n);
        Assert.False(n!.Success);
        Assert.Contains("Yetersiz bakiye", n.FailureReason);
    }

    [Theory]
    [InlineData("""{"Count":0,"Transactions":[],"Code":0,"Message":""}""")]   // kayıt yok: müşteri ödemedi / henüz belli değil
    [InlineData("""{"Code":997,"Message":"Hash Hatası"}""")]                // sorgu başarısız
    [InlineData("<html>bakım</html>")]                                        // geçersiz yanıt
    public async Task Unknown_result_returns_null(string response)
    {
        Assert.Null(await Create(new ScriptedHandler { ["inquiry"] = response }).QueryAsync(Oid));
    }

    [Fact]
    public async Task Approved_non_sale_transaction_is_not_treated_as_paid()
    {
        Assert.Null(await Create(new ScriptedHandler { ["inquiry"] = Inquiry(Tx("00", type: 2)) }).QueryAsync(Oid));
    }

    [Fact]
    public async Task Return_without_order_id_is_ignored()
    {
        var handler = new ScriptedHandler();
        Assert.Null(await Create(handler).ConfirmReturnAsync(new Dictionary<string, string> { ["oid"] = "<script>" }));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Same_day_full_refund_voids_the_sale()
    {
        var handler = new ScriptedHandler
        {
            ["inquiry"] = Inquiry(Tx("00", date: Today)),
            ["void"] = """{"OrderId":"x","BankResponseCode":"00","Code":0,"Message":"Başarılı"}"""
        };
        var result = await Create(handler).RefundAsync(Oid, 290.50m);

        Assert.True(result.Succeeded, result.Error);
        Assert.Equal(["inquiry", "void"], handler.Requests.Select(r => r.Url.Split('/')[^1]));
        Assert.False(handler.Requests[1].Body.TryGetProperty("amount", out _));
    }

    [Fact]
    public async Task Older_or_partial_refund_uses_refund_with_amount()
    {
        var handler = new ScriptedHandler
        {
            ["inquiry"] = Inquiry(Tx("00", date: "20200101")),
            ["refund"] = """{"Code":0,"Message":"Başarılı","BankResponseCode":"00"}"""
        };
        var result = await Create(handler).RefundAsync(Oid, 100m);

        Assert.True(result.Succeeded, result.Error);
        var refund = handler.Requests.Last();
        Assert.EndsWith("/refund", refund.Url);
        Assert.Equal(10000, refund.Body.GetProperty("amount").GetInt64());
        Assert.Equal(OrderId, refund.Body.GetProperty("orderId").GetString());
    }

    [Fact]
    public async Task Refund_rejection_is_reported()
    {
        var handler = new ScriptedHandler
        {
            ["inquiry"] = Inquiry(Tx("00")),
            ["refund"] = """{"Code":103,"Message":"İade Tutarı Satış Tutarından Büyük Olamaz"}"""
        };
        var result = await Create(handler).RefundAsync(Oid, 500m);
        Assert.False(result.Succeeded);
        Assert.Contains("103", result.Error);
    }

    [Fact]
    public void Order_id_round_trips_and_fits_ptt_limit()
    {
        Assert.Equal(OrderId, PttAkilliEsnafPaymentProvider.ToOrderId(Oid));
        Assert.Equal(Oid, PttAkilliEsnafPaymentProvider.FromOrderId(OrderId));
    }

    [Fact]
    public void Hash_matches_documented_formula()
    {
        Assert.Equal(ExpectedHash("123456ABC", "20221012010436"),
            PttAkilliEsnafPaymentProvider.Hash(ApiPass, ClientId, ApiUser, "123456ABC", "20221012010436"));
    }

    /// <summary>Yöntem adına (URL'nin son parçası) göre hazır yanıt döner; istekleri kaydeder.</summary>
    private sealed class ScriptedHandler : HttpMessageHandler
    {
        private readonly Dictionary<string, string> _responses = new(StringComparer.OrdinalIgnoreCase);
        public List<(string Url, JsonElement Body)> Requests { get; } = [];

        public string this[string method] { set => _responses[method] = value; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var url = request.RequestUri!.ToString();
            Requests.Add((url, JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct)).RootElement.Clone()));
            var method = url.Split('/')[^1];
            return _responses.TryGetValue(method, out var json)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") }
                : new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("not found") };
        }
    }
}
