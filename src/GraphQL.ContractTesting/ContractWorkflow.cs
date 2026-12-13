using DiffEngine;

namespace GraphQL.ContractTesting;

public sealed record BreakingCheckResult(
    string CurrentSchemaPath,
    IReadOnlyList<BreakingChange> BreakingChanges,
    IReadOnlyList<BreakingChange> UnapprovedChanges,
    string? ReceivedApprovalPath);

public sealed record SchemaSyncResult(
    bool InSync,
    string ApprovedPath,
    string? ReceivedPath,
    string? DiffSummary = null);

public static class ContractWorkflow
{
    public static async Task<BreakingCheckResult> CheckBreakingChangesAsync(
        GraphQLContractSettings settings, string currentSchemaSdl)
    {
        if (string.IsNullOrWhiteSpace(currentSchemaSdl))
            throw new ArgumentException("Current GraphQL schema SDL must not be empty.", nameof(currentSchemaSdl));

        var artifacts = settings.ResolveArtifactsFullPath();
        Directory.CreateDirectory(artifacts);

        var receivedPath = settings.ResolveReceivedBreakingFullPath();
        var approvedPath = settings.ResolveApprovedBreakingFullPath();

        // Delete stale received file even if a subsequent Git/Inspector step fails.
        if (File.Exists(receivedPath))
            File.Delete(receivedPath);

        var current = settings.ResolveCurrentSchemaFullPath();
        await SchemaSources.WriteNormalizedLfAsync(current, currentSchemaSdl);

        var baseline = Path.Combine(artifacts, "baseline-reference.graphql");
        await SchemaSources.WriteNormalizedLfAsync(
            baseline, await SchemaSources.ReadBaselineReferenceAsync(settings));

        var changes = await InspectorRunner.FindBreakingChangesAsync(
            baseline, current, artifacts, settings.InspectorImage);

        var approvals = BreakingApprovalStore.Load(settings);
        var unapproved = BreakingApprovalStore.NotApproved(changes, approvals);

        if (unapproved.Count > 0)
        {
            var receivedDocument = BreakingApprovalStore.BuildReceivedDocument(
                approvals, unapproved, DateTimeOffset.UtcNow);
            Directory.CreateDirectory(Path.GetDirectoryName(receivedPath)!);
            await File.WriteAllTextAsync(
                receivedPath, BreakingApprovalStore.Serialize(receivedDocument), ContractJson.Utf8NoBom);
            await TryLaunchDiffAsync(settings, receivedPath, approvedPath);
        }

        return new BreakingCheckResult(
            current, changes, unapproved, unapproved.Count > 0 ? receivedPath : null);
    }

    public static async Task<SchemaSyncResult> CheckSchemaSyncAsync(
        GraphQLContractSettings settings, string currentSchemaSdl)
    {
        if (string.IsNullOrWhiteSpace(currentSchemaSdl))
            throw new ArgumentException("Current GraphQL schema SDL must not be empty.", nameof(currentSchemaSdl));

        var approvedPath = settings.ResolveApprovedSchemaFullPath();
        var receivedPath = settings.ResolveReceivedSchemaFullPath();

        if (File.Exists(receivedPath))
            File.Delete(receivedPath);

        if (IsSnapshotInSync(settings, currentSchemaSdl))
            return new SchemaSyncResult(true, approvedPath, null);

        var approvedContent = File.Exists(approvedPath)
            ? await File.ReadAllTextAsync(approvedPath)
            : null;
        await SchemaSources.WriteNormalizedLfAsync(receivedPath, currentSchemaSdl);
        await TryLaunchDiffAsync(settings, receivedPath, approvedPath);

        return new SchemaSyncResult(false, approvedPath, receivedPath, FormatSchemaDiff(approvedContent, currentSchemaSdl));
    }

    public static bool IsSnapshotInSync(GraphQLContractSettings settings, string currentSchemaSdl)
    {
        var approvedPath = settings.ResolveApprovedSchemaFullPath();
        if (!File.Exists(approvedPath) || string.IsNullOrWhiteSpace(currentSchemaSdl))
            return false;

        return SchemaSources.Normalize(File.ReadAllText(approvedPath)) ==
               SchemaSources.Normalize(currentSchemaSdl);
    }

    internal static string FormatSchemaDiff(string? approvedContent, string currentContent)
    {
        if (approvedContent is null)
            return "  (verified schema file does not exist yet)";

        var oldLines = SchemaSources.Normalize(approvedContent).Split('\n');
        var newLines = SchemaSources.Normalize(currentContent).Split('\n');
        var oldSet = new HashSet<string>(oldLines, StringComparer.Ordinal);
        var newSet = new HashSet<string>(newLines, StringComparer.Ordinal);

        var diffLines = new List<string>();
        foreach (var line in oldLines)
        {
            if (!newSet.Contains(line))
                diffLines.Add("  - " + line);
        }

        foreach (var line in newLines)
        {
            if (!oldSet.Contains(line))
                diffLines.Add("  + " + line);
        }

        return diffLines.Count > 0
            ? string.Join(Environment.NewLine, diffLines)
            : "  (line ordering or whitespace differs)";
    }

    private static async Task TryLaunchDiffAsync(
        GraphQLContractSettings settings, string receivedPath, string verifiedPath)
    {
        if (!settings.LaunchDiffTool || DiffRunner.Disabled || BuildServerDetector.Detected)
            return;

        try
        {
            await DiffRunner.LaunchAsync(receivedPath, verifiedPath);
        }
        catch
        {
            // Never mask a contract failure if no local diff tool is installed.
        }
    }
}
