using Mediator;

namespace Trislab.Modules.Identity.Contracts.v1.SignInPolicy;

/// <summary>The current tenant's sign-in policy, and the single sign-on providers it can require.</summary>
public sealed record GetSignInPolicyQuery : IQuery<SignInPolicyDto>;

/// <summary>
/// Requires a single sign-on provider for the current tenant, or allows password sign-in again with null. Only a
/// session signed in by that provider can require it, so the administrator who sets it can still sign in. Every other
/// session of the tenant ends at its next refresh.
/// </summary>
/// <param name="RequiredSsoProvider">A provider's name, as <see cref="SignInPolicyDto.Providers"/> lists them, or null.</param>
public sealed record SetSignInPolicyCommand(string? RequiredSsoProvider) : ICommand<SignInPolicyDto>;

/// <summary>A tenant's sign-in policy.</summary>
/// <param name="RequiredSsoProvider">The provider every member signs in with, or null when a password works too.</param>
/// <param name="Providers">The single sign-on providers the product offers, in lower case.</param>
public sealed record SignInPolicyDto(string? RequiredSsoProvider, IReadOnlyList<string> Providers);
