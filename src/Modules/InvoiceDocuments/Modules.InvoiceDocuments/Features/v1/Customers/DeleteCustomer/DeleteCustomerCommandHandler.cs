using Mediator;
using Microsoft.EntityFrameworkCore;
using Trislab.Modules.InvoiceDocuments.Contracts.v1.Customers;
using Trislab.Modules.InvoiceDocuments.Data;
using Trislab.Modules.InvoiceDocuments.Services;

namespace Trislab.Modules.InvoiceDocuments.Features.v1.Customers.DeleteCustomer;

public sealed class DeleteCustomerCommandHandler(InvoiceDocumentsDbContext dbContext)
    : ICommandHandler<DeleteCustomerCommand, Guid>
{
    public async ValueTask<Guid> Handle(DeleteCustomerCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var profile = await dbContext.CustomerProfiles
            .FirstOrDefaultAsync(c => c.Id == command.PartyId, cancellationToken).ConfigureAwait(false)
            ?? throw DocumentErrors.CustomerNotFound(command.PartyId);

        // Only the profile goes; the party stays in Parties, and issued documents keep their own copy of its details.
        dbContext.CustomerProfiles.Remove(profile);
        await dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return command.PartyId;
    }
}
