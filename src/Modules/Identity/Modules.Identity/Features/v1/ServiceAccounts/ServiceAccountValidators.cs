using FluentValidation;
using Trislab.Modules.Identity.Contracts.v1.ServiceAccounts;
using Trislab.Modules.Identity.Domain;

namespace Trislab.Modules.Identity.Features.v1.ServiceAccounts;

public sealed class CreateServiceAccountCommandValidator : AbstractValidator<CreateServiceAccountCommand>
{
    public CreateServiceAccountCommandValidator()
    {
        RuleFor(c => c.Name).NotEmpty().MaximumLength(100);
        RuleForEach(c => c.Roles).NotEmpty().MaximumLength(256);
    }
}

public sealed class DeleteServiceAccountCommandValidator : AbstractValidator<DeleteServiceAccountCommand>
{
    public DeleteServiceAccountCommandValidator()
    {
        RuleFor(c => c.Id).NotEmpty().MaximumLength(450);
    }
}

public sealed class CreateApiKeyCommandValidator : AbstractValidator<CreateApiKeyCommand>
{
    public CreateApiKeyCommandValidator()
    {
        RuleFor(c => c.ServiceAccountId).NotEmpty().MaximumLength(450);
        RuleFor(c => c.Name).NotEmpty().MaximumLength(100);
        // Every key expires: a forgotten key stops working on its own.
        RuleFor(c => c.ExpiresInDays).InclusiveBetween(1, ApiKey.MaxLifetimeDays);
    }
}

public sealed class RevokeApiKeyCommandValidator : AbstractValidator<RevokeApiKeyCommand>
{
    public RevokeApiKeyCommandValidator()
    {
        RuleFor(c => c.ServiceAccountId).NotEmpty().MaximumLength(450);
        RuleFor(c => c.KeyId).NotEmpty();
    }
}

public sealed class ExchangeApiKeyCommandValidator : AbstractValidator<ExchangeApiKeyCommand>
{
    public ExchangeApiKeyCommandValidator()
    {
        RuleFor(c => c.ApiKey).NotEmpty().MaximumLength(200);
    }
}
