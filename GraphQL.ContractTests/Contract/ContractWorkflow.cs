using DiffEngine;

namespace GraphQL.ContractTests.Contract;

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
        GraphQLContractSettings settings, bool exportCurrent = true)
    {
        var artifacts = settings.ResolveArtifactsFullPath();
        Directory.CreateDirectory(artifacts);

        var receivedPath = settings.ResolveReceivedBreakingFullPath();
        var approvedPath = settings.ResolveApprovedBreakingFullPath();

        // Delete stale received file even if a subsequent Git/export/Inspector step fails.
        if (File.Exists(receivedPath))
            File.Delete(receivedPath);

        var current = exportCurrent
            ? await SchemaSources.ExportCurrentAsync(settings)
            : settings.ResolveCurrentSchemaFullPath();

        if (!File.Exists(current))
            throw new FileNotFoundException("Current schema has not been generated.", current);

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
        GraphQLContractSettings settings, string? currentSchemaPath = null)
    {
        var current = currentSchemaPath ?? settings.ResolveCurrentSchemaFullPath();
        var approvedPath = settings.ResolveApprovedSchemaFullPath();
        var receivedPath = settings.ResolveReceivedSchemaFullPath();

        if (File.Exists(receivedPath))
            File.Delete(receivedPath);

        if (IsSnapshotInSync(settings, current))
            return new SchemaSyncResult(true, approvedPath, null);

        var currentContent = await File.ReadAllTextAsync(current);
        var approvedContent = File.Exists(approvedPath)
            ? await File.ReadAllTextAsync(approvedPath)
            : null;
        await SchemaSources.WriteNormalizedLfAsync(receivedPath, currentContent);
        await TryLaunchDiffAsync(settings, receivedPath, approvedPath);

        return new SchemaSyncResult(false, approvedPath, receivedPath, FormatSchemaDiff(approvedContent, currentContent));
    }

    public static bool IsSnapshotInSync(GraphQLContractSettings settings, string? currentSchemaPath = null)
    {
        var approvedPath = settings.ResolveApprovedSchemaFullPath();
        var current = currentSchemaPath ?? settings.ResolveCurrentSchemaFullPath();
        if (!File.Exists(approvedPath) || !File.Exists(current))
            return false;

        return SchemaSources.Normalize(File.ReadAllText(approvedPath)) ==
               SchemaSources.Normalize(File.ReadAllText(current));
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
