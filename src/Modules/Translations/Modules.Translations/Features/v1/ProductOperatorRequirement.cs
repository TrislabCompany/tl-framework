using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Trislab.Framework.Core.Exceptions;
using Trislab.Framework.Shared.Multitenancy;

namespace Trislab.Modules.Translations.Features.v1;

/// <summary>
/// The overrides change the texts of the whole product. In a multi-tenant product only the root tenant
/// may see or change them, so a tenant's Admin, who holds the module's permissions like every Admin
/// permission, gets 403. In a single-tenant product the one tenant's Admin manages them.
/// The permissions are not <c>IsRoot</c>: root-only permissions are granted only in the root tenant,
/// which a single-tenant product doesn't have, so the Admin there could never hold them.
/// </summary>
internal static class ProductOperatorRequirement
{
    internal static RouteHandlerBuilder RequireProductOperator(this RouteHandlerBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        return builder.AddEndpointFilter(async (context, next) =>
        {
            var services = context.HttpContext.RequestServices;
            var mode = services.GetRequiredService<IOptions<TenancyOptions>>().Value.Mode;
            var tenant = services.GetRequiredService<ITenantAccessor>().TenantInfo?.Id;
            if (mode == TenancyMode.Multitenant && !string.Equals(tenant, MultitenancyConstants.Root.Id, StringComparison.Ordinal))
            {
                throw new ForbiddenException();
            }

            return await next(context).ConfigureAwait(false);
        });
    }
}
