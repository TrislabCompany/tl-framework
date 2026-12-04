using Mediator;

namespace Trislab.Modules.Identity.Contracts.v1.Impersonation.Handoff;

/// <summary>
/// Asks for a one-time code that hands the caller's running impersonation to another app (the admin console to the
/// dashboard). Only an impersonation token can ask. The code is not a token: it buys one, once, from that app's BFF.
/// </summary>
/// <param name="App">The app the code is for (<c>admin</c> or <c>dashboard</c>); the app that redeems it must be this one.</param>
public sealed record IssueImpersonationHandoffCommand(string App) : ICommand<ImpersonationHandoffResponse>;

/// <summary>The code, shown once, and when it stops working.</summary>
public sealed record ImpersonationHandoffResponse(string Code, DateTime ExpiresAt);

/// <summary>
/// Exchanges a handoff code for the impersonation's access token, once, within seconds, for the app the code names.
/// </summary>
/// <param name="Code">The code the other app's BFF was given.</param>
/// <param name="App">From the <c>X-Trislab-App</c> header, never the body.</param>
public sealed record RedeemImpersonationHandoffCommand(string Code, string? App = null) : ICommand<ImpersonationResponse>;
