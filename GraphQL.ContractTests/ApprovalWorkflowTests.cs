using System.Text.Json;
using GraphQL.ContractTests.Contract;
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
    public void BuildReceivedDocument_merges_existing_and_deduplicates_unapproved_changes()
    {
        using var meta = JsonDocument.Parse("""{"removedFieldName":"name","typeName":"User"}""");
        var existingTime = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var now = new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero);
        var existing = new ApprovalDocument
        {
            ApprovedBreakingChanges =
            [
                new ApprovedBreakingChange
                {
                    Fingerprint = "sha256:" + new string('a', 64),
                    Type = "FIELD_REMOVED",
                    Path = "Book.old",
                    Reason = "Already reviewed",
                    ApprovedAt = existingTime
                }
            ]
        };
        var duplicateA = new BreakingChange { Type = "FIELD_REMOVED", Path = "User.name", Message = "Removed", Meta = meta.RootElement.Clone() };
        var duplicateB = new BreakingChange { Type = "FIELD_REMOVED", Path = "User.name", Message = "Removed", Meta = meta.RootElement.Clone() };

        var received = BreakingApprovalStore.BuildReceivedDocument(existing, [duplicateA, duplicateB], now);

        Assert.HasCount(2, received.ApprovedBreakingChanges);
        Assert.AreEqual("Already reviewed", received.ApprovedBreakingChanges[0].Reason);
        Assert.AreEqual(duplicateA.Fingerprint, received.ApprovedBreakingChanges[1].Fingerprint);
        Assert.AreEqual(BreakingApprovalStore.DefaultTodoReason, received.ApprovedBreakingChanges[1].Reason);
        Assert.AreEqual(now, received.ApprovedBreakingChanges[1].ApprovedAt);
    }

    [TestMethod]
    [DataRow("""{"formatVersion":1,"approvedBreakingChanges":null}""", DisplayName = "Null array")]
    [DataRow("""{"formatVersion":1,"approvedBreakingChanges":[{"fingerprint":null,"approvedAt":"2026-01-01T00:00:00Z","reason":"ok"}]}""", DisplayName = "Null fingerprint")]
    [DataRow("""{"formatVersion":1,"approvedBreakingChanges":[{"fingerprint":"sha256:AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA","approvedAt":"2026-01-01T00:00:00Z","reason":"ok"}]}""", DisplayName = "Uppercase hex")]
    [DataRow("""{"formatVersion":1,"approvedBreakingChanges":[{"fingerprint":"sha256:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","approvedAt":"2026-01-01T00:00:00Z","reason":"TODO: explain why this breaking change is acceptable"}]}""", DisplayName = "Placeholder TODO reason")]
    [DataRow("""{"formatVersion":1,"approvedBreakingChanges":[{"fingerprint":"sha256:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","approvedAt":"2026-01-01T00:00:00Z","reason":"   "}]}""", DisplayName = "Blank reason")]
    public void LoadFromFile_rejects_malformed_or_unreviewed_approvals(string json)
    {
        var temp = Path.Combine(Path.GetTempPath(), $"approvals-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(temp, json, ContractJson.Utf8NoBom);
            Assert.ThrowsExactly<InvalidDataException>(() => BreakingApprovalStore.LoadFromFile(temp));
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
    }

    [TestMethod]
    public void IsSnapshotInSync_handles_missing_files_and_line_endings()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"sync-{Guid.NewGuid():N}");
        try
        {
            var approved = ContractPaths.ApprovedSchema(tempRoot);
            var current = Path.Combine(tempRoot, "current.graphql");
            Directory.CreateDirectory(Path.GetDirectoryName(approved)!);

            File.WriteAllText(current, "type Query {\n  hello: String!\n}\n", ContractJson.Utf8NoBom);
            Assert.IsFalse(ContractWorkflow.IsSnapshotInSync(tempRoot, current));

            File.WriteAllText(approved, "type Query {\r\n  hello: String!\r\n}\r\n", ContractJson.Utf8NoBom);
            Assert.IsTrue(ContractWorkflow.IsSnapshotInSync(tempRoot, current));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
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
        Assert.IsTrue(changes.All(x => BreakingApprovalStore.IsValidFingerprint(x.Fingerprint)));
    }

    [TestMethod]
    public async Task Inspector_accepts_additive_changes_without_breaking_changes()
    {
        var root = ContractPaths.FindRepositoryRoot(AppContext.BaseDirectory);
        var schemas = SchemaContractTests.SchemaDirectory;
        var artifacts = Path.Combine(ContractPaths.Artifacts(root), "fixture-additive");

        var changes = await InspectorRunner.FindBreakingChangesAsync(
            Path.Combine(schemas, "approved.graphql"),
            Path.Combine(schemas, "additive.graphql"),
            ContractPaths.InspectorCallback(root), artifacts);

        Assert.AreEqual(0, changes.Count);
    }
}
