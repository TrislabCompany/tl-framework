using Finbuckle.MultiTenant.Abstractions;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Trislab.Framework.Shared.Multitenancy;
using Trislab.Modules.Identity.Contracts.Services;
using Trislab.Modules.Parties.Contracts.v1.Parties;
using Trislab.Modules.Parties.Data;
using Trislab.Modules.Parties.Services;

namespace Trislab.Modules.Parties.Features.v1.Parties.SetPartyUser;

/// <summary>
/// Links a party to a user account of the current tenant. The user must be an active member of the tenant, and one
/// user is linked to at most one live party of the tenant (also enforced by a unique index).
/// </summary>
public sealed class SetPartyUserCommandHandler(
    PartiesDbContext dbContext,
    PartyChangeUnit changes,
    IIdentityService identity,
    ITenantAccessor tenantAccessor)
    : ICommandHandler<SetPartyUserCommand, Guid>
{
    public async ValueTask<Guid> Handle(SetPartyUserCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        try
        {
            await changes.SaveUpdatedAsync(async ct =>
            {
                var party = await dbContext.GetPartyAsync(command.PartyId, ct).ConfigureAwait(false);
                var userId = string.IsNullOrWhiteSpace(command.UserId) ? null : command.UserId.Trim();
                if (userId is not null)
                {
                    var tenantId = tenantAccessor.TenantInfo?.Id;
                    var member = tenantId is null
                        ? null
                        : await identity.GetDisplayNameAsync(userId, tenantId, ct).ConfigureAwait(false);
                    if (member is null)
                    {
                        throw PartyErrors.UserNotFound(userId);
                    }

                    var taken = await dbContext.Parties.AsNoTracking()
                        .AnyAsync(p => p.UserId == userId && p.Id != party.Id, ct).ConfigureAwait(false);
                    if (taken)
                    {
                        throw PartyErrors.UserAlreadyLinked();
                    }
                }

                party.LinkUser(userId);
                return party;
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException)
        {
            // Two requests linked the same user at once: the unique index let one through.
            throw PartyErrors.UserAlreadyLinked();
        }

        return command.PartyId;
    }
}
