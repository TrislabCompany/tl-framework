namespace Trislab.Framework.Web.Sse;

/// <summary>The answer of <c>POST /api/v1/sse/token</c>: the short-lived token that opens <c>GET /api/v1/sse/stream?token=</c>.</summary>
public sealed record SseTokenResponse(Guid Token);
