using Mediator;
using Trislab.Framework.Shared.Persistence;
using Trislab.Modules.InvoiceDocuments.Contracts.Dtos;

namespace Trislab.Modules.InvoiceDocuments.Contracts.v1.Customers;

/// <summary>
/// Makes a party of the Parties module a customer: creates its invoice profile. The name, address, tax number
/// and e-mail stay on the party; create the party first (<c>POST /api/v1/parties</c>). The party needs an
/// address, a postal code, a city and a country to be invoiced. Returns the <c>PartyId</c>.
/// </summary>
public sealed record CreateCustomerCommand(Guid PartyId, string? Note) : ICommand<Guid>;

public sealed record UpdateCustomerCommand(Guid PartyId, string? Note) : ICommand<Guid>;

/// <summary>
/// Removes the invoice profile of a party. The party stays in Parties; documents already issued to it keep their
/// own copy of its details.
/// </summary>
public sealed record DeleteCustomerCommand(Guid PartyId) : ICommand<Guid>;

public sealed record GetCustomersQuery(
    string? Search = null,
    int PageNumber = 1,
    int PageSize = 20) : IQuery<PagedResponse<CustomerDto>>;
