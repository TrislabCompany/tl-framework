using Trislab.Framework.Core.Context;
using Trislab.Framework.Core.Localization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Localization;
using Microsoft.Extensions.DependencyInjection;

namespace Trislab.Framework.Web.Localization;

/// <summary>
/// Resolves the request culture from the language the signed-in user chose (<c>User.Locale</c>), read through
/// <see cref="IUserLocaleSource"/> (cached), never from the token, which carries only ids (ADR-015 of tl-product-ideas).
/// Sits after the query-string provider and before the Accept-Language provider: a locale in one of the product's
/// languages wins over the browser header; any other, none, or a host without a locale source falls through.
/// </summary>
public sealed class UserLocaleRequestCultureProvider(ProductLanguages languages) : RequestCultureProvider
{
    public override async Task<ProviderCultureResult?> DetermineProviderCultureResult(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);

        if (httpContext.User.Identity?.IsAuthenticated != true
            || httpContext.RequestServices?.GetService<IUserLocaleSource>() is not { } source)
        {
            return null;
        }

        var locale = await source.GetLocaleAsync(httpContext.User, httpContext.RequestAborted).ConfigureAwait(false);
        return languages.Contains(locale) ? new ProviderCultureResult(locale!) : null;
    }
}
