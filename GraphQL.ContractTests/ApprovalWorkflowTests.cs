using System.Text.Json;
using GraphQL.ContractCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace GraphQL.ContractTests;

[TestClass]
public sealed class ApprovalWorkflowTests
{
    [TestMethod]
    public void Fingerprint_is_stable_when_Inspector_metadata_property_order_changes()
    {
        using var a = JsonDocument.Parse("""{"typeName":"Book","fieldName":"author","oldFieldType":"String!","newFieldType":"String"}""");
        using var b = JsonDocument.Parse("""{"newFieldType":"String","oldFieldType":"String!","fieldName":"author","typeName":"Book"}""");
        Assert.AreEqual(
            BreakingFingerprint.Calculate("FIELD_TYPE_CHANGED", "Book.author", a.RootElement),
            BreakingFingerprint.Calculate("FIELD_TYPE_CHANGED", "Book.author", b.RootElement));
        Assert.AreNotEqual(
            BreakingFingerprint.Calculate("FIELD_TYPE_CHANGED", "Book.author", a.RootElement),
            BreakingFingerprint.Calculate("FIELD_TYPE_CHANGED", "Book.title", b.RootElement));
    }

    [TestMethod]
    public void Approval_is_specific_to_a_change_fingerprint()
    {
        using var meta = JsonDocument.Parse("""{"removedFieldName":"name","typeName":"User"}""");
        var first = new BreakingChange { Type = "FIELD_REMOVED", Path = "User.name", Meta = meta.RootElement.Clone() };
        var second = new BreakingChange { Type = "FIELD_REMOVED", Path = "User.id", Meta = meta.RootElement.Clone() };
        var approved = new ApprovalDocument
        {
            ApprovedBreakingChanges =
            [
                new ApprovedBreakingChange
                {
                    Fingerprint = first.Fingerprint, Type = first.Type, Path = first.Path,
                    Reason = "Reviewed intentionally", ApprovedAt = DateTimeOffset.UtcNow
                }
            ]
        };
        var missing = BreakingApprovalStore.NotApproved([first, second], approved);
        Assert.HasCount(1, missing);
        Assert.AreEqual(second.Fingerprint, missing[0].Fingerprint);
    }

    [TestMethod]
    public async Task Inspector_detects_removed_field_using_structured_metadata()
    {
        var root = ContractPaths.FindRepositoryRoot(AppContext.BaseDirectory);
        var schemas = SchemaContractTests.SchemaDirectory;
        var artifacts = Path.Combine(ContractPaths.Artifacts(root), "fixture-breaking");

        var changes = await InspectorRunner.FindBreakingChangesAsync(
            Path.Combine(schemas, "approved.graphql"),
            Path.Combine(schemas, "breaking.graphql"),
            ContractPaths.InspectorCallback(root), artifacts);

        Assert.IsTrue(changes.Any(x => x.Path.Contains("User.name", StringComparison.Ordinal)));
        Assert.IsTrue(changes.All(x => x.Fingerprint.StartsWith("sha256:", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task Inspector_accepts_additive_changes_without_breaking_report()
    {
        var root = ContractPaths.FindRepositoryRoot(AppContext.BaseDirectory);
        var schemas = SchemaContractTests.SchemaDirectory;
        var artifacts = Path.Combine(ContractPaths.Artifacts(root), "fixture-additive");

        var changes = await InspectorRunner.FindBreakingChangesAsync(
            Path.Combine(schemas, "approved.graphql"),
            Path.Combine(schemas, "additive.graphql"),
            ContractPaths.InspectorCallback(root), artifacts);

        Assert.AreEqual(0, changes.Count);
        Assert.IsFalse(File.Exists(Path.Combine(artifacts, "Reports", "inspector-result.json")));
    }
}
