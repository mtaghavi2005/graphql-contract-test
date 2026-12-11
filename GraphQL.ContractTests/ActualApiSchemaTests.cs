using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace GraphQL.ContractTests;

[TestClass]
public sealed class ActualApiSchemaTests
{
    [ClassInitialize]
    public static Task InitializeAsync(TestContext context) =>
        SchemaExportSetup.ExportCurrentSchemaAsync();

    private static string Read(string name) =>
        File.ReadAllText(Path.Combine(SchemaContractTests.SchemaDirectory, name + ".graphql"))
            .Replace("\r\n", "\n").Trim();

    [TestMethod]
    public void Executable_HotChocolate_schema_matches_approved_snapshot()
    {
        Assert.AreEqual(Read("approved-api"), Read("current-api"),
            "The live Hot Chocolate schema differs from the Git-approved SDL. Review the diff, run the compatibility check and explicitly approve the new SDL.");
    }

    [TestMethod]
    public async Task Executable_HotChocolate_schema_has_no_breaking_changes()
    {
        var exit = await SchemaContractTests.InspectorExitCodeAsync("current-api", "approved-api");
        Assert.AreEqual(0L, exit, "Inspector found a breaking change compared to the last approved API SDL.");
    }
}
