namespace Trislab.Framework.Web.Realtime;

/// <summary>One user's online status, as <c>GET /api/v1/realtime/presence</c> answers it.</summary>
public sealed record UserPresence(string UserId, bool Online);
