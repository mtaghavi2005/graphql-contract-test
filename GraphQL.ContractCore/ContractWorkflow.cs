using System.Text.Json;

namespace GraphQL.ContractCore;

public sealed record ContractCheckResult(
    string CurrentSchemaPath,
    IReadOnlyList<BreakingChange> BreakingChanges,
    IReadOnlyList<BreakingChange> UnapprovedChanges,
    string? ReceivedReportPath);

public static class ContractWorkflow
{
    public static async Task<ContractCheckResult> CheckAsync(string root, bool exportCurrent = true)
    {
        var artifacts = ContractPaths.Artifacts(root);
        Directory.CreateDirectory(artifacts);
        var report = ContractPaths.ReceivedReport(root);

        // Delete stale reports even if a subsequent Git/export/Inspector operation fails.
        if (File.Exists(report))
            File.Delete(report);

        var current = exportCurrent
            ? await SchemaSources.ExportCurrentAsync(root)
            : ContractPaths.CurrentSchema(root);

        if (!File.Exists(current))
            throw new FileNotFoundException("Current schema has not been generated.", current);

        var baseline = Path.Combine(artifacts, "main-reference.graphql");
        await File.WriteAllTextAsync(baseline, await SchemaSources.ReadMainReferenceAsync(root));

        var changes = await InspectorRunner.FindBreakingChangesAsync(
            baseline, current, ContractPaths.InspectorCallback(root), artifacts);

        var approvals = BreakingApprovalStore.Load(root);
        var unapproved = BreakingApprovalStore.NotApproved(changes, approvals);

        if (unapproved.Count > 0)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(report)!);
            await File.WriteAllTextAsync(report,
                JsonSerializer.Serialize(new { formatVersion = 1, breakingChanges = unapproved },
                    ContractJson.Options) + "\n");
        }

        return new ContractCheckResult(current, changes, unapproved,
            unapproved.Count > 0 ? report : null);
    }

    public static bool IsSnapshotInSync(string root, string currentSchemaPath) =>
        SchemaSources.Normalize(File.ReadAllText(ContractPaths.ReferenceSchema(root))) ==
        SchemaSources.Normalize(File.ReadAllText(currentSchemaPath));
}
