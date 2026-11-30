using System.Security.Claims;
using Trislab.Framework.Core.Localization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Localization;

namespace Trislab.Framework.Web.Localization;

/// <summary>
/// Resolves the request culture from the authenticated user's <c>locale</c> claim
/// (mirrors the persisted <c>User.Locale</c>). Sits after the query-string provider and before
/// the Accept-Language provider: a claim in one of the product's languages wins over the browser
/// header, any other or absent claim falls through to the next provider.
/// </summary>
public sealed class UserLocaleRequestCultureProvider(ProductLanguages languages) : RequestCultureProvider
{
    public override Task<ProviderCultureResult?> DetermineProviderCultureResult(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);

        var claim = httpContext.User.FindFirstValue("locale");
        if (languages.Contains(claim))
        {
            return Task.FromResult<ProviderCultureResult?>(new ProviderCultureResult(claim!));
        }

        return NullProviderCultureResult;
    }
}
