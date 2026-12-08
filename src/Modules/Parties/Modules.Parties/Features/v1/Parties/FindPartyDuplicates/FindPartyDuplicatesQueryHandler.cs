using Mediator;
using Trislab.Modules.Parties.Contracts.Dtos;
using Trislab.Modules.Parties.Contracts.v1.Parties;
using Trislab.Modules.Parties.Data;
using Trislab.Modules.Parties.Services;

namespace Trislab.Modules.Parties.Features.v1.Parties.FindPartyDuplicates;

public sealed class FindPartyDuplicatesQueryHandler(PartiesDbContext dbContext)
    : IQueryHandler<FindPartyDuplicatesQuery, IReadOnlyList<PartyDto>>
{
    public async ValueTask<IReadOnlyList<PartyDto>> Handle(FindPartyDuplicatesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var rows = await dbContext.FindDuplicatesAsync(query.Email, query.TaxNumber, query.ExcludePartyId, cancellationToken)
            .ConfigureAwait(false);
        return await dbContext.ToDtosAsync(rows.ToList(), cancellationToken).ConfigureAwait(false);
    }
}
