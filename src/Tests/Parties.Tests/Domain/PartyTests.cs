using Trislab.Modules.Parties.Contracts;
using Trislab.Modules.Parties.Domain;

namespace Parties.Tests.Domain;

public sealed class PartyTests
{
    private static Party Person(Guid? organizationId = null)
        => Party.Create(PartyKind.Person, " Ana ", " Ana@Example.test ", " +386 1 ", " SI 123-45 ", " Street 1 ", "1000", "Town", "si", "sl-SI", organizationId);

    [Fact]
    public void Create_Should_Trim_And_Normalise_The_Fields()
    {
        var party = Person();

        party.Id.ShouldNotBe(Guid.Empty);
        party.Name.ShouldBe("Ana");
        party.Email.ShouldBe("Ana@Example.test");
        party.EmailKey.ShouldBe("ANA@EXAMPLE.TEST");
        party.TaxNumberKey.ShouldBe("SI12345");
        party.CountryCode.ShouldBe("SI");
        party.MarketingStatus.ShouldBe(MarketingStatus.Unknown);
        party.DoNotContact.ShouldBeFalse();
    }

    [Fact]
    public void Create_Should_Need_A_Name()
    {
        Should.Throw<ArgumentException>(() => Party.Create(PartyKind.Person, " ", null, null, null, null, null, null, null, null, null));
    }

    [Fact]
    public void A_Legal_Person_Cannot_Belong_To_A_Legal_Person()
    {
        Should.Throw<ArgumentException>(() =>
            Party.Create(PartyKind.Organization, "Org", null, null, null, null, null, null, null, null, Guid.NewGuid()));
        var org = Party.Create(PartyKind.Organization, "Org", null, null, null, null, null, null, null, null, null);
        Should.Throw<ArgumentException>(() => org.Update("Org", null, null, null, null, null, null, null, null, Guid.NewGuid()));
    }

    [Fact]
    public void A_Person_Belongs_To_At_Most_One_Legal_Person_And_Can_Leave_It()
    {
        var orgId = Guid.NewGuid();
        var person = Person(orgId);
        person.OrganizationId.ShouldBe(orgId);

        person.LeaveOrganization();

        person.OrganizationId.ShouldBeNull();
        person.UpdatedAtUtc.ShouldNotBeNull();
    }

    [Fact]
    public void Update_Should_Refresh_The_Search_Keys()
    {
        var party = Person();

        party.Update("Ana B", "new@example.test", null, null, null, null, null, null, null, null);

        party.EmailKey.ShouldBe("NEW@EXAMPLE.TEST");
        party.TaxNumberKey.ShouldBeNull();
        party.UpdatedAtUtc.ShouldNotBeNull();
    }

    [Theory]
    [InlineData("SI 123-45", "SI12345")]
    [InlineData("  ", null)]
    [InlineData("---", null)]
    [InlineData(null, null)]
    public void Tax_Number_Key_Should_Ignore_Spaces_And_Dashes(string? input, string? expected)
        => Party.NormalizeTaxNumber(input).ShouldBe(expected);

    [Fact]
    public void Marketing_Status_Should_Record_Who_And_When_Only_When_It_Changes()
    {
        var party = Person();

        party.SetMarketing(" web form ", " consent given ", MarketingStatus.OptedIn, "user-1");
        var setOn = party.MarketingStatusSetOnUtc;

        party.Source.ShouldBe("web form");
        party.LegalBasisNote.ShouldBe("consent given");
        party.MarketingStatus.ShouldBe(MarketingStatus.OptedIn);
        party.MarketingStatusSetBy.ShouldBe("user-1");
        setOn.ShouldNotBeNull();

        party.SetMarketing("web form", "consent given", MarketingStatus.OptedIn, "user-2");

        party.MarketingStatusSetBy.ShouldBe("user-1");
        party.MarketingStatusSetOnUtc.ShouldBe(setOn);
    }

    [Fact]
    public void Do_Not_Contact_Should_Keep_A_Date_And_A_Reason_Until_It_Is_Cleared()
    {
        var party = Person();

        party.SetDoNotContact(true, " asked by phone ");

        party.DoNotContact.ShouldBeTrue();
        party.DoNotContactReason.ShouldBe("asked by phone");
        party.DoNotContactOnUtc.ShouldNotBeNull();

        party.SetDoNotContact(false, "ignored");

        party.DoNotContact.ShouldBeFalse();
        party.DoNotContactReason.ShouldBeNull();
        party.DoNotContactOnUtc.ShouldBeNull();
    }

    [Fact]
    public void Delete_Should_Be_Soft_And_Idempotent()
    {
        var party = Person();

        party.Delete("user");
        var deletedOn = party.DeletedOnUtc;
        party.Delete("other");

        party.IsDeleted.ShouldBeTrue();
        party.DeletedBy.ShouldBe("user");
        party.DeletedOnUtc.ShouldBe(deletedOn);
    }

    [Fact]
    public void LinkUser_Should_Set_And_Clear_The_User()
    {
        var party = Person();

        party.LinkUser(" u-1 ");
        party.UserId.ShouldBe("u-1");

        party.LinkUser(null);
        party.UserId.ShouldBeNull();
    }
}
