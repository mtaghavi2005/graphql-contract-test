# GraphQL.ContractTesting

Local-first, Verify-style GraphQL schema contract testing for .NET, powered by **GraphQL Inspector** (via .NET Testcontainers) and **DiffEngine**. Server-agnostic — pass any GraphQL SDL string (from Hot Chocolate, GraphQL.NET, or any schema generator) and run everything through `dotnet test` on **Windows, macOS, and Linux**.

## Features

- **Server-agnostic** — accepts any GraphQL SDL string; no coupling to a specific GraphQL server or CLI.
- **Immutable baseline checks** — compares your live GraphQL schema against the approved schema on your Git baseline ref (`origin/main` or `origin/master`), never against the editable feature-branch copy.
- **Deterministic breaking-change fingerprints** — each breaking change is identified by a lowercase `sha256:` hash of GraphQL Inspector's `type`, `path`, and recursively canonicalized `meta`.
- **Verify-style approval workflow** — writes side-by-side `.received.json` and `.received.graphql` files, auto-launches your local diff tool via `DiffEngine` (disabled automatically on CI), rejects blank or `TODO:` approval reasons, and deletes stale `.received.*` files once tests pass.
- **Zero-boilerplate MSBuild integration** — includes `buildTransitive/GraphQL.ContractTesting.targets` to automatically forward `<GraphQLContract*>` `.csproj` properties into `AssemblyMetadata`.

## Requirements

- .NET 10 SDK
- Docker Engine (Docker Desktop, Colima, or OrbStack)
- Git checkout with your remote default branch fetched (`origin/main` or `origin/master`)

## Installation

```bash
dotnet add package GraphQL.ContractTesting
```

## Configuration

Settings are resolved in order:
1. `appsettings.json` (`GraphQLContract:<Key>`)
2. `.csproj` MSBuild properties (`<GraphQLContract*>`)
3. `GRAPHQL_CONTRACT_*` environment variables
4. Built-in defaults

### Option A: `.csproj` properties

```xml
<PropertyGroup>
  <GraphQLContractApprovedSchemaPath>tests/MyApi.ContractTests/Schemas/approved-api.graphql</GraphQLContractApprovedSchemaPath>
  <GraphQLContractApprovedBreakingPath>tests/MyApi.ContractTests/Approvals/approved-breaking.json</GraphQLContractApprovedBreakingPath>
  <GraphQLContractLaunchDiffTool>true</GraphQLContractLaunchDiffTool>
</PropertyGroup>
```

### Option B: `appsettings.json`

Copy `appsettings.json` to the test output directory:

```json
{
  "GraphQLContract": {
    "ApprovedSchemaPath": "tests/MyApi.ContractTests/Schemas/approved-api.graphql",
    "ApprovedBreakingPath": "tests/MyApi.ContractTests/Approvals/approved-breaking.json",
    "BaseRef": "",
    "LaunchDiffTool": true
  }
}
```

### Available settings

| Setting | `.csproj` Property | Environment Variable | Default |
| --- | --- | --- | --- |
| `ApprovedSchemaPath` | `GraphQLContractApprovedSchemaPath` | `GRAPHQL_CONTRACT_APPROVED_SCHEMA_PATH` | *(required)* |
| `ApprovedBreakingPath` | `GraphQLContractApprovedBreakingPath` | `GRAPHQL_CONTRACT_APPROVED_BREAKING_PATH` | *(required)* |
| `ArtifactsPath` | `GraphQLContractArtifactsPath` | `GRAPHQL_CONTRACT_ARTIFACTS_PATH` | `<output>/contract-artifacts` |
| `BaseRef` | `GraphQLContractBaseRef` | `GRAPHQL_CONTRACT_BASE_REF` | `origin/HEAD` → `origin/main` → `origin/master` |
| `InspectorImage` | `GraphQLContractInspectorImage` | `GRAPHQL_CONTRACT_INSPECTOR_IMAGE` | Pinned multi-arch `graphql-inspector` digest |
| `LaunchDiffTool` | `GraphQLContractLaunchDiffTool` | `GRAPHQL_CONTRACT_LAUNCH_DIFF_TOOL` | `true` |

## Quickstart

1. Create an empty Git-tracked approval file at your configured `ApprovedBreakingPath`:

   ```json
   {
     "formatVersion": 1,
     "approvedBreakingChanges": []
   }
   ```

2. Add a contract test class (example using Hot Chocolate in-process schema building and MSTest; works with xUnit, NUnit, or any GraphQL server):

   ```csharp
   using GraphQL.ContractTesting;
   using HotChocolate.Execution;
   using Microsoft.Extensions.DependencyInjection;
   using Microsoft.VisualStudio.TestTools.UnitTesting;

   [TestClass]
   public sealed class GraphQLSchemaContractTests
   {
       private static readonly GraphQLContractSettings Settings = GraphQLContractSettings.Load();
       private static string _currentSchemaSdl = "";

       [ClassInitialize]
       public static async Task InitializeAsync(TestContext context)
       {
           var schema = await new ServiceCollection()
               .AddMyApiGraphQL()
               .BuildSchemaAsync();

           _currentSchemaSdl = schema.ToString();
       }

       [TestMethod]
       public async Task Schema_has_no_unapproved_breaking_changes()
       {
           var result = await ContractWorkflow.CheckBreakingChangesAsync(Settings, _currentSchemaSdl);
           if (result.UnapprovedChanges.Count != 0)
           {
               var summary = string.Join(Environment.NewLine,
                   result.UnapprovedChanges.Select(c => $"  - {c.Fingerprint}  {c.Path}: {c.Message}"));

               Assert.Fail(
                   $"{result.UnapprovedChanges.Count} unapproved breaking change(s):{Environment.NewLine}{summary}{Environment.NewLine}" +
                   $"Received: {result.ReceivedApprovalPath}{Environment.NewLine}" +
                   $"Verified: {Settings.ResolveApprovedBreakingFullPath()}");
           }
       }

       [TestMethod]
       public async Task Checked_in_schema_matches_executable_schema()
       {
           var sync = await ContractWorkflow.CheckSchemaSyncAsync(Settings, _currentSchemaSdl);
           if (!sync.InSync)
           {
               Assert.Fail(
                   $"Schema snapshot out of sync:{Environment.NewLine}{sync.DiffSummary}{Environment.NewLine}" +
                   $"Received: {sync.ReceivedPath}{Environment.NewLine}" +
                   $"Verified: {sync.ApprovedPath}");
           }
       }
   }
   ```

3. Add `.received.*` files to your `.gitignore`:

   ```gitignore
   **/*.received.graphql
   **/*.received.json
   ```

## Approving Changes

- **Additive (non-breaking) change**: review `approved-api.received.graphql`, accept it over `approved-api.graphql`, and rerun `dotnet test`.
- **Intentional breaking change**: replace each `"TODO: ..."` reason in `approved-breaking.received.json` with a real justification, accept both `.received.*` files over their verified counterparts, and rerun `dotnet test`.

## Source & Sample

See the [GitHub repository](https://github.com/mtaghavi2005/graphql-contract-test) for a complete working sample (`samples/GraphQL.SampleApi` and `samples/GraphQL.SampleApi.ContractTests`).
