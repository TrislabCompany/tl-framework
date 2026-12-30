using System.Reflection;
using Integration.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Trislab.Framework.Eventing;
using Trislab.Framework.Tenancy;
using Trislab.Framework.Web;
using Trislab.Framework.Web.Frontend;
using Trislab.Framework.Web.Modules;
using Trislab.Modules.Auditing;
using Trislab.Modules.Identity;
using Trislab.Modules.Multitenancy;
using Trislab.Modules.Notifications;
using Trislab.Modules.SubscriptionsUsage;
using Trislab.Modules.Webhooks;

namespace Integration.Tests.Tests.Health;

/// <summary>
/// ADR-016: a migrator or worker sends no links, so it turns <c>EnableFrontendOrigins</c> off and needs no
/// <c>FrontendOptions</c>. It still registers every module, including Identity, which takes
/// <c>IFrontendOriginResolver</c>: the container must build with every check on, and the resolver fails only when a link
/// is actually built.
/// </summary>
[Collection(TrislabCollectionDefinition.Name)]
public sealed class MigratorCompositionTests
{
    // ModuleLoader loads the modules once per process (the test host did already), so this composition resets
    // that static state for its own build and puts it back after.
    private static ServiceProvider Compose(bool enableFrontendOrigins)
    {
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
        var loader = typeof(ModuleLoader);
        var loaded = loader.GetField("_modulesLoaded", flags)!;
        var list = (System.Collections.IList)loader.GetField("_modules", flags)!.GetValue(null)!;
        var lockObject = loader.GetField("_lock", flags)!.GetValue(null)!;

        lock (lockObject)
        {
            var wasLoaded = (bool)loaded.GetValue(null)!;
            var saved = list.Cast<object>().ToList();
            list.Clear();
            loaded.SetValue(null, false);
            try
            {
                return ComposeCore(enableFrontendOrigins);
            }
            finally
            {
                list.Clear();
                foreach (var module in saved)
                {
                    list.Add(module);
                }

                loaded.SetValue(null, wasLoaded);
            }
        }
    }

    private static ServiceProvider ComposeCore(bool enableFrontendOrigins)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.Host.UseDefaultServiceProvider(o =>
        {
            o.ValidateOnBuild = true;
            o.ValidateScopes = true;
        });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["DatabaseOptions:Provider"] = "POSTGRESQL",
            ["DatabaseOptions:ConnectionString"] = "Host=localhost;Database=migrator-composition",
            ["JwtOptions:Issuer"] = TestConstants.JwtIssuer,
            ["JwtOptions:Audience"] = TestConstants.JwtAudience,
            ["JwtOptions:SigningKey"] = TestConstants.JwtSigningKey,
            ["OpenTelemetryOptions:Enabled"] = "false",
            ["Storage:Provider"] = "local",
            ["MailOptions:UseSendGrid"] = "false",
            ["MailOptions:From"] = "noreply@example.com",
            ["MailOptions:DisplayName"] = "Trislab tests",
            ["MailOptions:Smtp:Host"] = "localhost",
            ["MailOptions:Smtp:Port"] = "25",
            ["MailOptions:Smtp:Security"] = "None",
            ["HangfireOptions:Username"] = "admin",
            ["HangfireOptions:Password"] = "migrator-composition-pwd",
            ["HangfireOptions:Route"] = "/jobs",
        });

        builder.Services.AddMediator(o =>
        {
            o.ServiceLifetime = ServiceLifetime.Scoped;
            o.Assemblies = [
                typeof(Trislab.Modules.Identity.Contracts.v1.Tokens.TokenGeneration.GenerateTokenCommand),
                typeof(Trislab.Modules.Identity.Features.v1.Tokens.TokenGeneration.GenerateTokenCommandHandler),
                typeof(Trislab.Modules.Multitenancy.Contracts.v1.GetTenantStatus.GetTenantStatusQuery),
                typeof(Trislab.Modules.Multitenancy.Features.v1.GetTenantStatus.GetTenantStatusQueryHandler),
                typeof(Trislab.Modules.Auditing.Contracts.AuditEnvelope),
                typeof(Trislab.Modules.Auditing.Persistence.AuditDbContext),
                typeof(Trislab.Modules.Webhooks.Contracts.v1.CreateWebhookSubscription.CreateWebhookSubscriptionCommand),
                typeof(WebhooksModule),
                typeof(Trislab.Modules.SubscriptionsUsage.Contracts.BillingContractsMarker),
                typeof(SubscriptionsUsageModule),
                typeof(Trislab.Modules.Parties.Contracts.PartiesContractsMarker),
                typeof(Trislab.Modules.Parties.PartiesModule),
                typeof(Trislab.Modules.InvoiceDocuments.Contracts.InvoiceDocumentsContractsMarker),
                typeof(Trislab.Modules.InvoiceDocuments.InvoiceDocumentsModule),
                typeof(Trislab.Modules.Files.Contracts.v1.Commands.RequestUploadUrlCommand),
                typeof(Trislab.Modules.Files.FilesModule),
                typeof(Trislab.Modules.Notifications.Contracts.v1.Commands.MarkNotificationReadCommand),
                typeof(NotificationsModule),
                typeof(Trislab.Modules.Translations.Contracts.TranslationsContractsMarker),
                typeof(Trislab.Modules.Translations.TranslationsModule)];
        });

        var modules = new Assembly[]
        {
            typeof(IdentityModule).Assembly,
            typeof(MultitenancyModule).Assembly,
            typeof(AuditingModule).Assembly,
            typeof(Trislab.Modules.Files.FilesModule).Assembly,
            typeof(WebhooksModule).Assembly,
            typeof(SubscriptionsUsageModule).Assembly,
            typeof(Trislab.Modules.Parties.PartiesModule).Assembly,
            typeof(Trislab.Modules.InvoiceDocuments.InvoiceDocumentsModule).Assembly,
            typeof(NotificationsModule).Assembly,
            typeof(Trislab.Modules.Translations.TranslationsModule).Assembly,
        };

        builder.AddTrislabTenancy();
        builder.AddTrislabPlatform(o =>
        {
            o.EnableCaching = true;
            o.EnableMailing = true;
            o.EnableJobs = true;
            o.EnableQuotas = true;
            o.EnableSse = true;
            o.EnableRealtime = true;
            o.EnableFrontendOrigins = enableFrontendOrigins;
        });
        builder.Services.AddEventingCore(builder.Configuration);
        builder.AddModules(modules);

        // ValidateOnBuild runs when the provider is built.
        return builder.Services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }

    [Fact]
    public void Container_Should_Build_When_FrontendOriginsAreOff_AndIdentityIsRegistered()
    {
        using var provider = Compose(enableFrontendOrigins: false);

        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<IFrontendOriginResolver>().ShouldNotBeNull();
    }

    [Fact]
    public void Resolver_Should_FailWithAClearMessage_When_ALinkIsBuiltWithFrontendOriginsOff()
    {
        using var provider = Compose(enableFrontendOrigins: false);
        using var scope = provider.CreateScope();
        var resolver = scope.ServiceProvider.GetRequiredService<IFrontendOriginResolver>();

        Should.Throw<InvalidOperationException>(() => resolver.ResolveDefault()).Message.ShouldContain("EnableFrontendOrigins");
        Should.Throw<InvalidOperationException>(() => resolver.ResolveForCurrentRequest()).Message.ShouldContain("FrontendOptions");
    }
}
