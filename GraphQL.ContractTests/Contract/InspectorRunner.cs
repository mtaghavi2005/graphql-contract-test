using System.Text.Json;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;

namespace GraphQL.ContractTests.Contract;

public static class InspectorRunner
{
    // Pinned multi-arch OCI image index (linux/amd64 + linux/arm64) so upstream
    // GraphQL Inspector changes cannot silently alter metadata or sha256 fingerprints.
    public const string Image =
        "kamilkisiela/graphql-inspector@sha256:b8e1a892fa61bfa7d6e22bf7fc7eb54e1bf51d0f21bcfc1b766972adc975357a";

    public static async Task<IReadOnlyList<BreakingChange>> FindBreakingChangesAsync(
        string oldSchema, string newSchema, string callbackPath, string artifacts)
    {
        if (!File.Exists(oldSchema) || !File.Exists(newSchema))
            throw new FileNotFoundException("One of the schema files to compare does not exist.");
        if (!File.Exists(callbackPath))
            throw new FileNotFoundException("GraphQL Inspector's structured completion handler is missing.", callbackPath);

        var runDir = Path.GetFullPath(Path.Combine(artifacts, "inspector-" + Guid.NewGuid().ToString("N")));
        var inputDir = Path.Combine(runDir, "input");
        var reports = Path.Combine(runDir, "reports");
        Directory.CreateDirectory(inputDir);
        Directory.CreateDirectory(reports);

        try
        {
            await SchemaSources.WriteNormalizedLfAsync(
                Path.Combine(inputDir, "before.graphql"), await File.ReadAllTextAsync(oldSchema));
            await SchemaSources.WriteNormalizedLfAsync(
                Path.Combine(inputDir, "after.graphql"), await File.ReadAllTextAsync(newSchema));

            var output = Path.Combine(reports, "inspector-result.json");
            var scriptsDir = Path.GetFullPath(Path.GetDirectoryName(callbackPath)!);

            var container = new ContainerBuilder(Image)
                .WithEntrypoint("/bin/sh")
                .WithCommand("-c", "sleep 600")
                .WithBindMount(inputDir, "/schemas", AccessMode.ReadOnly)
                .WithBindMount(scriptsDir, "/scripts", AccessMode.ReadOnly)
                .WithBindMount(reports, "/reports")
                .Build();

            await using (container)
            {
                await container.StartAsync();
                var execution = await container.ExecAsync(new[]
                {
                    "graphql-inspector", "diff", "/schemas/before.graphql", "/schemas/after.graphql",
                    "--onComplete", "/scripts/" + Path.GetFileName(callbackPath)
                });

                Console.WriteLine(execution.Stdout);
                Console.WriteLine(execution.Stderr);

                if (execution.ExitCode != 0)
                    throw new InvalidOperationException(
                        $"GraphQL Inspector execution failed ({execution.ExitCode}). " +
                        "Do not interpret infrastructure failures as breaking changes. " + execution.Stderr);
            }

            if (!File.Exists(output))
                return [];

            var json = JsonSerializer.Deserialize<InspectorOutput>(
                await File.ReadAllTextAsync(output), ContractJson.Options);
            if (json?.BreakingChanges is null)
                throw new InvalidDataException("GraphQL Inspector returned an invalid structured report.");

            return json.BreakingChanges;
        }
        finally
        {
            if (Directory.Exists(runDir))
                Directory.Delete(runDir, recursive: true);
        }
    }

    private sealed class InspectorOutput
    {
        public List<BreakingChange>? BreakingChanges { get; set; }
    }
}
