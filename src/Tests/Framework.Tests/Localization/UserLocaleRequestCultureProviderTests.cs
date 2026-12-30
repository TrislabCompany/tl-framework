using Trislab.Framework.Core.Context;
using Trislab.Framework.Core.Localization;
using System.Globalization;
using System.Security.Claims;
using Trislab.Framework.Web.Localization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Localization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Framework.Tests.Localization;

public sealed class UserLocaleRequestCultureProviderTests
{
    private static IOptions<RequestLocalizationOptions> BuildOptions()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection().Build();
        var services = new ServiceCollection();
        services.AddTrislabLocalization(configuration);
        return services.BuildServiceProvider().GetRequiredService<IOptions<RequestLocalizationOptions>>();
    }

    private static DefaultHttpContext BuildContext(string? claim, string? header, string? query)
    {
        var context = new DefaultHttpContext();
        if (claim is not null)
        {
            context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "u1")], "test"));
            context.RequestServices = new ServiceCollection()
                .AddSingleton<IUserLocaleSource>(new FixedLocale(claim))
                .BuildServiceProvider();
        }

        if (header is not null)
        {
            context.Request.Headers.AcceptLanguage = header;
        }

        if (query is not null)
        {
            context.Request.QueryString = new QueryString($"?culture={query}");
        }

        return context;
    }

    // Full culture-provider chain: Query -> user locale claim -> Accept-Language -> configured default -> en-US.
    [Theory]
    [InlineData("sl-SI", "en-US", null, "sl-SI")]    // supported claim wins over the header
    [InlineData(null, "sl-SI", null, "sl-SI")]       // header used when there is no claim
    [InlineData(null, null, null, "en-US")]          // nothing set -> default fallback
    [InlineData("xx-YY", "sl-SI", null, "sl-SI")]    // unsupported claim ignored -> falls to header
    [InlineData(null, "sl-SI", "en-US", "en-US")]    // explicit query override wins over everything
    [InlineData(null, "sl", null, "en-US")]          // bare sl is not a supported tag -> default
    [InlineData(null, "pt-PT", null, "en-US")]       // unsupported variant -> default, never sl-SI
    public async Task Resolves_expected_culture_through_chain(string? claim, string? header, string? query, string expected)
    {
        var options = BuildOptions();
        var context = BuildContext(claim, header, query);

        string? resolved = null;
        var middleware = new RequestLocalizationMiddleware(
            _ => { resolved = CultureInfo.CurrentUICulture.Name; return Task.CompletedTask; },
            options,
            NullLoggerFactory.Instance);

        var previous = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        try
        {
            await middleware.Invoke(context);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous.Item1;
            CultureInfo.CurrentUICulture = previous.Item2;
        }

        resolved.ShouldBe(expected);
    }

    // Localization negotiates the UI culture ONLY. CurrentCulture must stay invariant no matter what
    // the request asks for, so no endpoint's ToString()/Parse()/interpolation shifts per request. Runs
    // the real RequestLocalizationMiddleware, because this property comes out of the interaction
    // between DefaultRequestCulture and a null SupportedCultures, not out of our provider.
    [Theory]
    [InlineData("sl-SI", null, null, "sl-SI")]       // claim
    [InlineData(null, "sl-SI", null, "sl-SI")]       // header
    [InlineData(null, null, "sl-SI", "sl-SI")]       // query override
    [InlineData(null, null, null, "en-US")]          // nothing set
    public async Task Formatting_culture_stays_invariant_while_ui_culture_negotiates(
        string? claim, string? header, string? query, string expectedUiCulture)
    {
        var options = BuildOptions();
        var context = BuildContext(claim, header, query);

        string? formattingCulture = null;
        string? uiCulture = null;
        var middleware = new RequestLocalizationMiddleware(
            _ =>
            {
                formattingCulture = CultureInfo.CurrentCulture.Name;
                uiCulture = CultureInfo.CurrentUICulture.Name;
                return Task.CompletedTask;
            },
            options,
            NullLoggerFactory.Instance);

        var previous = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("sl-SI");
            await middleware.Invoke(context);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous.Item1;
            CultureInfo.CurrentUICulture = previous.Item2;
        }

        uiCulture.ShouldBe(expectedUiCulture);
        formattingCulture.ShouldBe(
            string.Empty,
            "CurrentCulture must be the invariant culture; a negotiated formatting culture would shift "
                + "number and date rendering for every endpoint in the request.");
    }

    // The user's chosen locale comes from the user store (cached), never from the token (ADR-015).
    private sealed class FixedLocale(string locale) : IUserLocaleSource
    {
        public ValueTask<string?> GetLocaleAsync(ClaimsPrincipal user, CancellationToken cancellationToken) =>
            ValueTask.FromResult<string?>(locale);
    }

    // The custom provider in isolation: emit the user's locale only when supported, otherwise fall through (null).
    [Theory]
    [InlineData("sl-SI", "sl-SI")]
    [InlineData("en-US", "en-US")]
    [InlineData("xx-YY", null)]
    [InlineData(null, null)]
    public async Task Provider_returns_claim_only_when_supported(string? claim, string? expected)
    {
        var context = BuildContext(claim, header: null, query: null);
        var result = await new UserLocaleRequestCultureProvider(ProductLanguages.FrameworkDefault).DetermineProviderCultureResult(context);
        (result?.Cultures[0].Value).ShouldBe(expected);
    }
}
