using GraphQL.ContractTesting;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace GraphQL.ContractTesting.Tests;

[TestClass]
public sealed class SchemaContractTests
{
    internal static readonly string FixturesDirectory =
        Path.Combine(AppContext.BaseDirectory, "Fixtures");

    private static string FixturePath(string name) =>
        Path.Combine(FixturesDirectory, name + ".graphql");

    private static string Load(string name) =>
        SchemaSources.Normalize(File.ReadAllText(FixturePath(name)));

    private static Task<IReadOnlyList<BreakingChange>> FindBreakingChangesAsync(
        string candidate, string baseline = "approved")
    {
        var artifacts = Path.Combine(AppContext.BaseDirectory, "contract-artifacts", $"fixture-{baseline}-to-{candidate}");
        return InspectorRunner.FindBreakingChangesAsync(FixturePath(baseline), FixturePath(candidate), artifacts);
    }

    // The checked-in approved schema is the contract. Updating the candidate does NOT
    // rewrite the approval automatically; review changes before updating the snapshot.
    [TestMethod]
    public void CurrentSchema_matches_approved_snapshot()
    {
        Assert.AreEqual(Load("approved"), Load("current"),
            "The schema snapshot changed. Review compatibility and explicitly update approved.graphql.");
    }

    [TestMethod]
    public async Task CurrentSchema_has_no_breaking_changes()
    {
        var changes = await FindBreakingChangesAsync("current");
        Assert.AreEqual(0, changes.Count,
            "GraphQL Inspector reported a breaking change in the current schema.");
    }

    [TestMethod]
    public async Task AdditiveSchema_is_accepted()
    {
        var changes = await FindBreakingChangesAsync("additive");
        Assert.AreEqual(0, changes.Count,
            "Adding an optional field should not be breaking.");
    }

    [TestMethod]
    public async Task RemovedField_is_rejected()
    {
        var changes = await FindBreakingChangesAsync("breaking");
        Assert.IsTrue(changes.Count > 0,
            "Removing User.name should be classified as breaking.");
    }

    [TestMethod]
    public async Task Breaking_changes_produce_structured_report()
    {
        var changes = await FindBreakingChangesAsync("breaking");
        Assert.IsTrue(changes.Count > 0, "Removing a field must produce breaking changes.");
        Assert.IsTrue(changes.Any(change =>
            change.Message.Contains("name", StringComparison.OrdinalIgnoreCase)));
        Assert.IsTrue(changes.All(change => BreakingApprovalStore.IsValidFingerprint(change.Fingerprint)));
    }
}
