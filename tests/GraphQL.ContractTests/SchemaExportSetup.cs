using GraphQL.ContractTesting;

namespace GraphQL.ContractTests;

public static class SchemaExportSetup
{
    // Called from MSTest [ClassInitialize], not [AssemblyInitialize].
    public static Task<string> ExportCurrentSchemaAsync(GraphQLContractSettings settings) =>
        SchemaSources.ExportCurrentAsync(settings);
}
