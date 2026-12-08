using System.ComponentModel.DataAnnotations;
using Trislab.Modules.Parties;
using Trislab.Modules.Parties.Contracts;
using Trislab.Modules.Parties.Contracts.v1.Parties;
using Trislab.Modules.Parties.Features.v1.Parties.CreateParty;
using Trislab.Modules.Parties.Features.v1.Parties.GetParties;
using Trislab.Modules.Parties.Features.v1.Parties.UpdateParty;

namespace Parties.Tests.Validators;

public sealed class PartiesValidatorsTests
{
    private static CreatePartyCommand Good() => new(
        PartyKind.Person, "Ana", "ana@example.test", "+386", "SI123", "Street", "1000", "Town", "SI", "sl-SI", null);

    [Fact]
    public void Create_Should_Accept_A_Complete_Party_And_A_Party_With_Only_A_Name()
    {
        var validator = new CreatePartyCommandValidator();

        validator.Validate(Good()).IsValid.ShouldBeTrue();
        validator.Validate(new CreatePartyCommand(PartyKind.Organization, "Org", null, null, null, null, null, null, null, null, null))
            .IsValid.ShouldBeTrue();
    }

    [Fact]
    public void Create_Should_Refuse_A_Missing_Name_A_Bad_Email_Or_A_Bad_Country()
    {
        var validator = new CreatePartyCommandValidator();

        validator.Validate(Good() with { Name = "" }).IsValid.ShouldBeFalse();
        validator.Validate(Good() with { Email = "not-an-email" }).IsValid.ShouldBeFalse();
        validator.Validate(Good() with { CountryCode = "SVN" }).IsValid.ShouldBeFalse();
        validator.Validate(Good() with { Kind = (PartyKind)9 }).IsValid.ShouldBeFalse();
        validator.Validate(Good() with { Name = new string('x', 201) }).IsValid.ShouldBeFalse();
    }

    [Fact]
    public void Update_Should_Need_A_PartyId()
    {
        var validator = new UpdatePartyCommandValidator();
        var good = new UpdatePartyCommand(Guid.NewGuid(), "Ana", null, null, null, null, null, null, null, null, null);

        validator.Validate(good).IsValid.ShouldBeTrue();
        validator.Validate(good with { PartyId = Guid.Empty }).IsValid.ShouldBeFalse();
    }

    [Fact]
    public void List_Should_Limit_The_Page_Size_And_The_Search()
    {
        var validator = new GetPartiesQueryValidator();

        validator.Validate(new GetPartiesQuery()).IsValid.ShouldBeTrue();
        validator.Validate(new GetPartiesQuery(PageSize: 101)).IsValid.ShouldBeFalse();
        validator.Validate(new GetPartiesQuery(PageNumber: 0)).IsValid.ShouldBeFalse();
        validator.Validate(new GetPartiesQuery(Search: new string('x', 101))).IsValid.ShouldBeFalse();
    }

    [Fact]
    public void Options_Should_Allow_At_Least_One_Kind_Of_Party()
    {
        var results = new List<ValidationResult>();
        var ok = new PartiesOptions();
        var none = new PartiesOptions { AllowPersons = false, AllowOrganizations = false };

        Validator.TryValidateObject(ok, new ValidationContext(ok), results, true).ShouldBeTrue();
        Validator.TryValidateObject(none, new ValidationContext(none), results, true).ShouldBeFalse();
    }
}
