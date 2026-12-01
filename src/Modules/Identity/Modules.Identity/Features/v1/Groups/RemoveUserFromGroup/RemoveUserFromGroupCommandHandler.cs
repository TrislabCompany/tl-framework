using Trislab.Framework.Core.Exceptions;
using Trislab.Modules.Identity.Contracts.Services;
using Trislab.Modules.Identity.Contracts.v1.Groups.RemoveUserFromGroup;
using Trislab.Modules.Identity.Data;
using Trislab.Modules.Identity.Localization;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Trislab.Modules.Auditing.Contracts;
using Trislab.Modules.Identity.Services;
using Trislab.Framework.Core.Context;

namespace Trislab.Modules.Identity.Features.v1.Groups.RemoveUserFromGroup;

public sealed class RemoveUserFromGroupCommandHandler : ICommandHandler<RemoveUserFromGroupCommand, Unit>
{
    private readonly IdentityDbContext _dbContext;
    private readonly IUserPermissionService _userPermissionService;
    private readonly ICurrentUser _currentUser;
    private readonly IdentityAuditor _auditor;

    public RemoveUserFromGroupCommandHandler(IdentityDbContext dbContext, IUserPermissionService userPermissionService, ICurrentUser currentUser, IdentityAuditor auditor)
    {
        _currentUser = currentUser;
        _auditor = auditor;
        _dbContext = dbContext;
        _userPermissionService = userPermissionService;
    }

    public async ValueTask<Unit> Handle(RemoveUserFromGroupCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var membership = await _dbContext.UserGroups
            .Include(ug => ug.Group)
            .FirstOrDefaultAsync(ug => ug.GroupId == command.GroupId && ug.UserId == command.UserId, cancellationToken);

        if (membership is null)
        {
            throw new NotFoundException($"User '{command.UserId}' is not a member of group '{command.GroupId}'.")
                .Localized<IdentityResources>("Identity.UserNotMemberOfGroup", command.UserId, command.GroupId);
        }

        // Default groups (e.g. seeded "All Users") require every tenant user to be a member, so
        // removing one breaks that invariant and leaves later registrants in a half-populated group.
        if (membership.Group is not null && membership.Group.IsDefault)
        {
            throw new ForbiddenException("Users cannot be removed from a default group.")
                .Localized<IdentityResources>("Identity.CannotRemoveFromDefaultGroup");
        }

        _dbContext.UserGroups.Remove(membership);
        await _dbContext.SaveChangesAsync(cancellationToken);
        await _auditor.WriteAsync(SecurityAction.GroupMemberRemoved, command.GroupId.ToString(), nameof(SecurityAction.GroupMemberRemoved),
            new Dictionary<string, object?> { ["userId"] = command.UserId, ["actorId"] = _currentUser.GetUserId().ToString() },
            ct: cancellationToken).ConfigureAwait(false);

        // Leaving a group may revoke roles the user only held through this group —
        // invalidate so the cached permission set is rebuilt on next request.
        await _userPermissionService.InvalidatePermissionCacheAsync(command.UserId, cancellationToken).ConfigureAwait(false);

        return Unit.Value;
    }
}