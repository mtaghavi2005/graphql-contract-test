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
        var exit = await SchemaContractTests.InspectorExitCodeAsync("current-api", "baseline-api");
        Assert.AreEqual(0L, exit,
            "The live GraphQL schema contains breaking changes compared to baseline-api.graphql. " +
            "Approving a snapshot does not waive compatibility.");
    }
}
