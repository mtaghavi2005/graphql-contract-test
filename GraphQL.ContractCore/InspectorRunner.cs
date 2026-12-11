using System.Text.Json;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;

namespace GraphQL.ContractCore;

public static class InspectorRunner
{
    public static async Task<IReadOnlyList<BreakingChange>> FindBreakingChangesAsync(
        string oldSchema, string newSchema, string callbackPath, string artifacts)
    {
        if (!File.Exists(oldSchema) || !File.Exists(newSchema))
            throw new FileNotFoundException("One of the schema files to compare does not exist.");
        if (!File.Exists(callbackPath))
            throw new FileNotFoundException("GraphQL Inspector's structured completion handler is missing.", callbackPath);

        var inputDir = Path.Combine(artifacts, "inspector-input");
        var reports = Path.Combine(artifacts, "Reports");
        Directory.CreateDirectory(inputDir);
        Directory.CreateDirectory(reports);

        File.Copy(oldSchema, Path.Combine(inputDir, "before.graphql"), true);
        File.Copy(newSchema, Path.Combine(inputDir, "after.graphql"), true);

        var output = Path.Combine(reports, "inspector-result.json");
        if (File.Exists(output))
            File.Delete(output);

        var container = new ContainerBuilder("kamilkisiela/graphql-inspector:latest")
            .WithEntrypoint("/bin/sh")
            .WithCommand("-c", "sleep 600")
            .WithBindMount(inputDir, "/schemas", AccessMode.ReadOnly)
            .WithBindMount(Path.GetDirectoryName(callbackPath)!, "/scripts", AccessMode.ReadOnly)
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

    private sealed class InspectorOutput
    {
        public List<BreakingChange>? BreakingChanges { get; set; }
    }
}
