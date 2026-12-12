using System.Text.Json;
using GraphQL.ContractTesting;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace GraphQL.ContractTesting.Tests;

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
            var settings = new GraphQLContractSettings
            {
                RepositoryRoot = tempRoot,
                ApprovedSchemaPath = "Schemas/approved-api.graphql"
            };
            var approved = settings.ResolveApprovedSchemaFullPath();
            var current = Path.Combine(tempRoot, "current.graphql");
            Directory.CreateDirectory(Path.GetDirectoryName(approved)!);

            File.WriteAllText(current, "type Query {\n  hello: String!\n}\n", ContractJson.Utf8NoBom);
            Assert.IsFalse(ContractWorkflow.IsSnapshotInSync(settings, current));

            File.WriteAllText(approved, "type Query {\r\n  hello: String!\r\n}\r\n", ContractJson.Utf8NoBom);
            Assert.IsTrue(ContractWorkflow.IsSnapshotInSync(settings, current));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [TestMethod]
    public async Task Settings_prefer_appsettings_then_csproj_metadata_then_env_var_then_defaults()
    {
        var repoRoot = ContractPaths.FindRepositoryRoot(AppContext.BaseDirectory);
        var tempConfigDir = Path.Combine(Path.GetTempPath(), $"settings-{Guid.NewGuid():N}");
        var prevBaseRef = Environment.GetEnvironmentVariable(GraphQLContractSettings.BaseRefEnvironmentVariable);
        var prevDiff = Environment.GetEnvironmentVariable(GraphQLContractSettings.LaunchDiffToolEnvironmentVariable);
        try
        {
            Directory.CreateDirectory(tempConfigDir);
            var appSettingsPath = Path.Combine(tempConfigDir, "appsettings.json");
            var csprojMetadata = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["BaseRef"] = "refs/remotes/origin/from-csproj",
                ["LaunchDiffTool"] = "false",
                ["ApiProjectPath"] = "Api/FromCsproj.csproj"
            };
            Environment.SetEnvironmentVariable(GraphQLContractSettings.BaseRefEnvironmentVariable, "refs/remotes/origin/from-env");
            Environment.SetEnvironmentVariable(GraphQLContractSettings.LaunchDiffToolEnvironmentVariable, "true");

            // 1. appsettings.json wins over .csproj metadata and env var.
            File.WriteAllText(appSettingsPath, """
                {
                  "GraphQLContract": {
                    "ApiProjectPath": "Api/MyApi.csproj",
                    "ApprovedSchemaPath": "Tests/approved.graphql",
                    "ApprovedBreakingPath": "Tests/approved-breaking.json",
                    "BaseRef": "refs/remotes/origin/master",
                    "LaunchDiffTool": true
                  }
                }
                """, ContractJson.Utf8NoBom);
            var fromFile = GraphQLContractSettings.LoadCore(tempConfigDir, repoRoot, csprojMetadata);
            Assert.AreEqual("refs/remotes/origin/master", await SchemaSources.ResolveBaseRefAsync(fromFile));
            Assert.IsTrue(fromFile.LaunchDiffTool);
            Assert.AreEqual("Api/MyApi.csproj", fromFile.ApiProjectPath);

            // 2. Missing/empty appsettings values fall through to .csproj metadata (over env var).
            File.WriteAllText(appSettingsPath, """{"GraphQLContract":{"BaseRef":""}}""", ContractJson.Utf8NoBom);
            var fromCsproj = GraphQLContractSettings.LoadCore(tempConfigDir, repoRoot, csprojMetadata);
            Assert.AreEqual("refs/remotes/origin/from-csproj", await SchemaSources.ResolveBaseRefAsync(fromCsproj));
            Assert.IsFalse(fromCsproj.LaunchDiffTool);
            Assert.AreEqual("Api/FromCsproj.csproj", fromCsproj.ApiProjectPath);

            // 3. Empty appsettings + no .csproj metadata falls through to env var.
            var emptyMetadata = new Dictionary<string, string>();
            var fromEnv = GraphQLContractSettings.LoadCore(tempConfigDir, repoRoot, emptyMetadata);
            Assert.AreEqual("refs/remotes/origin/from-env", await SchemaSources.ResolveBaseRefAsync(fromEnv));
            Assert.IsTrue(fromEnv.LaunchDiffTool);

            // 4. Unset env var falls through to Git default (origin/main in this repo) and LaunchDiffTool = true.
            Environment.SetEnvironmentVariable(GraphQLContractSettings.BaseRefEnvironmentVariable, null);
            Environment.SetEnvironmentVariable(GraphQLContractSettings.LaunchDiffToolEnvironmentVariable, null);
            var fromDefaults = GraphQLContractSettings.LoadCore(tempConfigDir, repoRoot, emptyMetadata);
            Assert.AreEqual("refs/remotes/origin/main", await SchemaSources.ResolveBaseRefAsync(fromDefaults));
            Assert.IsTrue(fromDefaults.LaunchDiffTool);
        }
        finally
        {
            Environment.SetEnvironmentVariable(GraphQLContractSettings.BaseRefEnvironmentVariable, prevBaseRef);
            Environment.SetEnvironmentVariable(GraphQLContractSettings.LaunchDiffToolEnvironmentVariable, prevDiff);
            if (Directory.Exists(tempConfigDir))
                Directory.Delete(tempConfigDir, recursive: true);
        }
    }

    [TestMethod]
    public async Task Inspector_detects_removed_field_using_structured_metadata()
    {
        var schemas = SchemaContractTests.FixturesDirectory;
        var artifacts = Path.Combine(AppContext.BaseDirectory, "contract-artifacts", "fixture-breaking");

        var changes = await InspectorRunner.FindBreakingChangesAsync(
            Path.Combine(schemas, "approved.graphql"),
            Path.Combine(schemas, "breaking.graphql"),
            artifacts);

        Assert.IsTrue(changes.Any(x => x.Path.Contains("User.name", StringComparison.Ordinal)));
        Assert.IsTrue(changes.All(x => BreakingApprovalStore.IsValidFingerprint(x.Fingerprint)));
    }

    [TestMethod]
    public async Task Inspector_accepts_additive_changes_without_breaking_changes()
    {
        var schemas = SchemaContractTests.FixturesDirectory;
        var artifacts = Path.Combine(AppContext.BaseDirectory, "contract-artifacts", "fixture-additive");

        var changes = await InspectorRunner.FindBreakingChangesAsync(
            Path.Combine(schemas, "approved.graphql"),
            Path.Combine(schemas, "additive.graphql"),
            artifacts);

        Assert.AreEqual(0, changes.Count);
    }

    [TestMethod]
    public void ParseRenamedPath_returns_previous_path_for_moved_schema()
    {
        var diff = "R100\0GraphQL.ContractTests/Schemas/approved-api.graphql\0tests/GraphQL.ContractTests/Schemas/approved-api.graphql\0";
        Assert.AreEqual(
            "GraphQL.ContractTests/Schemas/approved-api.graphql",
            SchemaSources.ParseRenamedPath(diff, "tests/GraphQL.ContractTests/Schemas/approved-api.graphql"));
        Assert.IsNull(
            SchemaSources.ParseRenamedPath(diff, "tests/GraphQL.ContractTests/Schemas/other.graphql"));
    }

    [TestMethod]
    public void BuildTransitive_targets_forward_msbuild_properties_to_AssemblyMetadata()
    {
        var settings = GraphQLContractSettings.Load();
        Assert.AreEqual("artifacts/from-msbuild-targets", settings.ArtifactsPath);
    }
}
