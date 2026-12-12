namespace GraphQL.ContractTesting;

public static class SchemaSources
{
    private static readonly string[] DefaultCandidateRefs =
    [
        "refs/remotes/origin/main",
        "refs/remotes/origin/master"
    ];

    public static async Task<string> ExportCurrentAsync(GraphQLContractSettings settings)
    {
        var output = settings.ResolveCurrentSchemaFullPath();
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        if (File.Exists(output))
            File.Delete(output);

        await ExternalProcess.ExecuteAsync(
            "dotnet", settings.RepositoryRoot,
            "run", "--project", settings.ResolveApiProjectFullPath(),
            "--no-launch-profile", "--", "schema", "export", "--output", output);

        if (!File.Exists(output) || new FileInfo(output).Length == 0)
            throw new InvalidOperationException("Hot Chocolate schema export did not create a nonempty SDL file.");

        return output;
    }

    /// <summary>
    /// Resolves the remote-tracking baseline ref in order:
    /// 1. <see cref="GraphQLContractSettings.BaseRef"/> (loaded from appsettings.json, then GRAPHQL_CONTRACT_BASE_REF)
    /// 2. <c>refs/remotes/origin/HEAD</c> (remote default branch, e.g. main or master)
    /// 3. First existing ref among <c>refs/remotes/origin/main</c>, <c>refs/remotes/origin/master</c>
    /// </summary>
    public static async Task<string> ResolveBaseRefAsync(GraphQLContractSettings settings)
    {
        if (!string.IsNullOrWhiteSpace(settings.BaseRef))
            return settings.BaseRef.Trim();

        var originHead = await TryExecuteGitAsync(
            settings.RepositoryRoot, "symbolic-ref", "--quiet", "refs/remotes/origin/HEAD");
        if (!string.IsNullOrWhiteSpace(originHead))
            return originHead.Trim();

        foreach (var candidate in DefaultCandidateRefs)
        {
            if (await TryExecuteGitAsync(settings.RepositoryRoot, "rev-parse", "--verify", "--quiet", candidate) is not null)
                return candidate;
        }

        throw new InvalidOperationException(
            $"Cannot resolve a baseline Git ref. Configure {GraphQLContractSettings.SectionName}:BaseRef in appsettings.json, " +
            $"set {GraphQLContractSettings.BaseRefEnvironmentVariable} (e.g. refs/remotes/origin/main or refs/remotes/origin/master), " +
            "or fetch the remote default branch before running contract tests. " +
            "No fallback to a feature-branch schema is allowed.");
    }

    // Always use a Git baseline ref (main/master/configured), NOT the editable working-tree snapshot.
    // CI must fetch the target branch explicitly. A missing ref fails closed.
    public static async Task<string> ReadBaselineReferenceAsync(GraphQLContractSettings settings)
    {
        var resolvedRef = await ResolveBaseRefAsync(settings);
        var gitPath = settings.ResolveApprovedSchemaGitPath();

        var schema = await TryExecuteGitAsync(settings.RepositoryRoot, "show", $"{resolvedRef}:{gitPath}");
        if (schema is null)
        {
            var previousPath = await TryFindRenamedBaselinePathAsync(settings.RepositoryRoot, resolvedRef, gitPath);
            if (previousPath is not null)
                schema = await TryExecuteGitAsync(settings.RepositoryRoot, "show", $"{resolvedRef}:{previousPath}");
        }

        if (schema is null)
        {
            throw new InvalidOperationException(
                $"Cannot read the approved schema from '{resolvedRef}:{gitPath}'. Fetch the target branch before running " +
                $"contract tests, or configure {GraphQLContractSettings.SectionName}:BaseRef in appsettings.json / " +
                $"{GraphQLContractSettings.BaseRefEnvironmentVariable}. " +
                "No fallback to a feature-branch schema is allowed.");
        }

        if (string.IsNullOrWhiteSpace(schema))
            throw new InvalidOperationException($"The baseline schema reference at '{resolvedRef}:{gitPath}' is empty.");

        return schema;
    }

    internal static async Task<string?> TryFindRenamedBaselinePathAsync(
        string repositoryRoot, string resolvedRef, string currentGitPath)
    {
        var diff = await TryExecuteGitAsync(
            repositoryRoot, "diff", "--find-renames", "--diff-filter=R", "--name-status", "-z", resolvedRef);
        if (string.IsNullOrEmpty(diff))
            return null;

        return ParseRenamedPath(diff, currentGitPath);
    }

    internal static string? ParseRenamedPath(string nullSeparatedNameStatus, string currentGitPath)
    {
        var normalizedTarget = currentGitPath.Replace('\\', '/').TrimStart('/');
        var tokens = nullSeparatedNameStatus.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i + 2 < tokens.Length; i += 3)
        {
            var status = tokens[i];
            if (!status.StartsWith('R'))
                continue;

            var oldPath = tokens[i + 1].Replace('\\', '/').TrimStart('/');
            var newPath = tokens[i + 2].Replace('\\', '/').TrimStart('/');
            if (string.Equals(newPath, normalizedTarget, StringComparison.Ordinal))
                return oldPath;
        }

        return null;
    }

    public static string Normalize(string s) => s.Replace("\r\n", "\n").Trim();

    public static async Task WriteNormalizedLfAsync(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var normalized = content.Replace("\r\n", "\n").TrimEnd('\n') + "\n";
        await File.WriteAllTextAsync(path, normalized, ContractJson.Utf8NoBom);
    }

    private static async Task<string?> TryExecuteGitAsync(string root, params string[] arguments)
    {
        try
        {
            return await ExternalProcess.ExecuteAsync("git", root, arguments);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
