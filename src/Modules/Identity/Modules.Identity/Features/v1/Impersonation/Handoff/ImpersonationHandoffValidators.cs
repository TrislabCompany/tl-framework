using FluentValidation;
using Trislab.Modules.Identity.Contracts.v1.Impersonation.Handoff;

namespace Trislab.Modules.Identity.Features.v1.Impersonation.Handoff;

/// <summary>The app is checked by the handler, which answers 400 for an unknown one.</summary>
public sealed class IssueImpersonationHandoffCommandValidator : AbstractValidator<IssueImpersonationHandoffCommand>
{
    public IssueImpersonationHandoffCommandValidator()
    {
        RuleFor(c => c.App).MaximumLength(32);
    }
}

/// <summary>
/// Only a size limit: a code that is wrong in any other way is the same 401 as any refusal, so nothing tells a
/// malformed code from a used one.
/// </summary>
public sealed class RedeemImpersonationHandoffCommandValidator : AbstractValidator<RedeemImpersonationHandoffCommand>
{
    public RedeemImpersonationHandoffCommandValidator()
    {
        RuleFor(c => c.Code).MaximumLength(256);
    }
}
