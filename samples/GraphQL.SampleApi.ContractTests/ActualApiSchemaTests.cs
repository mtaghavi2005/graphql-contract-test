using GraphQL.ContractTesting;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace GraphQL.SampleApi.ContractTests;

[TestClass]
public sealed class ActualApiSchemaTests
{
    private static readonly GraphQLContractSettings Settings = GraphQLContractSettings.Load();

    [ClassInitialize]
    public static async Task InitializeAsync(TestContext context) =>
        await SchemaExportSetup.ExportCurrentSchemaAsync(Settings);

    [TestMethod]
    public void Executable_HotChocolate_schema_is_exported()
    {
        var path = Settings.ResolveCurrentSchemaFullPath();
        Assert.IsTrue(File.Exists(path), "The live Hot Chocolate schema must be exported by ClassInitialize.");
        Assert.IsFalse(string.IsNullOrWhiteSpace(File.ReadAllText(path)));
    }

    [TestMethod]
    public async Task Executable_HotChocolate_schema_has_no_unapproved_breaking_changes()
    {
        // Reads the reference schema from the configured Git baseline ref, never from this branch.
        var result = await ContractWorkflow.CheckBreakingChangesAsync(Settings, exportCurrent: false);
        if (result.UnapprovedChanges.Count != 0)
        {
            var summary = string.Join(Environment.NewLine,
                result.UnapprovedChanges.Select(c => $"  - {c.Fingerprint}  {c.Path}: {c.Message}"));

            Assert.Fail(
                $"{result.UnapprovedChanges.Count} unapproved breaking GraphQL change(s):{Environment.NewLine}" +
                $"{summary}{Environment.NewLine}{Environment.NewLine}" +
                $"Received: {result.ReceivedApprovalPath}{Environment.NewLine}" +
                $"Verified: {Settings.ResolveApprovedBreakingFullPath()}{Environment.NewLine}{Environment.NewLine}" +
                "To approve intentionally, replace each 'TODO:' reason in the received file, " +
                "accept it over the verified file (e.g. via your IDE diff tool), and rerun dotnet test.");
        }
    }

    [TestMethod]
    public async Task Checked_in_schema_matches_executable_schema()
    {
        // Separate synchronization invariant: the next baseline must reflect the code.
        // The compatibility test above STILL compares against the Git baseline ref.
        var sync = await ContractWorkflow.CheckSchemaSyncAsync(Settings);
        if (!sync.InSync)
        {
            Assert.Fail(
                $"The Git-tracked schema does not match the executable Hot Chocolate schema.{Environment.NewLine}" +
                $"Changes:{Environment.NewLine}{sync.DiffSummary}{Environment.NewLine}{Environment.NewLine}" +
                $"Received: {sync.ReceivedPath}{Environment.NewLine}" +
                $"Verified: {sync.ApprovedPath}{Environment.NewLine}{Environment.NewLine}" +
                "Hint: Review the SDL diff above (or in your diff tool), copy/accept the received file over " +
                "the verified file to update the next baseline, and rerun dotnet test.");
        }
    }
}
