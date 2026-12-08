using Trislab.Modules.InvoiceDocuments.Si;
using Trislab.Modules.Parties.Data;

namespace Parties.Tests.Data;

public sealed class PartiesDemoDataTests
{
    [Fact]
    public void Every_Slovenian_Demo_Tax_Number_Passes_The_Slovenian_Rule_Pack_Check()
    {
        var slovenian = PartiesDemoData.CreateParties().Where(p => p.CountryCode == "SI" && p.TaxNumber is not null).ToList();

        slovenian.ShouldNotBeEmpty();
        foreach (var party in slovenian)
        {
            SiTaxNumber.TryParse(party.TaxNumber, out _, out _).ShouldBeTrue($"{party.Name}: {party.TaxNumber}");
        }
    }
}
