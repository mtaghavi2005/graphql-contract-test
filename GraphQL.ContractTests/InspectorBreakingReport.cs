using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;
using GraphQL.ContractTests.Contract;

namespace GraphQL.ContractTests;

public static class InspectorBreakingReport
{
    public static async Task<string?> GenerateAsync(string candidate, string baseline = "approved")
    {
        var schemas = SchemaContractTests.SchemaDirectory;
        var scripts = Path.Combine(AppContext.BaseDirectory, "Inspector");
        var reports = Path.Combine(AppContext.BaseDirectory, "Reports");
        var report = Path.Combine(reports, "breaking-changes.json");

        foreach (var name in new[] { candidate, baseline })
        {
            if (!File.Exists(Path.Combine(schemas, name + ".graphql")))
                throw new FileNotFoundException($"Schema '{name}' not found.");
        }

        if (!File.Exists(Path.Combine(scripts, "only-breaking.cjs")))
            throw new FileNotFoundException("Inspector completion handler was not copied to the test output.");

        Directory.CreateDirectory(reports);

        // No stale report from an earlier test run.
        if (File.Exists(report))
            File.Delete(report);

        var container = new ContainerBuilder(InspectorRunner.DefaultImage)
            .WithEntrypoint("/bin/sh")
            .WithCommand("-c", "sleep 600")
            .WithBindMount(schemas, "/schemas", AccessMode.ReadOnly)
            .WithBindMount(scripts, "/scripts", AccessMode.ReadOnly)
            .WithBindMount(reports, "/reports")
            .Build();

        await using (container)
        {
            await container.StartAsync();
            var result = await container.ExecAsync(new[]
            {
                "graphql-inspector", "diff",
                $"/schemas/{baseline}.graphql",
                $"/schemas/{candidate}.graphql",
                "--onComplete", "/scripts/only-breaking.cjs"
            });

            Console.WriteLine(result.Stdout);
            Console.WriteLine(result.Stderr);

            if (result.ExitCode != 0)
                throw new InvalidOperationException(
                    $"GraphQL Inspector failed to execute (exit {result.ExitCode}). " +
                    "Do not interpret CLI failures as breaking changes. " + result.Stderr);
        }

        // A report is created exclusively when there are actual breaking changes.
        return File.Exists(report) ? report : null;
    }
}
