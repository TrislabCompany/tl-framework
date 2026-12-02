using Mediator;

namespace Trislab.Modules.Identity.Contracts.v1.SsoLinks;

/// <summary>The current user's linked sign-ins: the single sign-on providers linked to their account.</summary>
public sealed record GetMySsoLinksQuery : IQuery<SsoLinksDto>;

/// <summary>
/// Links a provider to the current user's account, from the OpenID Connect code flow the front end's BFF ran while the
/// user was signed in. The provider must have verified the account's own e-mail address. Lifts the block a removal left.
/// </summary>
/// <param name="Provider">The provider's name, as the API's <c>SsoOptions:Providers</c> configure it.</param>
/// <param name="IdToken">The provider's ID token, at most a few minutes old; it works once.</param>
public sealed record LinkSsoCommand(string Provider, string IdToken) : ICommand;

/// <summary>
/// Removes a provider from the current user's account. Every session it signed in ends, and a sign-in with it no longer
/// links the account by its e-mail address until the user links it again while signed in.
/// </summary>
/// <param name="Provider">The provider's name.</param>
public sealed record RemoveSsoLinkCommand(string Provider) : ICommand<bool>;

/// <summary>The current user's linked sign-ins.</summary>
/// <param name="Links">The linked providers, in order.</param>
/// <param name="Providers">The single sign-on providers the product offers, in lower case.</param>
public sealed record SsoLinksDto(IReadOnlyList<SsoLinkDto> Links, IReadOnlyList<string> Providers);

/// <summary>One linked provider.</summary>
/// <param name="Provider">The provider's name, in lower case.</param>
/// <param name="RequiredByTenant">A tenant of the user requires it, so it can't be removed.</param>
public sealed record SsoLinkDto(string Provider, bool RequiredByTenant);
