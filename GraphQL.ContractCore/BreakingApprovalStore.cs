using System.Text.Json;

namespace GraphQL.ContractCore;

public sealed class ApprovalDocument
{
    public int FormatVersion { get; set; } = 1;
    public List<ApprovedBreakingChange> ApprovedBreakingChanges { get; set; } = [];
}

public sealed class ApprovedBreakingChange
{
    public string Fingerprint { get; set; } = "";
    public string Type { get; set; } = "";
    public string Path { get; set; } = "";
    public string Message { get; set; } = "";
    public DateTimeOffset ApprovedAt { get; set; }
    public string Reason { get; set; } = "";
}

public static class BreakingApprovalStore
{
    public static ApprovalDocument Load(string root)
    {
        var file = ContractPaths.Approvals(root);
        if (!File.Exists(file))
            throw new FileNotFoundException("The Git-tracked approval file must exist (use an empty list initially).", file);

        var document = JsonSerializer.Deserialize<ApprovalDocument>(File.ReadAllText(file), ContractJson.Options)
                       ?? throw new InvalidDataException("Approval JSON is empty.");
        if (document.FormatVersion != 1)
            throw new InvalidDataException($"Unsupported approval format version: {document.FormatVersion}");

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in document.ApprovedBreakingChanges)
        {
            if (!entry.Fingerprint.StartsWith("sha256:", StringComparison.Ordinal) ||
                entry.Fingerprint.Length != 71 ||
                !entry.Fingerprint.AsSpan(7).ToString().All(Uri.IsHexDigit) ||
                string.IsNullOrWhiteSpace(entry.Reason) || entry.ApprovedAt == default ||
                !seen.Add(entry.Fingerprint))
            {
                throw new InvalidDataException("Invalid or duplicated breaking approval: " + entry.Fingerprint);
            }
        }

        return document;
    }

    public static async Task SaveAsync(string root, ApprovalDocument document)
    {
        document.ApprovedBreakingChanges = document.ApprovedBreakingChanges
            .OrderBy(x => x.ApprovedAt)
            .ThenBy(x => x.Fingerprint, StringComparer.Ordinal).ToList();

        var file = ContractPaths.Approvals(root);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await File.WriteAllTextAsync(file, JsonSerializer.Serialize(document, ContractJson.Options) + "\n");
    }

    public static IReadOnlyList<BreakingChange> NotApproved(
        IEnumerable<BreakingChange> changes, ApprovalDocument approvals)
    {
        var accepted = approvals.ApprovedBreakingChanges
            .Select(x => x.Fingerprint).ToHashSet(StringComparer.Ordinal);

        return changes.Where(x => !accepted.Contains(x.Fingerprint)).ToArray();
    }
}
