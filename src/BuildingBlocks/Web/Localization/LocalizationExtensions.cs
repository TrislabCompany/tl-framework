using System.Globalization;
using Trislab.Framework.Core.Localization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Localization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;

namespace Trislab.Framework.Web.Localization;

public static class LocalizationExtensions
{
    /// <summary>
    /// Registers request localization: the JSON-catalog <c>IStringLocalizer</c>
    /// (<see cref="AddTrislabTranslations"/>), the product's languages (<see cref="ProductLanguages"/>,
    /// from <c>LocalizationOptions:Languages</c> and <c>LocalizationOptions:DefaultCulture</c>, checked
    /// at start), and a UI-culture-provider chain of Query → user <c>locale</c> claim →
    /// Accept-Language → the default language.
    /// Negotiation drives <see cref="CultureInfo.CurrentUICulture"/> only —
    /// <see cref="CultureInfo.CurrentCulture"/> stays invariant, so no request can shift numeric,
    /// date or string formatting anywhere in the pipeline.
    /// </summary>
    public static IServiceCollection AddTrislabLocalization(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var options = new TrislabLocalizationOptions();
        configuration.GetSection(TrislabLocalizationOptions.Section).Bind(options);
        var languages = new ProductLanguages(options.Validated(), options.DefaultCulture);
        services.AddSingleton(languages);

        services.AddTrislabTranslations();

        services.Configure<RequestLocalizationOptions>(o =>
        {
            // UI-culture-only. RequestLocalizationMiddleware.SetCurrentThreadCulture assigns BOTH
            // CurrentCulture and CurrentUICulture unconditionally, so there is no "leave formatting
            // alone" switch: the culture half has to be pinned instead. Two things make that work.
            //   1. DefaultRequestCulture carries the pair, and the middleware resolves the culture half
            //      as `cultureInfo ??= DefaultRequestCulture.Culture`. Pinning that half to invariant
            //      makes invariant the only value CurrentCulture can ever take.
            //   2. SupportedCultures = null makes the middleware skip culture filtering entirely.
            //      A one-element [InvariantCulture] list would behave the same but log
            //      `UnsupportedCultures` on EVERY request: the middleware's parent-culture walk bails
            //      out at the empty culture name, so invariant is unmatchable by design.
            // An API that emits JSON has no business shifting ToString()/Parse() per request; both
            // React apps already format at the presentation layer. See #1344 review.
            o.DefaultRequestCulture = new RequestCulture(CultureInfo.InvariantCulture, new CultureInfo(languages.Default));
            o.SupportedCultures = null;
            o.AddSupportedUICultures([.. languages.Tags]);

            // Content-Language on every response: the language the texts of this response are in.
            o.ApplyCurrentCultureToResponseHeaders = true;

            // Default order is [Query(0), Cookie(1), AcceptLanguage(2)]. Drop the cookie provider by
            // type (order-independent, so a framework reshuffle of the defaults can't silently remove
            // the wrong provider) and insert the user-claim provider right after query, so the final
            // chain is Query → UserLocaleClaim → AcceptLanguage → the default language.
            var cookieProvider = o.RequestCultureProviders
                .FirstOrDefault(p => p is CookieRequestCultureProvider);
            if (cookieProvider is not null)
            {
                o.RequestCultureProviders.Remove(cookieProvider);
            }

            o.RequestCultureProviders.Insert(1, new UserLocaleRequestCultureProvider(languages));
        });

        return services;
    }

    /// <summary>
    /// Registers the JSON-catalog localizer on its own: <c>IStringLocalizer&lt;T&gt;</c> for every
    /// catalog marker, the catalogs read once and kept in memory, and no overrides unless a module
    /// (Translations) registers them. <see cref="AddTrislabLocalization"/> calls it; a unit test that
    /// needs a real localizer calls it directly.
    /// </summary>
    public static IServiceCollection AddTrislabTranslations(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton<ITranslationOverrides, NoTranslationOverrides>();
        services.Replace(ServiceDescriptor.Singleton<IStringLocalizerFactory, JsonStringLocalizerFactory>());
        services.TryAddTransient(typeof(IStringLocalizer<>), typeof(StringLocalizer<>));
        return services;
    }

    /// <summary>
    /// Negotiates the request's language, then loads the product's translation overrides (from the
    /// cache; <see cref="ITranslationOverrides.LoadAsync"/>) so every localizer in the request sees them.
    /// </summary>
    public static IApplicationBuilder UseTrislabLocalization(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.UseRequestLocalization();
        app.Use(static (HttpContext context, RequestDelegate next) => LoadOverridesAsync(context, next));
        return app;
    }

    /// <summary>
    /// Loads the overrides, then runs the request. A failed load (the database down, the table not migrated
    /// yet) never fails the request, health checks included: the localizer keeps the overrides it loaded
    /// last, or the catalog files when it has none, and the failure is logged.
    /// </summary>
    internal static async Task LoadOverridesAsync(HttpContext context, RequestDelegate next)
    {
        var overrides = context.RequestServices.GetRequiredService<ITranslationOverrides>();
        try
        {
            await overrides.LoadAsync(context.RequestAborted).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(LocalizationExtensions));
            LogOverridesUnavailable(logger, ex);
        }

        await next(context).ConfigureAwait(false);
    }

    private static readonly Action<ILogger, Exception?> OverridesUnavailableLog = LoggerMessage.Define(
        LogLevel.Warning,
        new EventId(1, "TranslationOverridesUnavailable"),
        "Translation overrides could not be loaded; serving the last loaded overrides or the catalog files");

    private static void LogOverridesUnavailable(ILogger logger, Exception exception) => OverridesUnavailableLog(logger, exception);
}
