namespace GraphQL.ContractTests.Contract;

public static class SchemaSources
{
    public const string MainReference = "refs/remotes/origin/main";

    public static async Task<string> ExportCurrentAsync(string root)
    {
        var output = ContractPaths.CurrentSchema(root);
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        if (File.Exists(output))
            File.Delete(output);

        await ExternalProcess.ExecuteAsync(
            "dotnet", root,
            "run", "--project", Path.Combine(root, "GraphQL.SampleApi", "GraphQL.SampleApi.csproj"),
            "--no-launch-profile", "--", "schema", "export", "--output", output);

        if (!File.Exists(output) || new FileInfo(output).Length == 0)
            throw new InvalidOperationException("Hot Chocolate schema export did not create a nonempty SDL file.");

        return output;
    }

    // Always use the remote-tracking main ref, NOT the editable working-tree snapshot.
    // CI must fetch origin/main explicitly. A missing ref fails closed.
    public static async Task<string> ReadMainReferenceAsync(string root)
    {
        try
        {
            var schema = await ExternalProcess.ExecuteAsync(
                "git", root, "show", $"{MainReference}:{ContractPaths.ReferencePath}");
            if (string.IsNullOrWhiteSpace(schema))
                throw new InvalidOperationException("The main-branch schema reference is empty.");
            return schema;
        }
        catch (InvalidOperationException exception)
        {
            throw new InvalidOperationException(
                "Cannot read the approved schema from origin/main. Fetch origin/main before running " +
                "contract tests (git fetch origin +refs/heads/main:refs/remotes/origin/main). " +
                "No fallback to a feature-branch schema is allowed.", exception);
        }
    }

    public static string Normalize(string s) => s.Replace("\r\n", "\n").Trim();

    public static async Task WriteNormalizedLfAsync(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var normalized = content.Replace("\r\n", "\n").TrimEnd('\n') + "\n";
        await File.WriteAllTextAsync(path, normalized, ContractJson.Utf8NoBom);
    }
}
