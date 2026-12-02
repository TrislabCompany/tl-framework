using FluentValidation;
using Trislab.Modules.Identity.Contracts.v1.Tokens.Sso;

namespace Trislab.Modules.Identity.Features.v1.Tokens.Sso;

public sealed class ExchangeSsoTokenCommandValidator : AbstractValidator<ExchangeSsoTokenCommand>
{
    public ExchangeSsoTokenCommandValidator()
    {
        RuleFor(c => c.Provider).NotEmpty().MaximumLength(64);

        // An ID token is a few kilobytes; anything far larger is not one.
        RuleFor(c => c.IdToken).NotEmpty().MaximumLength(16 * 1024);

        // An invitation token is 43 characters of base64url.
        RuleFor(c => c.Invitation).MaximumLength(256);
    }
}
