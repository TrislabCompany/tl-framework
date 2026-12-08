using Trislab.Framework.Eventing.Abstractions;

namespace Trislab.Modules.Parties.Contracts.Events;

/// <summary>Raised when a party's data changed. A module that keeps a copy of it refreshes the copy.</summary>
public sealed record PartyUpdatedIntegrationEvent(
    Guid Id,
    DateTime OccurredOnUtc,
    string? TenantId,
    string CorrelationId,
    string Source,
    Guid PartyId,
    PartyKind Kind,
    string Name)
    : IIntegrationEvent;

/// <summary>Raised when a party was deleted. A module that has a profile for it removes the profile.</summary>
public sealed record PartyDeletedIntegrationEvent(
    Guid Id,
    DateTime OccurredOnUtc,
    string? TenantId,
    string CorrelationId,
    string Source,
    Guid PartyId)
    : IIntegrationEvent;
