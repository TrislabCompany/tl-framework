using Mediator;
using Microsoft.EntityFrameworkCore;
using Trislab.Modules.InvoiceDocuments.Contracts.v1.Customers;
using Trislab.Modules.InvoiceDocuments.Data;
using Trislab.Modules.InvoiceDocuments.Services;

namespace Trislab.Modules.InvoiceDocuments.Features.v1.Customers.UpdateCustomer;

public sealed class UpdateCustomerCommandHandler(InvoiceDocumentsDbContext dbContext)
    : ICommandHandler<UpdateCustomerCommand, Guid>
{
    public async ValueTask<Guid> Handle(UpdateCustomerCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var profile = await dbContext.CustomerProfiles
            .FirstOrDefaultAsync(c => c.Id == command.PartyId, cancellationToken).ConfigureAwait(false)
            ?? throw DocumentErrors.CustomerNotFound(command.PartyId);
        profile.Update(command.Note);
        await dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return profile.PartyId;
    }
}
