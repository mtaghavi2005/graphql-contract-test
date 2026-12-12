using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;
using GraphQL.ContractTests.Contract;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace GraphQL.ContractTests;

[TestClass]
public sealed class SchemaContractTests
{
    internal static readonly string SchemaDirectory =
        Path.Combine(AppContext.BaseDirectory, "Schemas");

    private static string Load(string name) =>
        File.ReadAllText(Path.Combine(SchemaDirectory, name + ".graphql"))
            .Replace("\r\n", "\n").Trim();

    // The checked-in approved schema is the contract. Updating the candidate does NOT
    // rewrite the approval automatically; review changes before updating the snapshot.
    [TestMethod]
    public void CurrentSchema_matches_approved_snapshot()
    {
        Assert.AreEqual(Load("approved"), Load("current"),
            "The schema snapshot changed. Review compatibility and explicitly update approved.graphql.");
    }

    [TestMethod]
    public async Task CurrentSchema_has_no_breaking_changes() =>
        Assert.AreEqual(0, await InspectorExitCodeAsync("current"),
            "GraphQL Inspector reported a breaking change in the current schema.");

    [TestMethod]
    public async Task AdditiveSchema_is_accepted() =>
        Assert.AreEqual(0, await InspectorExitCodeAsync("additive"),
            "Adding an optional field should not be breaking.");

    [TestMethod]
    public async Task RemovedField_is_rejected() =>
        Assert.AreNotEqual(0, await InspectorExitCodeAsync("breaking"),
            "Removing User.name should be classified as breaking.");

    [TestMethod]
    public async Task Breaking_changes_produce_structured_report()
    {
        string? report = null;
        try
        {
            report = await InspectorBreakingReport.GenerateAsync("breaking", "approved");
            Assert.IsNotNull(report, "Removing a field must generate a breaking-change report.");
            using var json = System.Text.Json.JsonDocument.Parse(await File.ReadAllTextAsync(report));
            var changes = json.RootElement.GetProperty("breakingChanges");
            Assert.IsTrue(changes.GetArrayLength() > 0);
            Assert.IsTrue(changes.EnumerateArray().Any(change =>
                change.GetProperty("message").GetString()!.Contains("name", StringComparison.OrdinalIgnoreCase)));
        }
        finally
        {
            if (report is not null && File.Exists(report))
                File.Delete(report);
        }
    }

    internal static async Task<long> InspectorExitCodeAsync(string candidate, string baseline = "approved")
    {
        // Published image documented by GraphQL Inspector:
        // https://the-guild.dev/graphql/inspector/docs/installation
        // A running container is used for ExecAsync; the image's default command is overridden.
        foreach (var name in new[] { baseline, candidate })
        {
            var path = Path.Combine(SchemaDirectory, name + ".graphql");
            if (!File.Exists(path))
            {
                throw new FileNotFoundException("Missing GraphQL schema input; do not treat infrastructure failures as breaking changes.", path);
            }
        }

        var container = new ContainerBuilder(InspectorRunner.DefaultImage)
            .WithEntrypoint("/bin/sh")
            .WithCommand("-c", "sleep 600")
            .WithBindMount(SchemaDirectory, "/schemas", AccessMode.ReadOnly)
            .Build();

        await using (container)
        {
            await container.StartAsync();
            var result = await container.ExecAsync(new[]
            {
                "graphql-inspector", "diff",
                $"/schemas/{baseline}.graphql",
                $"/schemas/{candidate}.graphql"
            });
            Console.WriteLine(result.Stdout);
            Console.WriteLine(result.Stderr);
            return result.ExitCode ?? throw new InvalidOperationException("Inspector execution produced no exit code.");
        }
    }
}
