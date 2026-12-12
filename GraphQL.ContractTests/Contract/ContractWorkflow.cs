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
    string? ReceivedPath);

public static class ContractWorkflow
{
    public static async Task<BreakingCheckResult> CheckBreakingChangesAsync(
        string root, bool exportCurrent = true)
    {
        var artifacts = ContractPaths.Artifacts(root);
        Directory.CreateDirectory(artifacts);

        var receivedPath = ContractPaths.ReceivedBreaking(root);
        var approvedPath = ContractPaths.ApprovedBreaking(root);

        // Delete stale received file even if a subsequent Git/export/Inspector step fails.
        if (File.Exists(receivedPath))
            File.Delete(receivedPath);

        var current = exportCurrent
            ? await SchemaSources.ExportCurrentAsync(root)
            : ContractPaths.CurrentSchema(root);

        if (!File.Exists(current))
            throw new FileNotFoundException("Current schema has not been generated.", current);

        var baseline = Path.Combine(artifacts, "main-reference.graphql");
        await SchemaSources.WriteNormalizedLfAsync(baseline, await SchemaSources.ReadMainReferenceAsync(root));

        var changes = await InspectorRunner.FindBreakingChangesAsync(
            baseline, current, ContractPaths.InspectorCallback(root), artifacts);

        var approvals = BreakingApprovalStore.Load(root);
        var unapproved = BreakingApprovalStore.NotApproved(changes, approvals);

        if (unapproved.Count > 0)
        {
            var receivedDocument = BreakingApprovalStore.BuildReceivedDocument(
                approvals, unapproved, DateTimeOffset.UtcNow);
            Directory.CreateDirectory(Path.GetDirectoryName(receivedPath)!);
            await File.WriteAllTextAsync(
                receivedPath, BreakingApprovalStore.Serialize(receivedDocument), ContractJson.Utf8NoBom);
            await TryLaunchDiffAsync(receivedPath, approvedPath);
        }

        return new BreakingCheckResult(
            current, changes, unapproved, unapproved.Count > 0 ? receivedPath : null);
    }

    public static async Task<SchemaSyncResult> CheckSchemaSyncAsync(string root, string currentSchemaPath)
    {
        var approvedPath = ContractPaths.ApprovedSchema(root);
        var receivedPath = ContractPaths.ReceivedSchema(root);

        if (File.Exists(receivedPath))
            File.Delete(receivedPath);

        if (IsSnapshotInSync(root, currentSchemaPath))
            return new SchemaSyncResult(true, approvedPath, null);

        var currentContent = await File.ReadAllTextAsync(currentSchemaPath);
        await SchemaSources.WriteNormalizedLfAsync(receivedPath, currentContent);
        await TryLaunchDiffAsync(receivedPath, approvedPath);

        return new SchemaSyncResult(false, approvedPath, receivedPath);
    }

    public static bool IsSnapshotInSync(string root, string currentSchemaPath)
    {
        var approvedPath = ContractPaths.ApprovedSchema(root);
        if (!File.Exists(approvedPath) || !File.Exists(currentSchemaPath))
            return false;

        return SchemaSources.Normalize(File.ReadAllText(approvedPath)) ==
               SchemaSources.Normalize(File.ReadAllText(currentSchemaPath));
    }

    private static async Task TryLaunchDiffAsync(string receivedPath, string verifiedPath)
    {
        if (DiffRunner.Disabled || BuildServerDetector.Detected)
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
