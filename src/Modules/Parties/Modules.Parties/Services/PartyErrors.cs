using System.Net;
using Trislab.Framework.Core.Exceptions;
using Trislab.Modules.Parties.Localization;

namespace Trislab.Modules.Parties.Services;

/// <summary>The errors of the module, one factory per case so each resource key is a literal the localization tests can check.</summary>
internal static class PartyErrors
{
    public static NotFoundException PartyNotFound(Guid id)
        => (NotFoundException)new NotFoundException($"Party {id} not found.")
            .Localized<PartiesResources>("Parties.PartyNotFound", id);

    public static NotFoundException OrganizationNotFound(Guid id)
        => (NotFoundException)new NotFoundException($"Legal person {id} not found.")
            .Localized<PartiesResources>("Parties.OrganizationNotFound", id);

    public static CustomException OrganizationCannotHaveOrganization()
        => new CustomException("A legal person cannot belong to another legal person.", (IEnumerable<string>?)null, HttpStatusCode.UnprocessableEntity)
            .Localized<PartiesResources>("Parties.OrganizationCannotHaveOrganization");

    public static CustomException KindNotAllowed()
        => new CustomException("This product does not use this kind of party.", (IEnumerable<string>?)null, HttpStatusCode.UnprocessableEntity)
            .Localized<PartiesResources>("Parties.KindNotAllowed");

    /// <summary>409; <paramref name="existingIds"/> are the parties the user can open instead.</summary>
    public static CustomException DuplicateParty(IReadOnlyList<Guid> existingIds)
    {
        var ids = string.Join(", ", existingIds);
        return new CustomException($"A party with this e-mail or tax number already exists: {ids}.",
                existingIds.Select(i => i.ToString()).ToList(), HttpStatusCode.Conflict)
            .Localized<PartiesResources>("Parties.DuplicateParty", ids);
    }

    public static CustomException UserNotFound(string userId)
        => new CustomException($"User {userId} is not a member of this tenant.", (IEnumerable<string>?)null, HttpStatusCode.UnprocessableEntity)
            .Localized<PartiesResources>("Parties.UserNotFound", userId);

    public static CustomException UserAlreadyLinked()
        => new CustomException("This user is already linked to another party.", (IEnumerable<string>?)null, HttpStatusCode.Conflict)
            .Localized<PartiesResources>("Parties.UserAlreadyLinked");

    public static CustomException MarketingFieldsDisabled()
        => new CustomException("Marketing fields are not switched on for this product.", (IEnumerable<string>?)null, HttpStatusCode.UnprocessableEntity)
            .Localized<PartiesResources>("Parties.MarketingFieldsDisabled");
}
