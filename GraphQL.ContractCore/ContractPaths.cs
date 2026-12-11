namespace GraphQL.ContractCore;

public static class ContractPaths
{
    public const string ReferencePath = "GraphQL.ContractTests/Schemas/approved-api.graphql";

    public static string FindRepositoryRoot(string start)
    {
        for (var directory = new DirectoryInfo(start); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "GraphQL.SampleApi", "GraphQL.SampleApi.csproj")) &&
                File.Exists(Path.Combine(directory.FullName, "GraphQL.ContractTests", "GraphQL.ContractTests.csproj")))
                return directory.FullName;
        }

        throw new DirectoryNotFoundException("Cannot locate the repository containing the GraphQL sample and contract tests.");
    }

    public static string Artifacts(string root) => Path.Combine(root, "GraphQL.ContractTests", "bin", "contract-artifacts");
    public static string CurrentSchema(string root) => Path.Combine(Artifacts(root), "current-api.graphql");
    public static string ReferenceSchema(string root) => Path.Combine(root, "GraphQL.ContractTests", "Schemas", "approved-api.graphql");
    public static string Approvals(string root) => Path.Combine(root, "GraphQL.ContractTests", "Approvals", "approved-breaking.json");
    public static string InspectorCallback(string root) => Path.Combine(root, "GraphQL.ContractTests", "Inspector", "structured-breaking.cjs");
    public static string ReceivedReport(string root) => Path.Combine(Artifacts(root), "Reports", "breaking-changes.received.json");
}
