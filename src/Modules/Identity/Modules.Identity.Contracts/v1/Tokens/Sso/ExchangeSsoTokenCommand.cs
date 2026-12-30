using System.Text.Json.Serialization;
using Trislab.Modules.Identity.Contracts.DTOs;
using Mediator;

namespace Trislab.Modules.Identity.Contracts.v1.Tokens.Sso;

/// <summary>
/// Sign in with single sign-on (ADR-015 of tl-product-ideas): the front end's BFF ran the OpenID Connect code flow
/// with the identity provider and sends its ID token. The answer is the one of a password sign-in: tokens for a
/// tenant, or the list to choose from.
/// </summary>
/// <param name="Provider">The provider's name, as the API's <c>SsoOptions:Providers</c> configure it.</param>
/// <param name="IdToken">The provider's ID token, at most a few minutes old; it works once.</param>
/// <param name="TwoFactorCode">
/// The authenticator code, when the account has a second factor: SSO asks it like a password sign-in does
/// (<c>Identity.TwoFactorRequired</c>), and the same ID token comes back with it.
/// </param>
/// <param name="Tenant">From the <c>tenant</c> header, never the body.</param>
/// <param name="App">From the <c>X-Trislab-App</c> header, never the body.</param>
/// <param name="Invitation">
/// The token of an invitation this sign-in accepts: the provider's sign-in must be the invited account's (its subject
/// is linked to it, or the provider verified its address). The invitation's tenant then opens. Last, so the record only
/// gains a parameter.
/// </param>
public record ExchangeSsoTokenCommand(
    string Provider,
    string IdToken,
    string? TwoFactorCode = null,
    [property: JsonIgnore] string? Tenant = null,
    [property: JsonIgnore] string? App = null,
    string? Invitation = null)
    : ICommand<SignInResponse>;
