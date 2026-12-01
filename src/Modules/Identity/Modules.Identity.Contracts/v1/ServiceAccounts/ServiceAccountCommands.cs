using Trislab.Modules.Identity.Contracts.DTOs;
using Mediator;

namespace Trislab.Modules.Identity.Contracts.v1.ServiceAccounts;

/// <summary>Creates a service account in the caller's tenant with these role names.</summary>
public sealed record CreateServiceAccountCommand(string Name, List<string>? Roles) : ICommand<ServiceAccountDto>;

/// <summary>The service accounts of the caller's tenant, with their keys (no secrets).</summary>
public sealed record GetServiceAccountsQuery : IQuery<List<ServiceAccountDto>>;

/// <summary>Deactivates a service account and revokes every key it has.</summary>
public sealed record DeleteServiceAccountCommand(string Id) : ICommand<Unit>;

/// <summary>Creates a key for a service account; it expires after that many days (1 to 365).</summary>
public sealed record CreateApiKeyCommand(string ServiceAccountId, string Name, int ExpiresInDays) : ICommand<CreatedApiKeyDto>;

/// <summary>Revokes a key at once: it is never exchanged again.</summary>
public sealed record RevokeApiKeyCommand(string ServiceAccountId, Guid KeyId) : ICommand<Unit>;

/// <summary>Exchanges an API key for a short access token in the key's tenant.</summary>
public sealed record ExchangeApiKeyCommand(string ApiKey) : ICommand<ApiKeyTokenResponse>;
