using Mediator;
using Microsoft.EntityFrameworkCore;
using Trislab.Modules.InvoiceDocuments.Contracts.v1.Customers;
using Trislab.Modules.InvoiceDocuments.Data;
using Trislab.Modules.InvoiceDocuments.Domain;
using Trislab.Modules.InvoiceDocuments.Services;
using Trislab.Modules.Parties.Contracts;

namespace Trislab.Modules.InvoiceDocuments.Features.v1.Customers.CreateCustomer;

public sealed class CreateCustomerCommandHandler(InvoiceDocumentsDbContext dbContext, IPartyReader parties)
    : ICommandHandler<CreateCustomerCommand, Guid>
{
    public async ValueTask<Guid> Handle(CreateCustomerCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        // The party must exist in this tenant (the reader filters by tenant) and carry what a document needs.
        var party = await parties.GetAsync(command.PartyId, cancellationToken).ConfigureAwait(false)
            ?? throw DocumentErrors.CustomerNotFound(command.PartyId);
        if (!CustomerProfile.HasInvoiceDetails(party))
        {
            throw DocumentErrors.CustomerPartyIncomplete();
        }

        if (await dbContext.CustomerProfiles.AnyAsync(c => c.Id == command.PartyId, cancellationToken).ConfigureAwait(false))
        {
            throw DocumentErrors.CustomerExists();
        }

        var profile = CustomerProfile.Create(command.PartyId, command.Note);
        dbContext.CustomerProfiles.Add(profile);
        await dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return profile.PartyId;
    }
}
