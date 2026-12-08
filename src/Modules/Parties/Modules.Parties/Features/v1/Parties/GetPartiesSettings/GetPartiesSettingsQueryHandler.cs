using Mediator;
using Microsoft.Extensions.Options;
using Trislab.Modules.Parties.Contracts.Dtos;
using Trislab.Modules.Parties.Contracts.v1.Parties;

namespace Trislab.Modules.Parties.Features.v1.Parties.GetPartiesSettings;

public sealed class GetPartiesSettingsQueryHandler(IOptions<PartiesOptions> options)
    : IQueryHandler<GetPartiesSettingsQuery, PartiesSettingsDto>
{
    public ValueTask<PartiesSettingsDto> Handle(GetPartiesSettingsQuery query, CancellationToken cancellationToken)
    {
        var o = options.Value;
        return ValueTask.FromResult(new PartiesSettingsDto(o.MarketingFieldsEnabled, o.AllowPersons, o.AllowOrganizations));
    }
}
