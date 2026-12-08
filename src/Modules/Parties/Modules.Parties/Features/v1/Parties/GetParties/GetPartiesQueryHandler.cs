using Mediator;
using Microsoft.EntityFrameworkCore;
using Trislab.Framework.Persistence;
using Trislab.Framework.Shared.Persistence;
using Trislab.Modules.Parties.Contracts.Dtos;
using Trislab.Modules.Parties.Contracts.v1.Parties;
using Trislab.Modules.Parties.Data;
using Trislab.Modules.Parties.Services;

namespace Trislab.Modules.Parties.Features.v1.Parties.GetParties;

public sealed class GetPartiesQueryHandler(PartiesDbContext dbContext)
    : IQueryHandler<GetPartiesQuery, PagedResponse<PartyDto>>
{
    public async ValueTask<PagedResponse<PartyDto>> Handle(GetPartiesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var q = dbContext.Parties.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            q = q.Search(query.Search);
        }

        if (query.Kind is { } kind)
        {
            q = q.Where(p => p.Kind == kind);
        }

        if (query.OrganizationId is { } organizationId)
        {
            q = q.Where(p => p.OrganizationId == organizationId);
        }

        var total = await q.LongCountAsync(cancellationToken).ConfigureAwait(false);
        var rows = await q
            .OrderBy(p => p.Name).ThenBy(p => p.Id)
            .Skip(PaginationExtensions.GetOffset(query.PageNumber, query.PageSize))
            .Take(query.PageSize)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return new PagedResponse<PartyDto>
        {
            Items = (await dbContext.ToDtosAsync(rows, cancellationToken).ConfigureAwait(false)).ToList(),
            PageNumber = query.PageNumber,
            PageSize = query.PageSize,
            TotalCount = total,
            TotalPages = (int)Math.Ceiling(total / (double)query.PageSize),
        };
    }
}
