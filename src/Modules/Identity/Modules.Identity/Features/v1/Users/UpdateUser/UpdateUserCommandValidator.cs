using FluentValidation;
using Trislab.Framework.Core.Localization;
using Trislab.Framework.Storage;
using Trislab.Modules.Identity.Contracts.v1.Users.UpdateUser;
using Microsoft.Extensions.Localization;

namespace Trislab.Modules.Identity.Features.v1.Users.UpdateUser;

public sealed class UpdateUserCommandValidator : AbstractValidator<UpdateUserCommand>
{
    public UpdateUserCommandValidator(IStringLocalizer<SharedResources> localizer, ProductLanguages languages)
    {
        ArgumentNullException.ThrowIfNull(languages);

        RuleFor(x => x.Id)
            .NotEmpty()
            .WithMessage(_ => localizer["Validation.UserIdRequired"]);

        RuleFor(x => x.FirstName)
            .MaximumLength(50)
            .When(x => !string.IsNullOrWhiteSpace(x.FirstName));

        RuleFor(x => x.LastName)
            .MaximumLength(50)
            .When(x => !string.IsNullOrWhiteSpace(x.LastName));

        RuleFor(x => x.PhoneNumber)
            .MaximumLength(15)
            .When(x => !string.IsNullOrWhiteSpace(x.PhoneNumber));

        When(x => x.Image is not null, () =>
        {
            RuleFor(x => x.Image!)
                .SetValidator(new UserImageValidator(FileType.Image, localizer));
        });

        // Prevent deleting and uploading image at the same time
        RuleFor(x => x)
            .Must(x => !(x.DeleteCurrentImage && x.Image is not null))
            .WithMessage(_ => localizer["Validation.ImageUploadDeleteConflict"]);

        RuleFor(x => x.Locale)
            .Must(languages.Contains)
            .When(x => !string.IsNullOrWhiteSpace(x.Locale))
            .WithMessage(_ => localizer["Validation.UnsupportedLocale"]);
    }
}