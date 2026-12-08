using Trislab.Modules.InvoiceDocuments.Si;
using Trislab.Modules.Parties.Data;

namespace Parties.Tests.Data;

public sealed class PartiesDemoDataTests
{
    [Fact]
    public void Every_Slovenian_Demo_Tax_Number_Passes_The_Slovenian_Rule_Pack_Check()
    {
        var slovenian = PartiesDemoData.CreateParties().Where(p => p.TaxNumber is not null && (p.CountryCode == "SI" || p.TaxNumber.StartsWith("SI", StringComparison.OrdinalIgnoreCase))).ToList();

        slovenian.ShouldNotBeEmpty();
        foreach (var party in slovenian)
        {
            SiTaxNumber.TryParse(party.TaxNumber, out _, out _).ShouldBeTrue($"{party.Name}: {party.TaxNumber}");
        }
    }
}
