using Mediator;
using Microsoft.EntityFrameworkCore;
using Trislab.Modules.Parties.Contracts.Dtos;
using Trislab.Modules.Parties.Contracts.v1.Parties;
using Trislab.Modules.Parties.Data;
using Trislab.Modules.Parties.Services;

namespace Trislab.Modules.Parties.Features.v1.Parties.GetParty;

public sealed class GetPartyQueryHandler(PartiesDbContext dbContext) : IQueryHandler<GetPartyQuery, PartyDto>
{
    public async ValueTask<PartyDto> Handle(GetPartyQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var party = await dbContext.Parties.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == query.PartyId, cancellationToken).ConfigureAwait(false)
            ?? throw PartyErrors.PartyNotFound(query.PartyId);
        return (await dbContext.ToDtosAsync([party], cancellationToken).ConfigureAwait(false))[0];
    }
}
