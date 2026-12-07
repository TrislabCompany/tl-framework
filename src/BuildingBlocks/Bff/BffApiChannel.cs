using System.Net;

namespace Trislab.Framework.Bff;

/// <summary>
/// The BFF's one connection to the API: the forwarder's invoker and the client of its own calls (refresh, revoke),
/// on one handler. Not from <c>IHttpClientFactory</c> on purpose: a host's default resilience handler would retry a
/// refresh, and the API takes a reused refresh token for theft; it would also cut long streams (SSE, WebSockets).
/// </summary>
public sealed class BffApiChannel : IDisposable
{
    private readonly HttpMessageHandler _handler;

    public BffApiChannel(HttpMessageHandler handler, Uri apiBaseAddress)
    {
        ArgumentNullException.ThrowIfNull(handler);
        ArgumentNullException.ThrowIfNull(apiBaseAddress);
        _handler = handler;
        Invoker = new HttpMessageInvoker(handler, disposeHandler: false);
        Client = new HttpClient(handler, disposeHandler: false) { BaseAddress = apiBaseAddress, Timeout = TimeSpan.FromSeconds(30) };
        // The BFF reads its own calls' answers (they hold tokens) and the handler never decompresses: ask for plain bytes.
        Client.DefaultRequestHeaders.AcceptEncoding.ParseAdd("identity");
        ApiBaseAddress = apiBaseAddress;
    }

    public Uri ApiBaseAddress { get; }

    /// <summary>The forwarder's invoker: no timeout, so streams live as long as the browser keeps them.</summary>
    public HttpMessageInvoker Invoker { get; }

    /// <summary>The client of the BFF's own short calls.</summary>
    public HttpClient Client { get; }

    /// <summary>The handler a forwarder wants: no cookies, redirects, decompression or proxy of its own.</summary>
    public static HttpMessageHandler DefaultHandler() => new SocketsHttpHandler
    {
        UseCookies = false,
        AllowAutoRedirect = false,
        AutomaticDecompression = DecompressionMethods.None,
        UseProxy = false,
        EnableMultipleHttp2Connections = true,
        ConnectTimeout = TimeSpan.FromSeconds(15),
    };

    public void Dispose()
    {
        Invoker.Dispose();
        Client.Dispose();
        _handler.Dispose();
    }
}
