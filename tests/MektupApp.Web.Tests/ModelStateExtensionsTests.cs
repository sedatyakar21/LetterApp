using MektupApp.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace MektupApp.Web.Tests;

public class ModelStateExtensionsTests
{
    private static readonly string[] Prefixes = ["RecipientName", "RecipientAddress."];

    [Fact]
    public void Missing_contacts_do_not_block_the_draft()
    {
        var state = new ModelStateDictionary();
        state.AddModelError("RecipientName", "Alıcı adı zorunludur.");
        state.AddModelError("RecipientAddress.City", "İl zorunludur.");
        state.IgnoreRequiredErrors(Prefixes);
        Assert.True(state.IsValid);
    }

    [Fact]
    public void Other_errors_and_other_fields_still_block()
    {
        var state = new ModelStateDictionary();
        state.AddModelError("RecipientAddress.PostalCode", "Posta kodu 5 haneli olmalıdır.");
        state.IgnoreRequiredErrors(Prefixes);
        Assert.False(state.IsValid);

        state = new ModelStateDictionary();
        state.AddModelError("Content", "Mektup zorunludur.");
        state.IgnoreRequiredErrors(Prefixes);
        Assert.False(state.IsValid);
    }
}
