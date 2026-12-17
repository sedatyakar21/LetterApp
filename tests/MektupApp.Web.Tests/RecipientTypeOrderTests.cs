using MektupApp.Domain.Letters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.DependencyInjection;

namespace MektupApp.Web.Tests;

/// <summary>Mektup yazma 3. adımındaki "Alıcı türü" listesi: Cezaevi, Asker, Sevgili / Aile / Arkadaş.</summary>
public class RecipientTypeOrderTests
{
    [Fact]
    public void Web_select_list_starts_with_inmate()
    {
        // Html.GetEnumSelectList<RecipientType>() bu metadata sırasını kullanır.
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddControllersWithViews();
        using var provider = services.BuildServiceProvider();
        var metadata = provider.GetRequiredService<IModelMetadataProvider>().GetMetadataForType(typeof(RecipientType));

        Assert.Equal(["Cezaevi", "Asker", "Sevgili / Aile / Arkadaş"],
            metadata.EnumGroupedDisplayNamesAndValues!.Select(e => e.Key.Name).ToArray());
    }

    [Fact]
    public void Stored_numeric_values_are_unchanged()
    {
        Assert.Equal(0, (int)RecipientType.Standard);
        Assert.Equal(1, (int)RecipientType.Soldier);
        Assert.Equal(2, (int)RecipientType.Inmate);
    }
}
