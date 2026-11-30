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
using Trislab.Modules.Translations.Domain;
using Trislab.Modules.Translations.Localization;
using Trislab.Modules.Translations.Services;

namespace Trislab.Modules.Translations.Features.v1.SetTranslationOverride;

public sealed class SetTranslationOverrideCommandHandler(TranslationsDbContext db, TranslationOverrideStore store, TimeProvider clock)
    : ICommandHandler<SetTranslationOverrideCommand, TranslationOverrideDto>
{
    public async ValueTask<TranslationOverrideDto> Handle(SetTranslationOverrideCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        TranslationOverride row;
        try
        {
            row = await UpsertAsync(command, cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException)
        {
            // Two first sets of one key at once: the other one inserted the row. Set it again, now as an update.
            db.ChangeTracker.Clear();
            row = await UpsertAsync(command, cancellationToken).ConfigureAwait(false);
        }

        await store.InvalidateAsync(cancellationToken).ConfigureAwait(false);
        return new TranslationOverrideDto(row.Id, row.Culture, row.Namespace, row.Key, row.Value, row.UpdatedAtUtc);
    }

    private async Task<TranslationOverride> UpsertAsync(SetTranslationOverrideCommand command, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var row = await db.Overrides.FirstOrDefaultAsync(
                o => o.Culture == command.Culture && o.Namespace == command.Namespace && o.Key == command.Key,
                cancellationToken)
            .ConfigureAwait(false);

        if (row is null)
        {
            row = TranslationOverride.Create(command.Culture, command.Namespace, command.Key, command.Value, now);
            db.Overrides.Add(row);
        }
        else
        {
            row.Change(command.Value, now);
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return row;
    }
}

public sealed class SetTranslationOverrideCommandValidator : AbstractValidator<SetTranslationOverrideCommand>
{
    public SetTranslationOverrideCommandValidator(ProductLanguages languages, IStringLocalizer<TranslationsResources> localizer)
    {
        ArgumentNullException.ThrowIfNull(languages);
        RuleFor(x => x.Culture).ProductLanguage(languages, localizer);
        RuleFor(x => x.Namespace).TranslationNamespace(localizer);
        RuleFor(x => x.Key)
            .NotEmpty().WithMessage(_ => localizer["Translations.KeyRequired"])
            .MaximumLength(TranslationOverride.KeyMaxLength)
            .WithMessage(_ => localizer["Translations.KeyTooLong", TranslationOverride.KeyMaxLength]);
        RuleFor(x => x.Value)
            .NotEmpty().WithMessage(_ => localizer["Translations.ValueRequired"])
            .MaximumLength(TranslationOverride.ValueMaxLength)
            .WithMessage(_ => localizer["Translations.ValueTooLong", TranslationOverride.ValueMaxLength]);

        // A back-end catalog (its namespace is a marker name, *Resources) formats its texts with {0}-style
        // placeholders: a text that can't be formatted is refused here. The localizer would fall back to
        // the catalog file anyway, but the operator should learn at once that the text is wrong.
        RuleFor(x => x.Value)
            .Must(IsFormattable)
            .When(x => x.Namespace.EndsWith("Resources", StringComparison.Ordinal) && !string.IsNullOrEmpty(x.Value))
            .WithMessage(_ => localizer["Translations.InvalidPlaceholders"]);
    }

    private static readonly object[] SampleArguments = [.. Enumerable.Range(0, 10).Select(i => (object)i)];

    internal static bool IsFormattable(string value)
    {
        try
        {
            _ = string.Format(System.Globalization.CultureInfo.InvariantCulture, value, SampleArguments);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}

public static class SetTranslationOverrideEndpoint
{
    internal static RouteHandlerBuilder MapSetTranslationOverrideEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapPut("/overrides",
                async (SetTranslationOverrideCommand command, IMediator mediator, CancellationToken cancellationToken) =>
                    TypedResults.Ok(await mediator.Send(command, cancellationToken)))
            .WithName("SetTranslationOverride")
            .WithSummary("Set the text of one key in one language and namespace")
            .RequirePermission(TranslationPermissions.OverrideTexts.Manage)
            .RequireProductOperator();
}
