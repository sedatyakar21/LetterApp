namespace MektupApp.Web.Infrastructure;

/// <summary>
/// "www." ile gelen istekleri sitenin asıl adresine (Notifications:SiteUrl, ör. https://bimektubum.com) kalıcı yönlendirir.
/// İki adres ayrı açılırsa çerezler (çerez tercihi, giriş) birinde kayıtlıyken diğerinde yoktur: ziyaretçi çerez
/// bildirimini tekrar görür, oturumu düşmüş görünür. Yalnızca GET / HEAD yönlendirilir; ödeme sağlayıcısı bildirimleri
/// gibi POST istekleri olduğu gibi işlenir (yönlendirmede gövde kaybolabilir).
/// </summary>
public static class CanonicalHostRedirect
{
    public static IApplicationBuilder UseCanonicalHostRedirect(this IApplicationBuilder app, string? siteUrl)
    {
        if (!Uri.TryCreate(siteUrl, UriKind.Absolute, out var site) || site.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase))
            return app;
        var wwwHost = "www." + site.Host;
        return app.Use(async (context, next) =>
        {
            var request = context.Request;
            if ((HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method))
                && string.Equals(request.Host.Host, wwwHost, StringComparison.OrdinalIgnoreCase))
            {
                var target = $"{site.Scheme}://{site.Authority}{request.PathBase}{request.Path}{request.QueryString}";
                context.Response.Redirect(target, permanent: true);
                return;
            }
            await next();
        });
    }
}
