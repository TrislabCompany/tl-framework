using Trislab.Framework.Core.Context;
using Trislab.Framework.Core.Exceptions;
using Trislab.Modules.Identity.Contracts.Services;
using Trislab.Modules.Identity.Contracts.v1.Groups.DeleteGroup;
using Trislab.Modules.Identity.Data;
using Trislab.Modules.Identity.Localization;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Trislab.Modules.Auditing.Contracts;
using Trislab.Modules.Identity.Services;

namespace Trislab.Modules.Identity.Features.v1.Groups.DeleteGroup;

public sealed class DeleteGroupCommandHandler : ICommandHandler<DeleteGroupCommand, Unit>
{
    private readonly IdentityDbContext _dbContext;
    private readonly ICurrentUser _currentUser;
    private readonly IUserPermissionService _userPermissionService;
    private readonly IdentityAuditor _auditor;

    public DeleteGroupCommandHandler(IdentityDbContext dbContext, ICurrentUser currentUser, IUserPermissionService userPermissionService, IdentityAuditor auditor)
    {
        _auditor = auditor;
        _dbContext = dbContext;
        _currentUser = currentUser;
        _userPermissionService = userPermissionService;
    }

    public async ValueTask<Unit> Handle(DeleteGroupCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var group = await _dbContext.Groups
            .FirstOrDefaultAsync(g => g.Id == command.Id, cancellationToken)
            ?? throw new NotFoundException($"Group with ID '{command.Id}' not found.")
                .Localized<IdentityResources>("Identity.GroupNotFound", command.Id);

        if (group.IsSystemGroup)
        {
            throw new ForbiddenException("System groups cannot be deleted.")
                .Localized<IdentityResources>("Identity.SystemGroupsCannotBeDeleted");
        }

        // Snapshot members before delete; soft-delete flips IsDeleted but membership rows
        // persist, so capture first for clarity.
        var memberIds = await _dbContext.UserGroups
            .Where(ug => ug.GroupId == command.Id)
            .Select(ug => ug.UserId)
            .ToListAsync(cancellationToken);

        // Soft delete via domain method
        group.Delete(_currentUser.GetUserId().ToString());

        await _dbContext.SaveChangesAsync(cancellationToken);
        await _auditor.WriteAsync(SecurityAction.GroupDeleted, group.Id.ToString(), nameof(SecurityAction.GroupDeleted),
            new Dictionary<string, object?> { ["groupName"] = group.Name, ["memberCount"] = memberIds.Count, ["actorId"] = _currentUser.GetUserId().ToString() },
            ct: cancellationToken).ConfigureAwait(false);

        // A deleted group can no longer contribute its roles to members' effective
        // permission sets — flush each member's cached entry.
        foreach (var userId in memberIds)
        {
            await _userPermissionService.InvalidatePermissionCacheAsync(userId, cancellationToken).ConfigureAwait(false);
        }

        return Unit.Value;
    }
}