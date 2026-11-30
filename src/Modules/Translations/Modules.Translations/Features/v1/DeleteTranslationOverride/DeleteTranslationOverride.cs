using FluentValidation;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Trislab.Framework.Core.Exceptions;
using Trislab.Framework.Shared.Identity.Authorization;
using Trislab.Modules.Translations.Contracts.Authorization;
using Trislab.Modules.Translations.Contracts.v1;
using Trislab.Modules.Translations.Data;
using Trislab.Modules.Translations.Localization;
using Trislab.Modules.Translations.Services;

namespace Trislab.Modules.Translations.Features.v1.DeleteTranslationOverride;

public sealed class DeleteTranslationOverrideCommandHandler(TranslationsDbContext db, TranslationOverrideStore store)
    : ICommandHandler<DeleteTranslationOverrideCommand, Unit>
{
    public async ValueTask<Unit> Handle(DeleteTranslationOverrideCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var row = await db.Overrides.FirstOrDefaultAsync(o => o.Id == command.Id, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException("Translation override not found.")
                .Localized<TranslationsResources>("Translations.OverrideNotFound");

        db.Overrides.Remove(row);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await store.InvalidateAsync(cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }
}

public sealed class DeleteTranslationOverrideCommandValidator : AbstractValidator<DeleteTranslationOverrideCommand>
{
    public DeleteTranslationOverrideCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
    }
}

public static class DeleteTranslationOverrideEndpoint
{
    internal static RouteHandlerBuilder MapDeleteTranslationOverrideEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapDelete("/overrides/{id:guid}",
                async (Guid id, IMediator mediator, CancellationToken cancellationToken) =>
                {
                    await mediator.Send(new DeleteTranslationOverrideCommand(id), cancellationToken);
                    return TypedResults.NoContent();
                })
            .WithName("DeleteTranslationOverride")
            .WithSummary("Remove one translation override")
            .RequirePermission(TranslationPermissions.OverrideTexts.Manage)
            .RequireProductOperator();
}
