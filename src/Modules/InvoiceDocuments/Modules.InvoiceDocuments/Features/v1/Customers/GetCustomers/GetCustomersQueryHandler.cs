using Mediator;
using Microsoft.EntityFrameworkCore;
using Trislab.Framework.Shared.Persistence;
using Trislab.Modules.InvoiceDocuments.Contracts.Dtos;
using Trislab.Modules.InvoiceDocuments.Contracts.v1.Customers;
using Trislab.Modules.InvoiceDocuments.Data;
using Trislab.Modules.InvoiceDocuments.Services;
using Trislab.Modules.Parties.Contracts;

namespace Trislab.Modules.InvoiceDocuments.Features.v1.Customers.GetCustomers;

public sealed class GetCustomersQueryHandler(InvoiceDocumentsDbContext dbContext, IPartyReader parties)
    : IQueryHandler<GetCustomersQuery, PagedResponse<CustomerDto>>
{
    public async ValueTask<PagedResponse<CustomerDto>> Handle(GetCustomersQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        // The data of a customer is the party's, so the search and the order are applied after the read, on the
        // party data of every customer: a tenant's customers are counted in hundreds or a few thousand, and
        // nothing is cut off, so no customer becomes unfindable.
        var notes = await dbContext.CustomerProfiles.AsNoTracking()
            .ToDictionaryAsync(c => c.Id, c => c.Note, cancellationToken).ConfigureAwait(false);
        var found = await parties.GetManyAsync(notes.Keys.ToList(), cancellationToken).ConfigureAwait(false);
        var search = query.Search?.Trim();
        var matching = string.IsNullOrEmpty(search)
            ? found
            : found.Where(p => Contains(p.Name, search) || Contains(p.Email, search) || Contains(p.OrganizationName, search)).ToList();
        var ordered = matching.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(p => p.Id).ToList();

        var page = ordered
            .Skip((query.PageNumber - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(p => DocumentMappings.ToCustomerDto(p, notes[p.Id]))
            .ToList();
        var total = ordered.Count;

        return new PagedResponse<CustomerDto>
        {
            Items = page,
            PageNumber = query.PageNumber,
            PageSize = query.PageSize,
            TotalCount = total,
            TotalPages = (int)Math.Ceiling(total / (double)query.PageSize),
        };
    }

    private static bool Contains(string? value, string search)
        => value is not null && value.Contains(search, StringComparison.CurrentCultureIgnoreCase);
}
