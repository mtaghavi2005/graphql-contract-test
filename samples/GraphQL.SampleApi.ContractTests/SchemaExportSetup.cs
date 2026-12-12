using GraphQL.ContractTesting;

namespace GraphQL.SampleApi.ContractTests;

public static class SchemaExportSetup
{
    // Called from MSTest [ClassInitialize], not [AssemblyInitialize].
    public static Task<string> ExportCurrentSchemaAsync(GraphQLContractSettings settings) =>
        SchemaSources.ExportCurrentAsync(settings);
}
