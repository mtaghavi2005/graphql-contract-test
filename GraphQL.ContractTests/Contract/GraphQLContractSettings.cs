using System.Reflection;
using System.Text.Json;

namespace GraphQL.ContractTests.Contract;

/// <summary>
/// Project-agnostic settings for GraphQL contract verification.
/// Resolution order per setting:
/// 1. <c>appsettings.json</c> (<c>GraphQLContract:&lt;Key&gt;</c>)
/// 2. <c>.csproj</c> MSBuild properties (<c>&lt;GraphQLContract*&gt;</c> via <see cref="AssemblyMetadataAttribute"/>)
/// 3. <c>GRAPHQL_CONTRACT_*</c> environment variables
/// 4. Built-in defaults
/// </summary>
public sealed class GraphQLContractSettings
{
    public const string SectionName = "GraphQLContract";
    public const string BaseRefEnvironmentVariable = "GRAPHQL_CONTRACT_BASE_REF";
    public const string ApiProjectPathEnvironmentVariable = "GRAPHQL_CONTRACT_API_PROJECT_PATH";
    public const string ApprovedSchemaPathEnvironmentVariable = "GRAPHQL_CONTRACT_APPROVED_SCHEMA_PATH";
    public const string ApprovedBreakingPathEnvironmentVariable = "GRAPHQL_CONTRACT_APPROVED_BREAKING_PATH";
    public const string ArtifactsPathEnvironmentVariable = "GRAPHQL_CONTRACT_ARTIFACTS_PATH";
    public const string InspectorImageEnvironmentVariable = "GRAPHQL_CONTRACT_INSPECTOR_IMAGE";
    public const string LaunchDiffToolEnvironmentVariable = "GRAPHQL_CONTRACT_LAUNCH_DIFF_TOOL";

    private static readonly JsonDocumentOptions AppSettingsJsonOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public string RepositoryRoot { get; init; } = "";
    public string ApiProjectPath { get; init; } = "";
    public string ApprovedSchemaPath { get; init; } = "";
    public string ApprovedBreakingPath { get; init; } = "";
    public string? ArtifactsPath { get; init; }
    public string? BaseRef { get; init; }
    public string InspectorImage { get; init; } = InspectorRunner.DefaultImage;
    public bool LaunchDiffTool { get; init; } = true;

    public string ResolveApiProjectFullPath() =>
        ResolveRepoPath(ApiProjectPath, nameof(ApiProjectPath));

    public string ResolveApprovedSchemaGitPath()
    {
        if (string.IsNullOrWhiteSpace(ApprovedSchemaPath))
            throw new InvalidOperationException($"{SectionName}:{nameof(ApprovedSchemaPath)} must be configured.");

        return ApprovedSchemaPath.Replace('\\', '/').TrimStart('/');
    }

    public string ResolveApprovedSchemaFullPath() =>
        ResolveRepoPath(ApprovedSchemaPath, nameof(ApprovedSchemaPath));

    public string ResolveReceivedSchemaFullPath() =>
        ContractPaths.ToReceivedPath(ResolveApprovedSchemaFullPath());

    public string ResolveApprovedBreakingFullPath() =>
        ResolveRepoPath(ApprovedBreakingPath, nameof(ApprovedBreakingPath));

    public string ResolveReceivedBreakingFullPath() =>
        ContractPaths.ToReceivedPath(ResolveApprovedBreakingFullPath());

    public string ResolveArtifactsFullPath() =>
        string.IsNullOrWhiteSpace(ArtifactsPath)
            ? Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "contract-artifacts"))
            : ResolveRepoPath(ArtifactsPath, nameof(ArtifactsPath));

    public string ResolveCurrentSchemaFullPath() =>
        Path.Combine(ResolveArtifactsFullPath(), "current-api.graphql");

    /// <summary>
    /// Loads settings from <c>appsettings.json</c>, then <c>.csproj</c> <see cref="AssemblyMetadataAttribute"/>
    /// values on <paramref name="configurationAssembly"/> (defaults to calling assembly),
    /// then <c>GRAPHQL_CONTRACT_*</c> environment variables.
    /// </summary>
    public static GraphQLContractSettings Load(
        string? appSettingsDirectory = null,
        string? repositoryRoot = null,
        Assembly? configurationAssembly = null)
    {
        var assembly = configurationAssembly ?? Assembly.GetCallingAssembly();
        var metadata = ReadAssemblyMetadata(assembly);
        return LoadCore(appSettingsDirectory, repositoryRoot, metadata);
    }

    internal static GraphQLContractSettings LoadCore(
        string? appSettingsDirectory,
        string? repositoryRoot,
        IReadOnlyDictionary<string, string> projectMetadata)
    {
        var baseDir = appSettingsDirectory ?? AppContext.BaseDirectory;
        var root = string.IsNullOrWhiteSpace(repositoryRoot)
            ? ContractPaths.FindRepositoryRoot(baseDir)
            : Path.GetFullPath(repositoryRoot);

        var file = Path.Combine(baseDir, "appsettings.json");
        JsonElement? section = null;
        JsonDocument? document = null;

        try
        {
            if (File.Exists(file))
            {
                document = JsonDocument.Parse(File.ReadAllText(file), AppSettingsJsonOptions);
                if (TryGetPropertyIgnoreCase(document.RootElement, SectionName, out var found) &&
                    found.ValueKind == JsonValueKind.Object)
                {
                    section = found;
                }
            }

            return new GraphQLContractSettings
            {
                RepositoryRoot = root,
                ApiProjectPath = ReadSetting(section, projectMetadata, nameof(ApiProjectPath), ApiProjectPathEnvironmentVariable) ?? "",
                ApprovedSchemaPath = ReadSetting(section, projectMetadata, nameof(ApprovedSchemaPath), ApprovedSchemaPathEnvironmentVariable) ?? "",
                ApprovedBreakingPath = ReadSetting(section, projectMetadata, nameof(ApprovedBreakingPath), ApprovedBreakingPathEnvironmentVariable) ?? "",
                ArtifactsPath = ReadSetting(section, projectMetadata, nameof(ArtifactsPath), ArtifactsPathEnvironmentVariable),
                BaseRef = ReadSetting(section, projectMetadata, nameof(BaseRef), BaseRefEnvironmentVariable),
                InspectorImage = ReadSetting(section, projectMetadata, nameof(InspectorImage), InspectorImageEnvironmentVariable)
                                 ?? InspectorRunner.DefaultImage,
                LaunchDiffTool = ReadBoolSetting(section, projectMetadata, nameof(LaunchDiffTool), LaunchDiffToolEnvironmentVariable, defaultValue: true),
            };
        }
        finally
        {
            document?.Dispose();
        }
    }

    private string ResolveRepoPath(string relativeOrAbsolute, string settingName)
    {
        if (string.IsNullOrWhiteSpace(relativeOrAbsolute))
            throw new InvalidOperationException($"{SectionName}:{settingName} must be configured.");

        var normalized = relativeOrAbsolute
            .Replace('/', Path.DirectorySeparatorChar)
            .Replace('\\', Path.DirectorySeparatorChar);

        return Path.IsPathRooted(normalized)
            ? Path.GetFullPath(normalized)
            : Path.GetFullPath(Path.Combine(RepositoryRoot, normalized));
    }

    private static Dictionary<string, string> ReadAssemblyMetadata(Assembly assembly)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var prefix = SectionName + ".";
        foreach (var attr in assembly.GetCustomAttributes<AssemblyMetadataAttribute>())
        {
            if (attr.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(attr.Value))
            {
                result[attr.Key[prefix.Length..]] = attr.Value.Trim();
            }
        }

        return result;
    }

    private static string? ReadSetting(
        JsonElement? section,
        IReadOnlyDictionary<string, string> projectMetadata,
        string propertyName,
        string envVarName)
    {
        if (section is { } obj && TryGetPropertyIgnoreCase(obj, propertyName, out var element))
        {
            var fromFile = element.ValueKind switch
            {
                JsonValueKind.String => element.GetString()?.Trim(),
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",
                _ => null
            };
            if (!string.IsNullOrWhiteSpace(fromFile))
                return fromFile;
        }

        if (projectMetadata.TryGetValue(propertyName, out var fromProject) &&
            !string.IsNullOrWhiteSpace(fromProject))
        {
            return fromProject.Trim();
        }

        var fromEnv = Environment.GetEnvironmentVariable(envVarName)?.Trim();
        return string.IsNullOrWhiteSpace(fromEnv) ? null : fromEnv;
    }

    private static bool ReadBoolSetting(
        JsonElement? section,
        IReadOnlyDictionary<string, string> projectMetadata,
        string propertyName,
        string envVarName,
        bool defaultValue)
    {
        var raw = ReadSetting(section, projectMetadata, propertyName, envVarName);
        if (raw is null)
            return defaultValue;

        if (bool.TryParse(raw, out var parsed))
            return parsed;

        throw new InvalidDataException($"Invalid boolean value '{raw}' for {SectionName}:{propertyName}.");
    }

    private static bool TryGetPropertyIgnoreCase(JsonElement element, string name, out JsonElement value)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    value = property.Value;
                    return true;
                }
            }
        }

        value = default;
        return false;
    }
}
