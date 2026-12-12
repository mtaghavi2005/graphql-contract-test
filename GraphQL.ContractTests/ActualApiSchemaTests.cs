using GraphQL.ContractTests.Contract;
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
        var result = await ContractWorkflow.CheckBreakingChangesAsync(Root, exportCurrent: false);
        if (result.UnapprovedChanges.Count != 0)
        {
            var summary = string.Join(Environment.NewLine,
                result.UnapprovedChanges.Select(c => $"  - {c.Fingerprint}  {c.Path}: {c.Message}"));

            Assert.Fail(
                $"{result.UnapprovedChanges.Count} unapproved breaking GraphQL change(s):{Environment.NewLine}" +
                $"{summary}{Environment.NewLine}{Environment.NewLine}" +
                $"Received: {result.ReceivedApprovalPath}{Environment.NewLine}" +
                $"Verified: {ContractPaths.ApprovedBreaking(Root)}{Environment.NewLine}{Environment.NewLine}" +
                "To approve intentionally, replace each 'TODO:' reason in the received file, " +
                "accept it over the verified file (e.g. via your IDE diff tool), and rerun dotnet test.");
        }
    }

    [TestMethod]
    public async Task Checked_in_schema_matches_executable_schema()
    {
        // Separate synchronization invariant: the next main baseline must reflect the code.
        // The compatibility test above STILL compares against origin/main.
        var sync = await ContractWorkflow.CheckSchemaSyncAsync(Root, ContractPaths.CurrentSchema(Root));
        if (!sync.InSync)
        {
            Assert.Fail(
                $"The Git-tracked schema does not match the executable Hot Chocolate schema.{Environment.NewLine}" +
                $"Received: {sync.ReceivedPath}{Environment.NewLine}" +
                $"Verified: {sync.ApprovedPath}{Environment.NewLine}{Environment.NewLine}" +
                "Review the SDL diff, accept the received file over the verified file, and rerun dotnet test.");
        }
    }
}
