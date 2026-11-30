using System.Collections.ObjectModel;
using FluentValidation;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Trislab.Framework.Core.Localization;
using Trislab.Framework.Shared.Identity.Authorization;
using Trislab.Modules.Translations.Contracts.Authorization;
using Trislab.Modules.Translations.Contracts.v1;
using Trislab.Modules.Translations.Data;
using Trislab.Modules.Translations.Localization;

namespace Trislab.Modules.Translations.Features.v1.ListTranslationOverrides;

public sealed class ListTranslationOverridesQueryHandler(TranslationsDbContext db)
    : IQueryHandler<ListTranslationOverridesQuery, ReadOnlyCollection<TranslationOverrideDto>>
{
    public async ValueTask<ReadOnlyCollection<TranslationOverrideDto>> Handle(ListTranslationOverridesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var overrides = db.Overrides.AsNoTracking();
        if (query.Culture is not null) overrides = overrides.Where(o => o.Culture == query.Culture);
        if (query.Namespace is not null) overrides = overrides.Where(o => o.Namespace == query.Namespace);

        var rows = await overrides
            .OrderBy(o => o.Culture).ThenBy(o => o.Namespace).ThenBy(o => o.Key)
            .Select(o => new TranslationOverrideDto(o.Id, o.Culture, o.Namespace, o.Key, o.Value, o.UpdatedAtUtc))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.AsReadOnly();
    }
}

public sealed class ListTranslationOverridesQueryValidator : AbstractValidator<ListTranslationOverridesQuery>
{
    public ListTranslationOverridesQueryValidator(ProductLanguages languages, IStringLocalizer<TranslationsResources> localizer)
    {
        ArgumentNullException.ThrowIfNull(languages);
        RuleFor(x => x.Culture!).ProductLanguage(languages, localizer).When(x => x.Culture is not null);
        RuleFor(x => x.Namespace!).TranslationNamespace(localizer).When(x => x.Namespace is not null);
    }
}

public static class ListTranslationOverridesEndpoint
{
    internal static RouteHandlerBuilder MapListTranslationOverridesEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet("/overrides/all",
                async (string? lng, string? ns, IMediator mediator, CancellationToken cancellationToken) =>
                    TypedResults.Ok(await mediator.Send(new ListTranslationOverridesQuery(lng, ns), cancellationToken)))
            .WithName("ListTranslationOverrides")
            .WithSummary("Every translation override of the product, optionally of one language and namespace")
            .RequirePermission(TranslationPermissions.OverrideTexts.View)
            .RequireProductOperator();
}
