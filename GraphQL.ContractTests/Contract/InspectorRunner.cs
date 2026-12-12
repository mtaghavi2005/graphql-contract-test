using System.Text.Json;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;

namespace GraphQL.ContractTests.Contract;

public static class InspectorRunner
{
    // Pinned multi-arch OCI image index (linux/amd64 + linux/arm64) so upstream
    // GraphQL Inspector changes cannot silently alter metadata or sha256 fingerprints.
    public const string DefaultImage =
        "kamilkisiela/graphql-inspector@sha256:b8e1a892fa61bfa7d6e22bf7fc7eb54e1bf51d0f21bcfc1b766972adc975357a";

    // Bundled --onComplete callback so consuming projects do not need to manage a JS file.
    private const string StructuredBreakingCallbackJs = """
        const fs = require("node:fs");
        const path = require("node:path");

        module.exports = ({ breakingChanges }) => {
          if (breakingChanges.length === 0) return;

          const destination = "/reports/inspector-result.json";
          fs.mkdirSync(path.dirname(destination), { recursive: true });
          const result = breakingChanges
            .map(c => ({
              type: c.type,
              path: c.path ?? "",
              message: c.message,
              meta: c.meta ?? null,
            }))
            .sort((a, b) => a.path.localeCompare(b.path) || a.type.localeCompare(b.type));

          fs.writeFileSync(destination, JSON.stringify({ breakingChanges: result }, null, 2) + "\n");
        };
        """;

    public static async Task<IReadOnlyList<BreakingChange>> FindBreakingChangesAsync(
        string oldSchema, string newSchema, string artifacts, string? image = null)
    {
        if (!File.Exists(oldSchema) || !File.Exists(newSchema))
            throw new FileNotFoundException("One of the schema files to compare does not exist.");

        var runDir = Path.GetFullPath(Path.Combine(artifacts, "inspector-" + Guid.NewGuid().ToString("N")));
        var inputDir = Path.Combine(runDir, "input");
        var scriptsDir = Path.Combine(runDir, "scripts");
        var reports = Path.Combine(runDir, "reports");
        Directory.CreateDirectory(inputDir);
        Directory.CreateDirectory(scriptsDir);
        Directory.CreateDirectory(reports);

        try
        {
            await SchemaSources.WriteNormalizedLfAsync(
                Path.Combine(inputDir, "before.graphql"), await File.ReadAllTextAsync(oldSchema));
            await SchemaSources.WriteNormalizedLfAsync(
                Path.Combine(inputDir, "after.graphql"), await File.ReadAllTextAsync(newSchema));
            await SchemaSources.WriteNormalizedLfAsync(
                Path.Combine(scriptsDir, "structured-breaking.cjs"), StructuredBreakingCallbackJs);

            var output = Path.Combine(reports, "inspector-result.json");
            var resolvedImage = string.IsNullOrWhiteSpace(image) ? DefaultImage : image;

            var container = new ContainerBuilder(resolvedImage)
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
                    "--onComplete", "/scripts/structured-breaking.cjs"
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
