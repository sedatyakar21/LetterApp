using MektupApp.Web.Infrastructure;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Caching.Memory;

namespace MektupApp.Web.Tests;

/// <summary>İletişim formundaki resimli güvenlik kodu.</summary>
public class SecurityCodeTests
{
    private readonly SecurityCodeService _codes = new(new EphemeralDataProtectionProvider(), new MemoryCache(new MemoryCacheOptions()));

    [Fact]
    public void Token_carries_a_five_digit_code_without_0_or_1()
    {
        for (var i = 0; i < 50; i++)
        {
            var code = _codes.CodeOf(_codes.CreateToken());
            Assert.NotNull(code);
            Assert.Matches("^[2-9]{5}$", code);
        }
    }

    [Fact]
    public void Correct_code_passes_once_then_cannot_be_reused()
    {
        var token = _codes.CreateToken();
        var code = _codes.CodeOf(token)!;

        Assert.True(_codes.Verify(token, $" {code[..2]} {code[2..]} ")); // boşluklar yok sayılır
        Assert.False(_codes.Verify(token, code));                          // aynı anahtar ikinci kez geçmez
    }

    [Fact]
    public void Wrong_missing_or_tampered_inputs_fail()
    {
        var token = _codes.CreateToken();
        var code = _codes.CodeOf(token)!;
        var wrong = new string(code.Select(c => c == '9' ? '2' : (char)(c + 1)).ToArray());

        Assert.False(_codes.Verify(token, wrong));
        Assert.False(_codes.Verify(token, ""));
        Assert.False(_codes.Verify(token, null));
        Assert.False(_codes.Verify(null, code));
        Assert.False(_codes.Verify(token[..^4] + "AAAA", code));
        Assert.Null(_codes.CodeOf("bozuk-anahtar"));
        // Yanlış denemeden sonra doğru kod hâlâ kabul edilir (anahtar yalnızca doğru girilince harcanır).
        Assert.True(_codes.Verify(token, code));
    }

    [Fact]
    public void Token_from_another_key_ring_is_rejected()
    {
        var other = new SecurityCodeService(new EphemeralDataProtectionProvider(), new MemoryCache(new MemoryCacheOptions()));
        var token = other.CreateToken();
        Assert.False(_codes.Verify(token, other.CodeOf(token)));
    }

    [Fact]
    public void Image_draws_digits_as_lines_not_text_and_changes_every_time()
    {
        var first = SecurityCodeService.RenderSvg("23456");
        var second = SecurityCodeService.RenderSvg("23456");

        Assert.StartsWith("<svg", first);
        Assert.DoesNotContain("<text", first);
        Assert.DoesNotContain("23456", first);
        Assert.Equal(5, first.Split("<g ").Length - 1);
        Assert.NotEqual(first, second);
    }
}
