using Trislab.Modules.InvoiceDocuments.Domain;
using Trislab.Modules.Parties.Contracts;
using Trislab.Modules.Parties.Contracts.Dtos;

namespace InvoiceDocuments.Tests.Domain;

public sealed class CustomerItemSeriesTests
{
    [Fact]
    public void Profile_Should_Be_Keyed_By_The_PartyId_And_Trim_The_Note()
    {
        var partyId = Guid.NewGuid();
        var profile = CustomerProfile.Create(partyId, "  pays late  ");

        profile.PartyId.ShouldBe(partyId);
        profile.Id.ShouldBe(partyId);
        profile.Note.ShouldBe("pays late");
        CustomerProfile.Create(partyId, " ").Note.ShouldBeNull();
    }

    [Fact]
    public void Profile_Should_Need_A_PartyId()
    {
        Should.Throw<ArgumentException>(() => CustomerProfile.Create(Guid.Empty, null));
    }

    [Fact]
    public void Profile_Update_Should_Change_The_Note_And_Stamp_The_Update()
    {
        var profile = CustomerProfile.Create(Guid.NewGuid(), "a");

        profile.Update("b");

        profile.Note.ShouldBe("b");
        profile.UpdatedAtUtc.ShouldNotBeNull();
    }

    [Fact]
    public void DocumentParty_Should_Be_Copied_From_The_Party_And_Need_An_Address()
    {
        var party = new PartyDto(Guid.NewGuid(), PartyKind.Organization, "Buyer", "a@b.test", null, "123", "Street 1", "1000",
            "Town", "SI", null, null, null, null, null, MarketingStatus.Unknown, null, null, false, null, null, null,
            DateTime.UtcNow, null);

        var copy = CustomerProfile.ToDocumentParty(party);

        copy.ShouldBe(new DocumentParty("Buyer", "Street 1", "1000", "Town", "SI", "123"));
        CustomerProfile.HasInvoiceDetails(party).ShouldBeTrue();
        CustomerProfile.HasInvoiceDetails(party with { City = null }).ShouldBeFalse();
        CustomerProfile.HasInvoiceDetails(party with { CountryCode = " " }).ShouldBeFalse();
    }

    [Fact]
    public void Item_Should_Refuse_A_Negative_Price_Or_A_Missing_Tax_Code()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => Item.Create("Work", null, "h", -1m, "S"));
        Should.Throw<ArgumentException>(() => Item.Create("Work", null, "h", 1m, " "));
        Item.Create("Work", null, "h", 1m, "S").TaxCode.ShouldBe("S");
    }

    [Fact]
    public void IssuerProfile_Should_Normalise_The_Iban_And_Currency()
    {
        var profile = IssuerProfile.Create("Seller", "S", "1", "T", "si", "123", "si56 1234 5678", null, "eur", 14);

        profile.Iban.ShouldBe("SI561234 5678".Replace(" ", string.Empty, StringComparison.Ordinal));
        profile.DefaultCurrency.ShouldBe("EUR");
        profile.CountryCode.ShouldBe("SI");
    }

    [Fact]
    public void NumberingSeries_Should_Count_Up_From_One_Without_Gaps()
    {
        var series = NumberingSeries.Start("invoice-2026");

        series.Next().ShouldBe(1);
        series.Next().ShouldBe(2);
        series.Next().ShouldBe(3);
        series.LastNumber.ShouldBe(3);
    }
}
