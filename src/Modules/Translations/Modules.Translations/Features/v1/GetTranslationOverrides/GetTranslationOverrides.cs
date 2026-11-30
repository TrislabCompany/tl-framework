using FluentValidation;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Net.Http.Headers;
using Trislab.Framework.Core.Localization;
using Trislab.Modules.Translations.Contracts.v1;
using Trislab.Modules.Translations.Localization;
using Trislab.Modules.Translations.Services;

namespace Trislab.Modules.Translations.Features.v1.GetTranslationOverrides;

public sealed class GetTranslationOverridesQueryHandler(TranslationOverrideStore store)
    : IQueryHandler<GetTranslationOverridesQuery, TranslationOverridesResult>
{
    public async ValueTask<TranslationOverridesResult> Handle(GetTranslationOverridesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var snapshot = await store.GetAsync(cancellationToken).ConfigureAwait(false);
        var slice = snapshot.Slice(query.Culture, query.Namespace);
        return new TranslationOverridesResult(slice.Entries, slice.ETag);
    }
}

public sealed class GetTranslationOverridesQueryValidator : AbstractValidator<GetTranslationOverridesQuery>
{
    public GetTranslationOverridesQueryValidator(ProductLanguages languages, IStringLocalizer<TranslationsResources> localizer)
    {
        ArgumentNullException.ThrowIfNull(languages);
        RuleFor(x => x.Culture).ProductLanguage(languages, localizer);
        RuleFor(x => x.Namespace).TranslationNamespace(localizer);
    }
}

public static class GetTranslationOverridesEndpoint
{
    /// <summary>
    /// GET /overrides?lng=sl-SI&amp;ns=common: the overrides of one language and namespace, anonymous.
    /// The browser keeps the response and asks again with If-None-Match (<c>Cache-Control: no-cache</c>);
    /// an unchanged set answers 304 with no body, so a front end revalidates every start for a few bytes.
    /// </summary>
    internal static RouteHandlerBuilder MapGetTranslationOverridesEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet("/overrides",
                async Task<Results<Ok<IReadOnlyDictionary<string, string>>, StatusCodeHttpResult>> (
                    string lng, string ns, HttpContext context, IMediator mediator, CancellationToken cancellationToken) =>
                {
                    var result = await mediator.Send(new GetTranslationOverridesQuery(lng, ns), cancellationToken);

                    var headers = context.Response.GetTypedHeaders();
                    headers.ETag = new EntityTagHeaderValue(result.ETag);
                    headers.CacheControl = new CacheControlHeaderValue { NoCache = true };
                    // The texts are in the language asked for, whatever the request negotiated.
                    context.Response.Headers.ContentLanguage = lng;

                    var requested = context.Request.GetTypedHeaders().IfNoneMatch;
                    if (requested.Any(tag => tag.Compare(headers.ETag, useStrongComparison: false) || tag.Equals(EntityTagHeaderValue.Any)))
                    {
                        return TypedResults.StatusCode(StatusCodes.Status304NotModified);
                    }

                    return TypedResults.Ok(result.Entries);
                })
            .WithName("GetTranslationOverrides")
            .WithSummary("The product's overrides of one language and namespace, with an ETag")
            .AllowAnonymous();
}
