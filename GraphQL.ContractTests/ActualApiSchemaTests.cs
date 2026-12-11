using GraphQL.ContractCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace GraphQL.ContractTests;

[TestClass]
public sealed class ActualApiSchemaTests
{
    private static readonly string Root = ContractPaths.FindRepositoryRoot(AppContext.BaseDirectory);

    [ClassInitialize]
    public static async Task InitializeAsync(TestContext context) =>
        await SchemaExportSetup.ExportCurrentSchemaAsync();

    [TestMethod]
    public void Executable_HotChocolate_schema_is_exported()
    {
        var path = ContractPaths.CurrentSchema(Root);
        Assert.IsTrue(File.Exists(path), "The live Hot Chocolate schema must be exported by ClassInitialize.");
        Assert.IsFalse(string.IsNullOrWhiteSpace(File.ReadAllText(path)));
    }

    [TestMethod]
    public async Task Executable_HotChocolate_schema_has_no_unapproved_breaking_changes()
    {
        // Reads the reference schema from origin/main via 'git show', never from this branch.
        var result = await ContractWorkflow.CheckAsync(Root, exportCurrent: false);
        if (result.UnapprovedChanges.Count != 0)
        {
            Assert.Fail($"{result.UnapprovedChanges.Count} unapproved breaking GraphQL change(s). " +
                        $"Review {result.ReceivedReportPath}, approve specific fingerprints, then rerun dotnet test.\n" +
                        await File.ReadAllTextAsync(result.ReceivedReportPath!));
        }
    }

    [TestMethod]
    public void Checked_in_schema_matches_executable_schema()
    {
        // Separate synchronization invariant: the next main baseline must reflect the code.
        // The compatibility test above STILL fails only for unapproved breaking changes.
        Assert.IsTrue(ContractWorkflow.IsSnapshotInSync(Root, ContractPaths.CurrentSchema(Root)),
            "The Git-tracked approved-api.graphql is outdated. After compatibility checks pass, " +
            "run: dotnet run --project GraphQL.SchemaApproval -- update-schema and commit the SDL diff.");
    }
}
