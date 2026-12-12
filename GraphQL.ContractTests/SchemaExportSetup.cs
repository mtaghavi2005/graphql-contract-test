using GraphQL.ContractTests.Contract;

namespace GraphQL.ContractTests;

public static class SchemaExportSetup
{
    // Called from MSTest [ClassInitialize], not [AssemblyInitialize].
    public static Task<string> ExportCurrentSchemaAsync() =>
        SchemaSources.ExportCurrentAsync(ContractPaths.FindRepositoryRoot(AppContext.BaseDirectory));
}
