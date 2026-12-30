using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Json;
using Integration.Tests.Infrastructure;
using Integration.Tests.Infrastructure.Extensions;
using Microsoft.AspNetCore.SignalR.Client;
using Trislab.Modules.Identity.Contracts.DTOs;

namespace Integration.Tests.Tests.Authentication;

/// <summary>
/// The access token carries only ids (ADR-015 of tl-product-ideas): no e-mail, name, language or role. A front end
/// reads who the user is from <c>GET /identity/me</c>, which follows a role change at once and is announced by the
/// realtime event <c>UserInfoChanged</c>.
/// </summary>
[Collection(TrislabCollectionDefinition.Name)]
public sealed class SlimTokenTests
{
    /// <summary>The largest access token, impersonation included. A claim added to every token has to fit.</summary>
    public const int MaxTokenLength = 1024;

    // The claims a token may have: its id, the user, the tenant, the security stamp, the session, the issuer, the
    // audience, the expiry and, while impersonating, the actor.
    private static readonly HashSet<string> AllowedClaims =
        ["jti", "sub", "tenant", "sst", "sess", "iss", "aud", "exp", "nbf", "iat", "act_sub", "act_tenant"];

    private const string HubPath = "/api/v1/realtime/hub";

    private readonly TrislabWebApplicationFactory _factory;
    private readonly AuthHelper _auth;

    public SlimTokenTests(TrislabWebApplicationFactory factory)
    {
        _factory = factory;
        _auth = new AuthHelper(factory);
    }

    [Fact]
    public async Task Token_Should_CarryOnlyIds()
    {
        var token = await _auth.GetRootAdminTokenAsync();

        AssertSlim(token.AccessToken);
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token.AccessToken);
        jwt.Claims.Select(c => c.Type).ShouldBeSubsetOf(["jti", "sub", "tenant", "sst", "sess", "iss", "aud", "exp", "nbf", "iat"]);
        foreach (var required in new[] { "jti", "sub", "tenant", "sst", "sess" })
        {
            jwt.Claims.ShouldContain(c => c.Type == required, required);
        }
    }

    [Fact]
    public async Task Me_Should_SayWhoTheUserIs()
    {
        using var client = await _auth.CreateRootAdminClientAsync();

        var me = await client.GetFromJsonAsync<MeDto>($"{TestConstants.IdentityBasePath}/me");

        me.ShouldNotBeNull();
        me.Email.ShouldBe(_factory.AdminEmail, StringCompareShould.IgnoreCase);
        me.TenantId.ShouldBe(_factory.TenantId);
        me.DisplayName.ShouldNotBeNullOrWhiteSpace();
        me.Roles.ShouldNotBeEmpty();
        me.Impersonation.ShouldBeNull();
    }

    [Fact]
    public async Task Me_Should_FollowARoleChange_AndTellTheOpenPages()
    {
        using var admin = await _auth.CreateRootAdminClientAsync();
        var user = await TestUsers.InviteAndAcceptAsync(_factory, admin, "slimtoken", "Slim", "Token");
        var roleName = $"SlimRole-{Guid.NewGuid().ToString("N")[..8]}";
        using var role = await admin.PostAsJsonAsync($"{TestConstants.IdentityBasePath}/roles",
            new { id = string.Empty, name = roleName, description = "ADR-015" });
        role.IsSuccessStatusCode.ShouldBeTrue(await role.Content.ReadAsStringAsync());

        var token = await _auth.GetTokenAsync(user.Email, user.Password, _factory.TenantId);
        AssertSlim(token.AccessToken);
        using var client = await _auth.CreateAuthenticatedClientAsync(user.Email, user.Password, _factory.TenantId);
        var before = await client.GetFromJsonAsync<MeDto>($"{TestConstants.IdentityBasePath}/me");
        before!.DisplayName.ShouldBe("Slim Token");
        before.Roles.ShouldNotContain(roleName);

        await using var hub = await ConnectAsync(token.AccessToken);
        var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var subscription = hub.On("UserInfoChanged", () => changed.TrySetResult());

        using var grant = await admin.PostAsJsonAsync($"{TestConstants.IdentityBasePath}/users/{user.UserId}/roles", new
        {
            userId = user.UserId,
            userRoles = new[] { new { roleName, enabled = true } },
        });
        grant.IsSuccessStatusCode.ShouldBeTrue(await grant.Content.ReadAsStringAsync());

        // The same token: the role is read from the server, not the token.
        await changed.Task.WaitAsync(TimeSpan.FromSeconds(15));
        var after = await client.GetFromJsonAsync<MeDto>($"{TestConstants.IdentityBasePath}/me");
        after!.Roles.ShouldContain(roleName);
    }

    internal static void AssertSlim(string accessToken)
    {
        accessToken.Length.ShouldBeLessThanOrEqualTo(MaxTokenLength, "the access token grew; keep it to ids (ADR-015)");
        var types = new JwtSecurityTokenHandler().ReadJwtToken(accessToken).Claims.Select(c => c.Type).ToList();
        types.ShouldBeSubsetOf(AllowedClaims);
        types.ShouldBeUnique();
    }

    private async Task<HubConnection> ConnectAsync(string accessToken)
    {
        var connection = new HubConnectionBuilder()
            .WithUrl(
                $"http://localhost{HubPath}?access_token={Uri.EscapeDataString(accessToken)}",
                options =>
                {
                    options.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler();
                    options.WebSocketFactory = (_, _) => throw new NotSupportedException();
                    options.Transports = Microsoft.AspNetCore.Http.Connections.HttpTransportType.LongPolling;
                    options.Headers["tenant"] = _factory.TenantId;
                })
            .Build();
        await connection.StartAndWaitForServerAsync();
        return connection;
    }
}
