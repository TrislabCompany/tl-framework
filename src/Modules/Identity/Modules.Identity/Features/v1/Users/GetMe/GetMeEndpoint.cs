using System.Security.Claims;
using Trislab.Framework.Core.Exceptions;
using Trislab.Framework.Shared.Constants;
using Trislab.Framework.Shared.Identity.Claims;
using Trislab.Modules.Identity.Contracts.DTOs;
using Trislab.Modules.Identity.Contracts.Services;
using Trislab.Modules.Identity.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Trislab.Modules.Identity.Features.v1.Users.GetMe;

public static class GetMeEndpoint
{
    /// <summary>
    /// <c>GET /identity/me</c>: who the caller is in the token's tenant (ADR-015 of tl-product-ideas). The access token
    /// carries only ids; a front end reads the name, e-mail, image, language and roles here, and the permissions
    /// from <c>/identity/permissions</c>. Both are cached on the server per user and tenant, and the realtime event
    /// <c>UserInfoChanged</c> tells the front end when to fetch them again.
    /// </summary>
    internal static RouteHandlerBuilder MapGetMeEndpoint(this IEndpointRouteBuilder endpoints)
    {
        return endpoints.MapGet("/me", async (
            ClaimsPrincipal user,
            UserInfoService users,
            IRequestContextService requestContext,
            CancellationToken cancellationToken) =>
        {
            if (user.GetUserId() is not { Length: > 0 } userId || user.GetTenant() is not { Length: > 0 } tenantId)
            {
                throw new UnauthorizedException();
            }

            // A former or deactivated member gets no answer: their token still names the tenant until it expires.
            var info = await users.GetAsync(userId, tenantId, cancellationToken).ConfigureAwait(false)
                ?? throw new UnauthorizedException();

            MeImpersonationDto? impersonation = null;
            if (user.FindFirst(ClaimConstants.ActorSubject)?.Value is { Length: > 0 } actorId
                && user.FindFirst(ClaimConstants.ActorTenant)?.Value is { Length: > 0 } actorTenant)
            {
                var actor = await users.GetAsync(actorId, actorTenant, cancellationToken).ConfigureAwait(false);
                impersonation = new MeImpersonationDto(actorId, actorTenant, actor?.DisplayName() ?? string.Empty);
            }

            var image = info.ImageUrl is null ? null : new Uri(info.ImageUrl, UriKind.RelativeOrAbsolute);
            return TypedResults.Ok(new MeDto(
                info.Id,
                tenantId,
                info.Email,
                info.FirstName,
                info.LastName,
                info.DisplayName(),
                UserProfileService.ResolveImageUrl(image, requestContext.Origin),
                // While impersonating, the product admin keeps their own language.
                impersonation is null ? info.Locale : null,
                info.Roles,
                impersonation));
        })
        .WithName("GetMe")
        .WithSummary("Get the signed-in user")
        .WithDescription("Who the caller is in the token's tenant: name, e-mail, image, language, roles and, while impersonating, who is acting. The access token carries only ids. Requires authentication only.")
        .RequireAuthorization()
        .Produces<MeDto>(StatusCodes.Status200OK)
        .Produces(StatusCodes.Status401Unauthorized);
    }
}
