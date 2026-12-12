namespace GraphQL.ContractTests.Contract;

public static class ContractPaths
{
    /// <summary>
    /// Walks upward from <paramref name="start"/> until it finds a Git repository root
    /// (<c>.git</c> directory or worktree/submodule <c>.git</c> file).
    /// </summary>
    public static string FindRepositoryRoot(string start)
    {
        for (var directory = new DirectoryInfo(start); directory is not null; directory = directory.Parent)
        {
            var gitPath = Path.Combine(directory.FullName, ".git");
            if (Directory.Exists(gitPath) || File.Exists(gitPath))
                return directory.FullName;
        }

        throw new DirectoryNotFoundException(
            $"Cannot locate a Git repository root starting from '{start}'.");
    }

    /// <summary>
    /// Derives the Verify-style received file path from a verified file path
    /// (e.g. <c>approved-api.graphql</c> -&gt; <c>approved-api.received.graphql</c>).
    /// </summary>
    public static string ToReceivedPath(string verifiedPath)
    {
        var directory = Path.GetDirectoryName(verifiedPath) ?? "";
        var name = Path.GetFileNameWithoutExtension(verifiedPath);
        var extension = Path.GetExtension(verifiedPath);
        return Path.Combine(directory, $"{name}.received{extension}");
    }
}
