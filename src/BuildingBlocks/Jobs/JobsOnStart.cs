using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Trislab.Framework.Jobs;

/// <summary>
/// A module's recurring jobs, and the jobs it queues once per start, registered with Hangfire when the host
/// <em>starts</em>, never while it is built. Registering one reaches the job store (a lock, a row), and a host that
/// is only built must not: the OpenAPI document is generated at build time from a built host with no database
/// (<c>dotnet-getdocument</c>), and the same holds for any tool that builds the host to inspect it.
/// </summary>
/// <remarks>
/// Without the Jobs building block (<see cref="Extensions.AddTrislabJobs"/>) nothing runs the registrations, as
/// before when the modules found no <c>IRecurringJobManager</c>.
/// </remarks>
public static class JobsOnStartExtensions
{
    /// <summary>
    /// Runs <paramref name="register"/> with the host's services when the host starts. Resolve
    /// <c>IRecurringJobManager</c> or <c>IJobService</c> inside it (in a scope for a scoped service), never earlier.
    /// </summary>
    public static IServiceCollection AddJobsOnStart(this IServiceCollection services, Action<IServiceProvider> register)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(register);

        services.AddSingleton(new JobsOnStartRegistration(register));
        return services;
    }
}

internal sealed record JobsOnStartRegistration(Action<IServiceProvider> Register);

[System.Diagnostics.CodeAnalysis.SuppressMessage("Microsoft.Performance", "CA1812:AvoidUninstantiatedInternalClasses", Justification = "Instantiated by DI via AddHostedService")]
internal sealed class JobsOnStartService(IEnumerable<JobsOnStartRegistration> registrations, IServiceProvider services)
    : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        foreach (var registration in registrations)
        {
            cancellationToken.ThrowIfCancellationRequested();
            registration.Register(services);
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
