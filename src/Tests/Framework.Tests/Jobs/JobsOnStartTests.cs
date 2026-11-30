using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Trislab.Framework.Jobs;

namespace Framework.Tests.Jobs;

/// <summary>
/// A module's recurring jobs reach the job store only when the host starts. A host that is only built, as
/// dotnet-getdocument builds it to write the OpenAPI document, must not open a database connection.
/// </summary>
public sealed class JobsOnStartTests
{
    [Fact]
    public async Task A_Registration_Runs_When_The_Host_Starts_Not_When_It_Is_Built()
    {
        var calls = 0;
        var services = new ServiceCollection();
        services.AddJobsOnStart(_ => calls++);
        services.AddHostedService<JobsOnStartService>();

        await using var provider = services.BuildServiceProvider();
        calls.ShouldBe(0, "building the services must not register a job");

        foreach (var hosted in provider.GetServices<IHostedService>())
        {
            await hosted.StartAsync(TestContext.Current.CancellationToken);
        }

        calls.ShouldBe(1);
    }

    [Fact]
    public async Task Every_Registration_Gets_The_Hosts_Services_In_Order()
    {
        var seen = new List<string>();
        var services = new ServiceCollection();
        services.AddSingleton("the host's service");
        services.AddJobsOnStart(sp => seen.Add($"first: {sp.GetRequiredService<string>()}"));
        services.AddJobsOnStart(_ => seen.Add("second"));

        await using var provider = services.BuildServiceProvider();
        var service = new JobsOnStartService(provider.GetServices<JobsOnStartRegistration>(), provider);
        await service.StartAsync(TestContext.Current.CancellationToken);

        seen.ShouldBe(["first: the host's service", "second"]);
    }

    [Fact]
    public void The_Jobs_Building_Block_Runs_The_Registrations_And_Nothing_Else_Does()
    {
        var withoutJobs = new ServiceCollection();
        withoutJobs.AddJobsOnStart(_ => throw new InvalidOperationException("must not run"));
        withoutJobs.ShouldNotContain(d => d.ServiceType == typeof(IHostedService),
            "AddJobsOnStart alone must not start anything: without the Jobs building block there is no job store");

        var withJobs = new ServiceCollection();
        withJobs.AddTrislabJobs();
        withJobs.ShouldContain(d => d.ServiceType == typeof(IHostedService) && d.ImplementationType == typeof(JobsOnStartService));
    }

    [Fact]
    public async Task A_Start_Cancelled_Before_It_Runs_Registers_Nothing()
    {
        var calls = 0;
        var services = new ServiceCollection();
        services.AddJobsOnStart(_ => calls++);

        await using var provider = services.BuildServiceProvider();
        var service = new JobsOnStartService(provider.GetServices<JobsOnStartRegistration>(), provider);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => service.StartAsync(cancelled.Token));
        calls.ShouldBe(0);
    }
}
