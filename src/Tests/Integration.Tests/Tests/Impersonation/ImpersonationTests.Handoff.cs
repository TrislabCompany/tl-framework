#pragma warning disable S1144 // Unused private types or members should be removed
#pragma warning disable S3459 // Unassigned members should be removed
using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Json;
using System.Text.Json;
using Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Trislab.Modules.Auditing.Contracts;
using Trislab.Modules.Auditing.Persistence;
using Trislab.Modules.Identity.Data;

namespace Integration.Tests.Tests.Impersonation;

/// <summary>
/// ADR-015: an impersonation reaches another app (the admin console's to the dashboard) with a one-time code, never with
/// a token in the browser. The code works once, within a minute, for the app it names and for as long as the
/// impersonation lasts.
/// </summary>
public sealed partial class ImpersonationTests
{
    private const string AppHeader = "X-Trislab-App";

    [Fact]
    public async Task Handoff_Should_GiveTheOtherAppATokenOfTheSameImpersonation()
    {
        using var root = await _auth.CreateRootAdminClientAsync();
        var (token, _) = await StartWithRequestAsync(root);
        var code = await IssueHandoffAsync(token, "dashboard");

        using var response = await RedeemAsync(code, "dashboard");

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var redeemed = (await response.Content.ReadFromJsonAsync<ImpersonationResponse>(Json))!;
        var original = new JwtSecurityTokenHandler().ReadJwtToken(token);
        var handed = new JwtSecurityTokenHandler().ReadJwtToken(redeemed.AccessToken);
        handed.Subject.ShouldBe(_tenantAdminUserId);
        handed.Claims.ShouldContain(c => c.Type == "act_sub" && c.Value == _rootAdminUserId);
        handed.Id.ShouldBe(original.Id, "the same grant: ending it ends both");
        handed.ValidTo.ShouldBeLessThanOrEqualTo(original.ValidTo.AddSeconds(2));

        using var asTarget = ClientWithBearer(redeemed.AccessToken, _tenantId);
        (await asTarget.GetAsync($"{TestConstants.IdentityBasePath}/me")).StatusCode.ShouldBe(HttpStatusCode.OK);
        // Still only reads.
        (await asTarget.PostAsJsonAsync($"{TestConstants.IdentityBasePath}/impersonation/requests", new { }))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Handoff_Code_Should_WorkOnce()
    {
        using var root = await _auth.CreateRootAdminClientAsync();
        var (token, _) = await StartWithRequestAsync(root);
        var code = await IssueHandoffAsync(token, "dashboard");

        using var first = await RedeemAsync(code, "dashboard");
        using var second = await RedeemAsync(code, "dashboard");

        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        second.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Handoff_Code_Should_BeUselessToAnotherApp()
    {
        using var root = await _auth.CreateRootAdminClientAsync();
        var (token, _) = await StartWithRequestAsync(root);
        var code = await IssueHandoffAsync(token, "dashboard");

        using var wrongApp = await RedeemAsync(code, "admin");
        using var noApp = await RedeemAsync(code, app: null);

        wrongApp.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        noApp.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Handoff_Code_Should_BeUselessWhenExpired()
    {
        using var root = await _auth.CreateRootAdminClientAsync();
        var (token, _) = await StartWithRequestAsync(root);
        var code = await IssueHandoffAsync(token, "dashboard");
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            await db.ImpersonationHandoffs.ExecuteUpdateAsync(u => u.SetProperty(h => h.ExpiresAtUtc, DateTime.UtcNow.AddSeconds(-1)));
        }

        using var response = await RedeemAsync(code, "dashboard");

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Handoff_Code_Should_BeStoredOnlyAsAHash()
    {
        using var root = await _auth.CreateRootAdminClientAsync();
        var (token, _) = await StartWithRequestAsync(root);
        var code = await IssueHandoffAsync(token, "dashboard");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var ids = await db.ImpersonationHandoffs.AsNoTracking().Select(h => h.Id).ToListAsync();

        ids.ShouldNotContain(code);
        ids.ShouldAllBe(id => id.Length == 64);
    }

    [Fact]
    public async Task Handoff_Code_Should_BeUselessAfterTheImpersonationEnded()
    {
        using var root = await _auth.CreateRootAdminClientAsync();
        var (token, _) = await StartWithRequestAsync(root);
        var code = await IssueHandoffAsync(token, "dashboard");
        using var impersonating = ClientWithBearer(token, _tenantId);
        (await impersonating.PostAsync($"{ImpersonationBasePath}/end", content: null)).StatusCode.ShouldBe(HttpStatusCode.OK);

        using var response = await RedeemAsync(code, "dashboard");

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task HandedToken_Should_EndWithTheImpersonation()
    {
        using var root = await _auth.CreateRootAdminClientAsync();
        var (token, _) = await StartWithRequestAsync(root);
        using var redeemResponse = await RedeemAsync(await IssueHandoffAsync(token, "dashboard"), "dashboard");
        var handed = (await redeemResponse.Content.ReadFromJsonAsync<ImpersonationResponse>(Json))!.AccessToken;
        using var asTarget = ClientWithBearer(handed, _tenantId);
        (await asTarget.GetAsync($"{TestConstants.IdentityBasePath}/me")).StatusCode.ShouldBe(HttpStatusCode.OK);

        // Ending it from the app that started it ends the other app's token as well.
        using var starter = ClientWithBearer(token, _tenantId);
        (await starter.PostAsync($"{ImpersonationBasePath}/end", content: null)).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await asTarget.GetAsync($"{TestConstants.IdentityBasePath}/me")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Handoff_Code_Should_BeUselessWhenTheUserTookTheApprovalBack()
    {
        using var root = await _auth.CreateRootAdminClientAsync();
        var (token, requestId) = await StartWithRequestAsync(root);
        var code = await IssueHandoffAsync(token, "dashboard");
        using var target = await CreateTenantAdminClientAsync();
        (await target.PostAsync($"{ImpersonationBasePath}/requests/{requestId}/deny", content: null)).StatusCode.ShouldBe(HttpStatusCode.OK);

        using var response = await RedeemAsync(code, "dashboard");

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Handoff_Should_NeedAnImpersonationToken()
    {
        using var root = await _auth.CreateRootAdminClientAsync();
        using var own = await root.PostAsJsonAsync($"{ImpersonationBasePath}/handoff", new { app = "dashboard" });
        using var anonymous = _factory.CreateClient();
        using var none = await anonymous.PostAsJsonAsync($"{ImpersonationBasePath}/handoff", new { app = "dashboard" });

        own.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        none.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Handoff_Should_NameOneOfTheApps()
    {
        using var root = await _auth.CreateRootAdminClientAsync();
        var (token, _) = await StartWithRequestAsync(root);
        using var client = ClientWithBearer(token, _tenantId);

        using var unknown = await client.PostAsJsonAsync($"{ImpersonationBasePath}/handoff", new { app = "elsewhere" });
        using var missing = await client.PostAsJsonAsync($"{ImpersonationBasePath}/handoff", new { app = "" });
        // A tenant user belongs to the dashboard only: the admin app never gets a tenant user's impersonation.
        using var admin = await client.PostAsJsonAsync($"{ImpersonationBasePath}/handoff", new { app = "admin" });

        unknown.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        missing.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        admin.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("")]
    [InlineData("short")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public async Task Redeem_Should_RefuseACodeThatWasNeverIssued(string code)
    {
        using var response = await RedeemAsync(code, "dashboard");

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Handoff_Should_BeAudited()
    {
        using var root = await _auth.CreateRootAdminClientAsync();
        var (token, _) = await StartWithRequestAsync(root);
        var code = await IssueHandoffAsync(token, "dashboard");
        using var redeem = await RedeemAsync(code, "dashboard");
        redeem.StatusCode.ShouldBe(HttpStatusCode.OK);

        var issued = await WaitForHandoffAuditAsync(SecurityAction.ImpersonationHandoffIssued);
        var redeemed = await WaitForHandoffAuditAsync(SecurityAction.ImpersonationHandoffRedeemed);

        issued.ShouldNotContain(code, Case.Sensitive);
        redeemed.ShouldNotContain(code, Case.Sensitive);
    }

    private async Task<(string Token, Guid RequestId)> StartWithRequestAsync(HttpClient root)
    {
        var requestId = await ApprovedRequestAsync(root, _tenantAdminUserId, _tenantId, "handoff fixture");
        using var start = await root.PostAsJsonAsync($"{ImpersonationBasePath}/start", new { requestId });
        start.StatusCode.ShouldBe(HttpStatusCode.OK, await start.Content.ReadAsStringAsync());
        return ((await start.Content.ReadFromJsonAsync<ImpersonationResponse>(Json))!.AccessToken, requestId);
    }

    private async Task<string> IssueHandoffAsync(string impersonationToken, string app)
    {
        using var client = ClientWithBearer(impersonationToken, _tenantId);
        using var response = await client.PostAsJsonAsync($"{ImpersonationBasePath}/handoff", new { app });
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Json);
        body.GetProperty("code").GetString()!.Length.ShouldBe(43);
        body.GetProperty("expiresAt").GetDateTime().ShouldBeLessThanOrEqualTo(DateTime.UtcNow.AddSeconds(65));
        return body.GetProperty("code").GetString()!;
    }

    /// <summary>The other app's BFF: no token, no tenant, only the app it serves.</summary>
    private async Task<HttpResponseMessage> RedeemAsync(string code, string? app)
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{ImpersonationBasePath}/handoff/redeem")
        {
            Content = JsonContent.Create(new { code }),
        };
        if (app is not null)
        {
            request.Headers.Add(AppHeader, app);
        }

        return await client.SendAsync(request);
    }

    private async Task<string> WaitForHandoffAuditAsync(SecurityAction action)
    {
        var reasonCode = action.ToString();
        for (var attempt = 0; attempt < 75; attempt++)
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
            var payloads = await db.AuditRecords.IgnoreQueryFilters().AsNoTracking()
                .Where(a => a.Source == "Identity" && a.OccurredAtUtc > DateTime.UtcNow.AddMinutes(-30))
                .Select(a => a.PayloadJson)
                .ToListAsync();
            var match = payloads.FirstOrDefault(p => p != null
                && p.Contains($"\"{reasonCode}\"", StringComparison.Ordinal)
                && p.Contains(_rootAdminUserId, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
            {
                return match;
            }

            await Task.Delay(200);
        }

        throw new ShouldAssertException($"no {reasonCode} audit record for the actor");
    }
}
