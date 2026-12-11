using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace GraphQL.ContractTests;

[TestClass]
public sealed class ActualApiSchemaTests
{
    [ClassInitialize]
    public static Task InitializeAsync(TestContext context) =>
        SchemaExportSetup.ExportCurrentSchemaAsync();

    [TestMethod]
    public void Executable_HotChocolate_schema_is_exported()
    {
        var path = Path.Combine(SchemaContractTests.SchemaDirectory, "current-api.graphql");
        Assert.IsTrue(File.Exists(path), "The Hot Chocolate schema must be exported before compatibility checks.");
        Assert.IsFalse(string.IsNullOrWhiteSpace(File.ReadAllText(path)));
    }

    [TestMethod]
    public async Task Executable_HotChocolate_schema_has_no_breaking_changes()
    {
        // Independent, Git-tracked published baseline; manual snapshot approval must not change this.
        var report = await InspectorBreakingReport.GenerateAsync("current-api", "baseline-api");
        if (report is not null)
        {
            Assert.Fail("Breaking GraphQL changes were found. Report: " + report +
                        Environment.NewLine + await File.ReadAllTextAsync(report));
        }
    }
}
