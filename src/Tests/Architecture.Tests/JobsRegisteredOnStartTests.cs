using System.Text.RegularExpressions;
using Shouldly;
using Xunit;

namespace Architecture.Tests;

/// <summary>
/// A module registers its recurring jobs and start-up jobs with <c>AddJobsOnStart</c>, which runs when the host
/// starts. Doing it in <c>MapEndpoints</c> reached the job store while the host was only built: the build-time
/// OpenAPI document (dotnet-getdocument), which builds the host with no database, failed on Hangfire's connection.
/// The check reads the text of every <c>MapEndpoints</c> body: a helper it calls, or a <c>UseXxx</c> middleware, is
/// not covered (jobs.md).
/// </summary>
public sealed partial class JobsRegisteredOnStartTests
{
    private static readonly string SolutionRoot = ModuleArchitectureTestsFixture.SolutionRoot;

    [GeneratedRegex(@"\b(IRecurringJobManager(V2)?|IBackgroundJobClient(V2)?|IJobService|JobStorage|RecurringJob\.|BackgroundJob\.)", RegexOptions.CultureInvariant)]
    private static partial Regex JobStore();

    [Fact]
    public void No_Module_Reaches_The_Job_Store_While_Mapping_Its_Endpoints()
    {
        var sep = Path.DirectorySeparatorChar;
        var offenders = Directory.EnumerateFiles(Path.Combine(SolutionRoot, "src", "Modules"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{sep}obj{sep}", StringComparison.Ordinal) && !f.Contains($"{sep}bin{sep}", StringComparison.Ordinal))
            .SelectMany(f => MapEndpointsBodies(File.ReadAllText(f))
                .Where(body => JobStore().IsMatch(body))
                .Select(_ => Path.GetRelativePath(SolutionRoot, f)))
            .ToList();

        offenders.ShouldBeEmpty(
            "register recurring and start-up jobs in ConfigureServices with builder.Services.AddJobsOnStart(...), never in MapEndpoints (jobs.md)");
    }

    /// <summary>The bodies of every <c>MapEndpoints(</c> method in a file, matched by braces.</summary>
    private static IEnumerable<string> MapEndpointsBodies(string source)
    {
        var at = 0;
        while ((at = source.IndexOf("void MapEndpoints(", at, StringComparison.Ordinal)) >= 0)
        {
            var open = source.IndexOf('{', at);
            if (open < 0)
            {
                yield break;
            }

            var depth = 0;
            var end = open;
            for (; end < source.Length; end++)
            {
                if (source[end] == '{')
                {
                    depth++;
                }
                else if (source[end] == '}' && --depth == 0)
                {
                    break;
                }
            }

            yield return source[open..Math.Min(end + 1, source.Length)];
            at = end;
        }
    }
}
