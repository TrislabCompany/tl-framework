using Mediator;

namespace Trislab.Modules.Identity.Contracts.v1.Accounts;

/// <summary>
/// The product admin locks a global account (ADR-015 of tl-product-ideas): every session of it ends at once, its access
/// tokens lose their permissions, and it can't sign in or get a token in any tenant until it is unlocked. A password
/// reset doesn't end it, unlike the lockout after failed sign-ins. Audited in every tenant of the account.
/// </summary>
public sealed record LockAccountCommand(string UserId, string Reason) : ICommand<Unit>;

/// <summary>The product admin unlocks an account it locked; audited like the lock.</summary>
public sealed record UnlockAccountCommand(string UserId, string Reason) : ICommand<Unit>;
