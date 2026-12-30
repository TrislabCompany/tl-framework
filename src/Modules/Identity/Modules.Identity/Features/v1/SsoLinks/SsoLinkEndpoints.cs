using FluentValidation;
using Trislab.Modules.Identity.Contracts.v1.SsoLinks;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Trislab.Modules.Identity.Features.v1.SsoLinks;

/// <summary>
/// The signed-in user's own linked sign-ins (ADR-015 of tl-product-ideas): list them, link a provider while signed in, and
/// remove one. Every signed-in user manages their own; nobody manages another's.
/// </summary>
public static class SsoLinkEndpoints
{
    internal static RouteHandlerBuilder MapGetMySsoLinksEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet("/sso-links", async (IMediator mediator, CancellationToken ct) =>
                TypedResults.Ok(await mediator.Send(new GetMySsoLinksQuery(), ct)))
            .WithName("GetMySsoLinks")
            .WithSummary("List the current user's linked sign-ins")
            .WithDescription("The single sign-on providers linked to the current user's account, whether a tenant of theirs requires each, and the providers the product offers.")
            .RequireAuthorization()
            .Produces<SsoLinksDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized);

    internal static RouteHandlerBuilder MapLinkSsoEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapPost("/sso-links", async Task<NoContent> (LinkSsoCommand command, IMediator mediator, CancellationToken ct) =>
            {
                await mediator.Send(command, ct);
                return TypedResults.NoContent();
            })
            .WithName("LinkSso")
            .WithSummary("Link a single sign-on provider to the current user's account")
            .WithDescription(
                "Only the front end's BFF calls this, after the OpenID Connect code flow it ran for the signed-in user; it "
                + "refuses the route from a browser. The ID token must be valid, fresh and unused (401), its subject not "
                + "linked to another account (409 Identity.SsoLinkedToAnotherAccount), and the provider must have verified "
                + "the account's own e-mail address (403 Identity.SsoLinkEmailMismatch). Lifts the block a removal left.")
            .RequireAuthorization()
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

    internal static RouteHandlerBuilder MapRemoveSsoLinkEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapDelete("/sso-links/{provider}", async Task<Results<NoContent, NotFound>> (string provider, IMediator mediator, CancellationToken ct) =>
                await mediator.Send(new RemoveSsoLinkCommand(provider), ct) ? TypedResults.NoContent() : TypedResults.NotFound())
            .WithName("RemoveSsoLink")
            .WithSummary("Remove a linked sign-in from the current user's account")
            .WithDescription(
                "Every session the provider signed in ends, in every tenant, and a sign-in with it no longer links the "
                + "account by its e-mail address until the user links it again while signed in. A provider that a tenant "
                + "of the user requires stays (409 Identity.SsoLinkRequiredByTenant). 404 when it isn't linked.")
            .RequireAuthorization()
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
}

public sealed class LinkSsoCommandValidator : AbstractValidator<LinkSsoCommand>
{
    public LinkSsoCommandValidator()
    {
        RuleFor(c => c.Provider).NotEmpty().MaximumLength(64);

        // An ID token is a few kilobytes; anything far larger is not one.
        RuleFor(c => c.IdToken).NotEmpty().MaximumLength(16 * 1024);
    }
}

public sealed class RemoveSsoLinkCommandValidator : AbstractValidator<RemoveSsoLinkCommand>
{
    public RemoveSsoLinkCommandValidator()
    {
        RuleFor(c => c.Provider).NotEmpty().MaximumLength(64);
    }
}
