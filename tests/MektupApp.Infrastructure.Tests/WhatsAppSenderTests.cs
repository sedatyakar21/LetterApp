using System.Net;
using System.Text.Json.Nodes;
using MektupApp.Infrastructure.Notifications;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace MektupApp.Infrastructure.Tests;

public class WhatsAppSenderTests
{
    private static readonly WhatsAppOptions Options = new()
    {
        AccessToken = "test-token", PhoneNumberId = "123456789012345", TemplateName = "uyelik_kodu", ApiVersion = "v23.0"
    };

    [Fact]
    public void Customer_template_has_ordered_body_params_and_url_button_param()
    {
        var o = new WhatsAppOptions { AccessToken = "t", PhoneNumberId = "1", TemplateName = "k", LetterDeliveredTemplateName = "mektup_teslim_edildi" };
        Assert.Equal("mektup_teslim_edildi", o.CustomerTemplateName("LetterDelivered"));
        Assert.Null(o.CustomerTemplateName("OrderPaid"));

        var json = JsonNode.Parse(CloudApiWhatsAppSender.BuildTemplate(o, "mektup_teslim_edildi", "5551234567",
            ["Ayşe", "Mehmet\nKaya"], "abc-123"))!;
        Assert.Equal("+905551234567", json["to"]!.GetValue<string>());
        var template = json["template"]!;
        Assert.Equal("mektup_teslim_edildi", template["name"]!.GetValue<string>());
        var body = template["components"]![0]!["parameters"]!;
        Assert.Equal(["Ayşe", "Mehmet Kaya"], body.AsArray().Select(p => p!["text"]!.GetValue<string>())); // satır sonu yasak
        var button = template["components"]![1]!;
        Assert.Equal(("button", "url", "0", "abc-123"), (button["type"]!.GetValue<string>(), button["sub_type"]!.GetValue<string>(),
            button["index"]!.GetValue<string>(), button["parameters"]![0]!["text"]!.GetValue<string>()));
    }

    [Fact]
    public void Request_is_an_authentication_template_with_code_in_body_and_copy_button()
    {
        var json = JsonNode.Parse(CloudApiWhatsAppSender.BuildRequest(Options, "5551234567", "042913"))!;
        Assert.Equal("whatsapp", json["messaging_product"]!.GetValue<string>());
        Assert.Equal("+905551234567", json["to"]!.GetValue<string>());
        Assert.Equal("template", json["type"]!.GetValue<string>());
        var template = json["template"]!;
        Assert.Equal("uyelik_kodu", template["name"]!.GetValue<string>());
        Assert.Equal("tr", template["language"]!["code"]!.GetValue<string>());

        var body = template["components"]![0]!;
        Assert.Equal("body", body["type"]!.GetValue<string>());
        Assert.Equal("042913", body["parameters"]![0]!["text"]!.GetValue<string>());
        var button = template["components"]![1]!;
        Assert.Equal("button", button["type"]!.GetValue<string>());
        Assert.Equal("url", button["sub_type"]!.GetValue<string>());
        Assert.Equal("0", button["index"]!.GetValue<string>());
        Assert.Equal("042913", button["parameters"]![0]!["text"]!.GetValue<string>());
    }

    [Fact]
    public void Responses_are_parsed()
    {
        var ok = CloudApiWhatsAppSender.ParseResponse(200,
            """{"messaging_product":"whatsapp","contacts":[{"input":"+905551234567","wa_id":"905551234567"}],"messages":[{"id":"wamid.ABC"}]}""");
        Assert.True(ok.Success);
        Assert.Equal("wamid.ABC", ok.MessageId);

        var template = CloudApiWhatsAppSender.ParseResponse(404,
            """{"error":{"message":"(#132001) Template name does not exist in the translation","type":"OAuthException","code":132001,"error_data":{"messaging_product":"whatsapp","details":"template name (x) does not exist in tr"},"fbtrace_id":"A"}}""");
        Assert.False(template.Success);
        Assert.True(template.Permanent);
        Assert.Contains("132001", template.Error);

        var rate = CloudApiWhatsAppSender.ParseResponse(400,
            """{"error":{"message":"(#130429) Rate limit hit","code":130429,"error_data":{"details":"Cloud API message throughput has been reached."}}}""");
        Assert.False(rate.Success);
        Assert.False(rate.Permanent);
        Assert.Contains("throughput", rate.Error);

        var html = CloudApiWhatsAppSender.ParseResponse(502, "<html>Bad gateway</html>");
        Assert.False(html.Success);
        Assert.Contains("502", html.Error);
    }

    [Fact]
    public async Task Sends_to_the_phone_number_id_with_bearer_token()
    {
        var handler = new Handler();
        var sender = new CloudApiWhatsAppSender(new HttpClient(handler), Microsoft.Extensions.Options.Options.Create(Options),
            NullLogger<CloudApiWhatsAppSender>.Instance);

        var r = await sender.SendCodeAsync("5551234567", "123456");
        Assert.True(r.Success);
        Assert.Equal("https://graph.facebook.com/v23.0/123456789012345/messages", handler.Uri);
        Assert.Equal("Bearer test-token", handler.Auth);
        Assert.Contains("\"123456\"", handler.Body);
    }

    private sealed class Handler : HttpMessageHandler
    {
        public string? Uri, Auth, Body;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Uri = request.RequestUri!.ToString();
            Auth = request.Headers.Authorization?.ToString();
            Body = await request.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"messages":[{"id":"wamid.X"}]}""") };
        }
    }
}
