using FluentValidation;
using Trislab.Framework.Core.Localization;
using Trislab.Modules.Identity.Contracts.v1.Users.AssignUserRoles;
using Microsoft.Extensions.Localization;

namespace Trislab.Modules.Identity.Features.v1.Users.AssignUserRoles;

public sealed class AssignUserRolesCommandValidator : AbstractValidator<AssignUserRolesCommand>
{
    public AssignUserRolesCommandValidator(IStringLocalizer<SharedResources> localizer)
    {
        RuleFor(x => x.UserId)
            .NotEmpty().WithMessage(_ => localizer["Validation.UserIdRequired"]);

        RuleFor(x => x.UserRoles)
            .NotNull().WithMessage(_ => localizer["Validation.UserRolesRequired"]);

        // The assignment goes by name (UserRoleService): a role without one is a bad request, not a failed lookup.
        RuleForEach(x => x.UserRoles)
            .NotNull().WithMessage(_ => localizer["Validation.RoleNameRequired"])
            .ChildRules(role => role.RuleFor(r => r.RoleName)
                .NotEmpty().WithMessage(_ => localizer["Validation.RoleNameRequired"]));
    }
}