using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MektupApp.Infrastructure.Notifications;

namespace MektupApp.Infrastructure.Tests;

public class FcmPushSenderTests
{
    [Fact]
    public void Message_has_notification_data_and_platform_settings()
    {
        var json = FcmPushSender.BuildMessage("tok", "Başlık", "Metin",
            new Dictionary<string, string> { ["screen"] = "letter", ["letterId"] = "42" }, "bimektubum").ToJsonString();
        var m = JsonDocument.Parse(json).RootElement.GetProperty("message");
        Assert.Equal("tok", m.GetProperty("token").GetString());
        Assert.Equal("Başlık", m.GetProperty("notification").GetProperty("title").GetString());
        Assert.Equal("Metin", m.GetProperty("notification").GetProperty("body").GetString());
        Assert.Equal("letter", m.GetProperty("data").GetProperty("screen").GetString());
        Assert.Equal("42", m.GetProperty("data").GetProperty("letterId").GetString());
        Assert.Equal("HIGH", m.GetProperty("android").GetProperty("priority").GetString());
        Assert.Equal("bimektubum", m.GetProperty("android").GetProperty("notification").GetProperty("channel_id").GetString());
        Assert.Equal("default", m.GetProperty("apns").GetProperty("payload").GetProperty("aps").GetProperty("sound").GetString());
    }

    private static string Error(int code, string status, string message, string? errorCode) =>
        JsonSerializer.Serialize(new
        {
            error = new
            {
                code,
                message,
                status,
                details = errorCode is null
                    ? Array.Empty<object>()
                    : new object[] { new Dictionary<string, string> { ["@type"] = "type.googleapis.com/google.firebase.fcm.v1.FcmError", ["errorCode"] = errorCode } }
            }
        });

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "NOT_FOUND", "Requested entity was not found.", "UNREGISTERED", true)]
    [InlineData(HttpStatusCode.Forbidden, "PERMISSION_DENIED", "SenderId mismatch", "SENDER_ID_MISMATCH", true)]
    [InlineData(HttpStatusCode.BadRequest, "INVALID_ARGUMENT", "The registration token is not a valid FCM registration token", "INVALID_ARGUMENT", true)]
    [InlineData(HttpStatusCode.BadRequest, "INVALID_ARGUMENT", "Invalid value at 'message.data[0].value'", "INVALID_ARGUMENT", false)]
    [InlineData(HttpStatusCode.TooManyRequests, "RESOURCE_EXHAUSTED", "Quota exceeded", "QUOTA_EXCEEDED", false)]
    [InlineData(HttpStatusCode.ServiceUnavailable, "UNAVAILABLE", "The service is currently unavailable.", "UNAVAILABLE", false)]
    [InlineData(HttpStatusCode.Unauthorized, "UNAUTHENTICATED", "Request had invalid authentication credentials.", null, false)]
    public void Errors_mark_only_invalid_tokens_as_permanent(HttpStatusCode status, string state, string message, string? errorCode, bool permanent)
    {
        var r = FcmPushSender.ParseError(status, Error((int)status, state, message, errorCode));
        Assert.False(r.Success);
        Assert.Equal(permanent, r.Permanent);
        Assert.Contains(((int)status).ToString(), r.Error);
        Assert.Contains(message, r.Error);
    }

    [Fact]
    public void Non_json_error_is_temporary_and_shortened()
    {
        var r = FcmPushSender.ParseError(HttpStatusCode.BadGateway, "<html>" + new string('x', 500) + "</html>");
        Assert.False(r.Permanent);
        Assert.True(r.Error!.Length < 200);
    }

    [Fact]
    public void Service_account_jwt_is_signed_with_the_private_key()
    {
        using var rsa = RSA.Create(2048);
        var json = JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["type"] = "service_account",
            ["project_id"] = "bimektubum-test",
            ["private_key"] = rsa.ExportPkcs8PrivateKeyPem(),
            ["client_email"] = "firebase-adminsdk@bimektubum-test.iam.gserviceaccount.com",
            ["token_uri"] = "https://oauth2.googleapis.com/token"
        });
        var account = FcmPushSender.ServiceAccount.Parse(json);
        Assert.Equal("bimektubum-test", account.ProjectId);

        var now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        var jwt = account.CreateJwt("https://www.googleapis.com/auth/firebase.messaging", now);
        var parts = jwt.Split('.');
        Assert.Equal(3, parts.Length);

        var header = JsonDocument.Parse(FromBase64Url(parts[0])).RootElement;
        Assert.Equal("RS256", header.GetProperty("alg").GetString());
        var payload = JsonDocument.Parse(FromBase64Url(parts[1])).RootElement;
        Assert.Equal(account.ClientEmail, payload.GetProperty("iss").GetString());
        Assert.Equal("https://oauth2.googleapis.com/token", payload.GetProperty("aud").GetString());
        Assert.Equal("https://www.googleapis.com/auth/firebase.messaging", payload.GetProperty("scope").GetString());
        Assert.Equal(1_800_000_000, payload.GetProperty("iat").GetInt64());
        Assert.Equal(1_800_003_600, payload.GetProperty("exp").GetInt64());

        Assert.True(rsa.VerifyData(Encoding.ASCII.GetBytes($"{parts[0]}.{parts[1]}"), FromBase64Url(parts[2]),
            HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
    }

    [Fact]
    public void Service_account_without_private_key_is_rejected()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            FcmPushSender.ServiceAccount.Parse("{\"project_id\":\"p\",\"client_email\":\"e@x\"}"));
        Assert.Contains("private_key", ex.Message);
    }

    [Fact]
    public void Tokens_are_shortened_in_logs()
    {
        Assert.Equal("abcdefgh…uvwxyz", FcmPushSender.ShortToken("abcdefghijklmnopqrstuvwxyz"));
        Assert.Equal("kisa", FcmPushSender.ShortToken("kisa"));
    }

    private static byte[] FromBase64Url(string s)
    {
        s = s.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(s.PadRight(s.Length + (4 - s.Length % 4) % 4, '='));
    }
}
