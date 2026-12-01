using FluentValidation;
using Trislab.Modules.Identity.Contracts.v1.SignInPolicy;

namespace Trislab.Modules.Identity.Features.v1.SignInPolicy;

public sealed class SetSignInPolicyCommandValidator : AbstractValidator<SetSignInPolicyCommand>
{
    public SetSignInPolicyCommandValidator()
    {
        RuleFor(c => c.RequiredSsoProvider).MaximumLength(64);
    }
}
