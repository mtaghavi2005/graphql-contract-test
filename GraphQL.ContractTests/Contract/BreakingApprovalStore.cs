using System.Text.Json;

namespace GraphQL.ContractTests.Contract;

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
    public const string TodoReasonPrefix = "TODO:";
    public const string DefaultTodoReason = "TODO: explain why this breaking change is acceptable";

    public static ApprovalDocument Load(GraphQLContractSettings settings) =>
        LoadFromFile(settings.ResolveApprovedBreakingFullPath());

    public static ApprovalDocument LoadFromFile(string file)
    {
        if (!File.Exists(file))
            throw new FileNotFoundException(
                "The Git-tracked approval file must exist (use an empty list initially).", file);

        var document = JsonSerializer.Deserialize<ApprovalDocument>(File.ReadAllText(file), ContractJson.Options)
                       ?? throw new InvalidDataException("Approval JSON is empty.");
        if (document.FormatVersion != 1)
            throw new InvalidDataException($"Unsupported approval format version: {document.FormatVersion}");
        if (document.ApprovedBreakingChanges is null)
            throw new InvalidDataException("Approval JSON 'approvedBreakingChanges' must be an array.");

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in document.ApprovedBreakingChanges)
        {
            if (entry is null || !IsValidFingerprint(entry.Fingerprint))
                throw new InvalidDataException(
                    $"Invalid fingerprint '{entry?.Fingerprint ?? "<null>"}' in '{file}'. Expected lowercase 'sha256:<64 hex chars>'.");

            if (!seen.Add(entry.Fingerprint))
                throw new InvalidDataException(
                    $"Duplicate breaking approval fingerprint '{entry.Fingerprint}' in '{file}'.");

            if (string.IsNullOrWhiteSpace(entry.Reason) ||
                entry.Reason.TrimStart().StartsWith(TodoReasonPrefix, StringComparison.OrdinalIgnoreCase))
            {
                var target = string.IsNullOrWhiteSpace(entry.Path) ? entry.Fingerprint : $"{entry.Path} ({entry.Fingerprint})";
                throw new InvalidDataException(
                    $"Breaking approval for {target} requires a real 'reason' in '{file}'. " +
                    "Replace the blank or 'TODO:' placeholder with why this breaking change is acceptable.");
            }

            if (entry.ApprovedAt == default)
                throw new InvalidDataException(
                    $"Breaking approval '{entry.Fingerprint}' in '{file}' is missing a valid UTC 'approvedAt' timestamp.");
        }

        return document;
    }

    public static bool IsValidFingerprint(string? fingerprint)
    {
        if (fingerprint is null ||
            fingerprint.Length != 71 ||
            !fingerprint.StartsWith("sha256:", StringComparison.Ordinal))
        {
            return false;
        }

        foreach (var ch in fingerprint.AsSpan(7))
        {
            if (!char.IsAsciiHexDigitLower(ch))
                return false;
        }

        return true;
    }

    public static IReadOnlyList<BreakingChange> NotApproved(
        IEnumerable<BreakingChange> changes, ApprovalDocument approvals)
    {
        var accepted = approvals.ApprovedBreakingChanges
            .Select(x => x.Fingerprint)
            .ToHashSet(StringComparer.Ordinal);

        return changes
            .Where(x => !accepted.Contains(x.Fingerprint))
            .DistinctBy(x => x.Fingerprint, StringComparer.Ordinal)
            .ToArray();
    }

    public static ApprovalDocument BuildReceivedDocument(
        ApprovalDocument existing, IEnumerable<BreakingChange> unapproved, DateTimeOffset nowUtc)
    {
        var entries = new List<ApprovedBreakingChange>(existing.ApprovedBreakingChanges);
        var seen = entries.Select(x => x.Fingerprint).ToHashSet(StringComparer.Ordinal);

        foreach (var change in unapproved)
        {
            if (!seen.Add(change.Fingerprint))
                continue;

            entries.Add(new ApprovedBreakingChange
            {
                Fingerprint = change.Fingerprint,
                Type = change.Type,
                Path = change.Path,
                Message = change.Message,
                ApprovedAt = nowUtc,
                Reason = DefaultTodoReason
            });
        }

        return new ApprovalDocument
        {
            FormatVersion = 1,
            ApprovedBreakingChanges = entries
                .OrderBy(x => x.ApprovedAt)
                .ThenBy(x => x.Fingerprint, StringComparer.Ordinal)
                .ToList()
        };
    }

    public static string Serialize(ApprovalDocument document) =>
        JsonSerializer.Serialize(document, ContractJson.Options).Replace("\r\n", "\n") + "\n";
}
