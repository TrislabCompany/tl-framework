namespace Trislab.Framework.Web.Frontend;

/// <summary>
/// Registered when a host turns <c>TrislabPlatformOptions.EnableFrontendOrigins</c> off (a migrator or worker that
/// registers the modules but sends no links). It lets the container build, and fails with a clear message only when
/// something actually tries to build a link.
/// </summary>
internal sealed class DisabledFrontendOriginResolver : IFrontendOriginResolver
{
    private const string Message =
        "A front-end link was requested, but this host turned off EnableFrontendOrigins and has no FrontendOptions. "
        + "A host that sends links leaves EnableFrontendOrigins on and sets FrontendOptions:DefaultOrigin.";

    public string ResolveForCurrentRequest() => throw new InvalidOperationException(Message);

    public string ResolveDefault() => throw new InvalidOperationException(Message);
}
