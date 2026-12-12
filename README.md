# GraphQL.ContractTesting

A local-first, Verify-style GraphQL contract-testing library and example using **.NET 10**, **MSTest 4**, **Hot Chocolate v16**, **DiffEngine**, and **GraphQL Inspector** running via .NET Testcontainers. Everything runs through `dotnet test` — no separate CLI project is needed, and the workflow works identically on **Windows, macOS, and Linux**.

## Repository layout

- `src/GraphQL.ContractTesting/` — reusable, packable NuGet class library (`GraphQL.ContractTesting`) with `buildTransitive/GraphQL.ContractTesting.targets` to automatically forward `<GraphQLContract*>` MSBuild properties into `AssemblyMetadata`.
- `tests/GraphQL.ContractTesting.Tests/` — unit and integration test suite for the `GraphQL.ContractTesting` library.
- `samples/GraphQL.SampleApi/` — sample Hot Chocolate v16 GraphQL API.
- `samples/GraphQL.SampleApi.ContractTests/` — sample consumer contract test project for `GraphQL.SampleApi` referencing `src/GraphQL.ContractTesting/`.

## How it works

The source of truth is `samples/GraphQL.SampleApi.ContractTests/Schemas/approved-api.graphql` **in `origin/main`**, not the editable copy in the current feature branch. Each test run exports the current SDL from the C# API via Hot Chocolate and compares it against `origin/main` using a pinned multi-arch GraphQL Inspector Docker image (`--onComplete` structured callback).

Each detected breaking change is identified by a deterministic SHA-256 fingerprint of Inspector's `type`, `path`, and **recursively canonicalized `meta`**. Human-readable messages, timestamps, and PR numbers do *not* contribute to the fingerprint. Approved exceptions live in the Git-tracked `samples/GraphQL.SampleApi.ContractTests/Approvals/approved-breaking.json`.

Two separate tests enforce two clear invariants:
1. **`Executable_HotChocolate_schema_has_no_unapproved_breaking_changes`** — fails only for unapproved **BREAKING** changes against `origin/main` (additive/dangerous changes pass).
2. **`Checked_in_schema_matches_executable_schema`** — ensures the checked-in `approved-api.graphql` matches the live schema so the next `main` baseline stays up to date.

## Local development (Verify-style workflow)

Requirements: .NET 10 SDK, Docker Engine (Docker Desktop / Colima / OrbStack), and a Git checkout with your remote default branch (`origin/main` or `origin/master`).

All contract settings are resolved in order:
1. `samples/GraphQL.SampleApi.ContractTests/appsettings.json` (`GraphQLContract:<Key>`)
2. `.csproj` MSBuild properties (`<GraphQLContract*>`, forwarded automatically via `buildTransitive/GraphQL.ContractTesting.targets`)
3. `GRAPHQL_CONTRACT_*` environment variables
4. Built-in defaults (e.g. `BaseRef` auto-detects `refs/remotes/origin/HEAD` → `origin/main` → `origin/master`; `LaunchDiffTool` defaults to `true`)

Example `.csproj` configuration in a consuming test project:

```xml
<PropertyGroup>
  <GraphQLContractApiProjectPath>samples/GraphQL.SampleApi/GraphQL.SampleApi.csproj</GraphQLContractApiProjectPath>
  <GraphQLContractApprovedSchemaPath>samples/GraphQL.SampleApi.ContractTests/Schemas/approved-api.graphql</GraphQLContractApprovedSchemaPath>
  <GraphQLContractApprovedBreakingPath>samples/GraphQL.SampleApi.ContractTests/Approvals/approved-breaking.json</GraphQLContractApprovedBreakingPath>
  <GraphQLContractBaseRef>refs/remotes/origin/master</GraphQLContractBaseRef>
  <GraphQLContractLaunchDiffTool>false</GraphQLContractLaunchDiffTool>
</PropertyGroup>
```

If the remote ref is missing or stale, refresh it (substitute `master` if your repo uses `master`):

```bash
git fetch origin +refs/heads/main:refs/remotes/origin/main
```

Run tests from Rider, Visual Studio, VS Code, or a terminal:

```bash
dotnet test GraphQL.ContractTest.slnx
```

Build the NuGet package locally:

```bash
dotnet pack src/GraphQL.ContractTesting/GraphQL.ContractTesting.csproj -c Release -o artifacts/nupkg
```

### When a schema change is additive (non-breaking)

1. `Checked_in_schema_matches_executable_schema` fails and writes `samples/GraphQL.SampleApi.ContractTests/Schemas/approved-api.received.graphql` (auto-opening your local diff tool via `DiffEngine`).
2. Review the diff and accept `approved-api.received.graphql` over `approved-api.graphql`.
3. Rerun `dotnet test` — the stale `.received.graphql` file is deleted automatically.

### When a schema change is intentionally breaking

1. `Executable_HotChocolate_schema_has_no_unapproved_breaking_changes` fails and writes `samples/GraphQL.SampleApi.ContractTests/Approvals/approved-breaking.received.json` alongside `approved-breaking.json` (auto-opening your local diff tool locally; disabled automatically on CI).
2. The received file merges your existing approvals with the new unapproved breaking change(s), pre-populated with `fingerprint`, `type`, `path`, `message`, UTC `approvedAt`, and a placeholder `"reason": "TODO: explain why this breaking change is acceptable"`.
3. Replace each `TODO:` reason with a real justification (empty or `TODO:` reasons are rejected so blindly copying the file still fails).
4. Accept `approved-breaking.received.json` over `approved-breaking.json` and `approved-api.received.graphql` over `approved-api.graphql`.
5. Rerun `dotnet test` — both `.received.*` files are deleted automatically. Commit both updated files in your PR for review.

To disable auto-launching local diff tools, set `"LaunchDiffTool": false` in `appsettings.json`, `<GraphQLContractLaunchDiffTool>false</GraphQLContractLaunchDiffTool>` in `.csproj`, or `GRAPHQL_CONTRACT_LAUNCH_DIFF_TOOL=false` (or `DiffEngine_Disabled=true`).

### How the baseline advances

The copy of `approved-api.graphql` in a feature branch is a **candidate**. The compatibility test always reads the previous reference from `origin/main` via `git show` (including following Git-tracked renames of `approved-api.graphql` against `origin/main`); editing the candidate file cannot bypass breaking-change checks. Once the PR is reviewed and merged, the newly committed SDL becomes the reference for the next PR.

Approval history remains in Git; v1 does not expire an identical historical fingerprint after the `main` baseline advances.

## Azure Pipelines

Use built-in tasks on an agent with Docker:

```yaml
steps:
  - checkout: self
    fetchDepth: 0

  - bash: |
      git fetch --no-tags origin +refs/heads/main:refs/remotes/origin/main
    displayName: Fetch reference schema

  - task: UseDotNet@2
    inputs:
      version: '10.0.x'

  - task: DotNetCoreCLI@2
    inputs:
      command: test
      projects: 'GraphQL.ContractTest.slnx'
```

## Useful links

- [GraphQL Inspector diff](https://the-guild.dev/graphql/inspector/docs/commands/diff)
- [Verify / DiffEngine](https://github.com/VerifyTests/DiffEngine)
- [Microsoft package validation / ApiCompat](https://learn.microsoft.com/dotnet/fundamentals/apicompat/package-validation/overview)
