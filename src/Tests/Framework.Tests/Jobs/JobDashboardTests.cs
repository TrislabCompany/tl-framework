using Hangfire;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Trislab.Framework.Jobs;

namespace Framework.Tests.Jobs;

/// <summary>
/// The job dashboard reaches the job store (and so the database) on its first request, never while the pipeline
/// is built: dotnet-getdocument builds the host with no database to write the OpenAPI document. A failed first
/// request is retried on the next one.
/// </summary>
public sealed class JobDashboardTests
{
    [Fact]
    public async Task The_Dashboard_Creates_The_Job_Storage_On_Its_First_Request_And_Retries_A_Failure()
    {
        var created = 0;
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.Services.AddSingleton<JobStorage>(_ =>
        {
            created++;
            throw new InvalidOperationException("the database is unreachable");
        });
        await using var app = builder.Build();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["HangfireOptions:UserName"] = "admin",
                ["HangfireOptions:Password"] = "a-long-enough-password",
            })
            .Build();

        app.UseTrislabJobDashboard(config);
        var pipeline = ((IApplicationBuilder)app).Build();
        created.ShouldBe(0, "building the pipeline must not create the job storage");

        await Should.ThrowAsync<InvalidOperationException>(() => pipeline(JobsRequest(app.Services)));
        created.ShouldBe(1);

        await Should.ThrowAsync<InvalidOperationException>(() => pipeline(JobsRequest(app.Services)));
        created.ShouldBe(2, "a failed creation is retried, not cached until the process restarts");
    }

    private static DefaultHttpContext JobsRequest(IServiceProvider services)
    {
        var context = new DefaultHttpContext { RequestServices = services };
        context.Request.Path = "/jobs";
        return context;
    }
}
