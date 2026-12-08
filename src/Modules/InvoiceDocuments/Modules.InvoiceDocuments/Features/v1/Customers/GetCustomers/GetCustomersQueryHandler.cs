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
    /// <summary>The most parties a search names; a search that matches more is narrowed by the user.</summary>
    private const int SearchLimit = 1000;

    public async ValueTask<PagedResponse<CustomerDto>> Handle(GetCustomersQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var profiles = dbContext.CustomerProfiles.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var matches = await parties.SearchIdsAsync(query.Search, SearchLimit, cancellationToken).ConfigureAwait(false);
            profiles = profiles.Where(c => matches.Contains(c.Id));
        }

        // The data of a customer is the party's, so the list is ordered by the party's name here, after the
        // read: a tenant's customers are counted in hundreds or a few thousand, not millions.
        var notes = await profiles.ToDictionaryAsync(c => c.Id, c => c.Note, cancellationToken).ConfigureAwait(false);
        var found = await parties.GetManyAsync(notes.Keys.ToList(), cancellationToken).ConfigureAwait(false);
        var ordered = found.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(p => p.Id).ToList();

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
}
