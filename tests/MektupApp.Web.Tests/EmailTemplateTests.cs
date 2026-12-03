using MektupApp.Application.Notifications;
using MektupApp.Domain.Common;
using MektupApp.Domain.Notifications;

namespace MektupApp.Web.Tests;

public class EmailTemplateTests
{
    private sealed class FakeOverrides : IEmailTemplateOverrides
    {
        public Dictionary<EmailTemplateKey, EmailTemplateText> Items { get; } = [];
        public EmailTemplateText? Find(EmailTemplateKey key) => Items.GetValueOrDefault(key);
        public void Invalidate() { }
    }

    private static NotificationTemplates Templates(IEmailTemplateOverrides? o = null) =>
        new(new NotificationOptions { SiteUrl = "https://bimektubum.com" }, o);

    [Fact]
    public void Every_template_key_has_a_definition_and_defaults_use_only_allowed_placeholders()
    {
        foreach (var key in Enum.GetValues<EmailTemplateKey>())
        {
            var d = EmailTemplateCatalog.Get(key);
            var allowed = d.Placeholders.Concat(EmailTemplateCatalog.Common).Select(p => p.Name).ToHashSet();
            var used = new[] { d.Default.Subject, d.Default.Heading, d.Default.Body, d.Default.ButtonText }
                .SelectMany(s => NotificationTemplates.PlaceholderPattern().Matches(s).Select(m => m.Groups[1].Value));
            Assert.All(used, n => Assert.Contains(n, allowed));
        }
    }

    [Fact]
    public void Default_text_is_filled_with_values()
    {
        var c = Templates().LetterShipped("Ayşe Kaya", "Mehmet <b>", "RR123TR");
        Assert.DoesNotContain("{", c.EmailSubject + c.EmailText);
        Assert.Contains("RR123TR", c.EmailHtml);
        Assert.Contains("Mehmet &lt;b&gt;", c.EmailHtml); // değer kaçışlanır
        Assert.DoesNotContain("Mehmet <b>", c.EmailHtml);
    }

    [Fact]
    public void Override_is_used_and_admin_text_cannot_inject_html()
    {
        var o = new FakeOverrides();
        o.Items[EmailTemplateKey.Welcome] = new("Merhaba {Ad} – {Marka}", "Selam {Ad}",
            "Birinci **kalın** paragraf <script>x</script>\nalt satır\n\nİkinci paragraf {ReferansNo}", "Başla");

        var c = Templates(o).Welcome("Ayşe Kaya", "AY4821");

        Assert.Equal("Merhaba Ayşe – BiMektubum", c.EmailSubject);
        Assert.Contains("<strong>kalın</strong>", c.EmailHtml);
        Assert.Contains("&lt;script&gt;", c.EmailHtml);
        Assert.DoesNotContain("<script>", c.EmailHtml);
        Assert.Contains("paragraf &lt;script&gt;x&lt;/script&gt;<br>alt satır", c.EmailHtml);
        Assert.Contains("İkinci paragraf AY4821", c.EmailHtml);
        Assert.Contains(">Başla</a>", c.EmailHtml);
        Assert.Contains("Birinci kalın paragraf", c.EmailText); // düz metinde ** kalmaz
    }

    [Fact]
    public void Code_placeholder_is_highlighted()
    {
        var c = Templates().RegistrationCode("Ayşe", "482913", TimeSpan.FromMinutes(15), Guid.NewGuid());
        Assert.Contains("letter-spacing:3px\">482913</strong>", c.EmailHtml);
        Assert.Contains("15 dakika", c.EmailText);
    }

    [Fact]
    public void Entity_requires_all_fields_and_normalizes_line_breaks()
    {
        var t = EmailTemplate.Create(EmailTemplateKey.Welcome, "K", "B", "a\r\nb", "Btn", "admin");
        Assert.Equal("a\nb", t.Body);
        Assert.Throws<DomainException>(() => t.Update("", "B", "x", "Btn", "admin"));
        Assert.Throws<DomainException>(() => EmailTemplate.Create((EmailTemplateKey)999, "K", "B", "x", "Btn", "admin"));
    }
}
