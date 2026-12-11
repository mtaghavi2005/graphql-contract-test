# GraphQL Contract Tests

A local-first contract-testing example using **.NET 10**, **MSTest 4**, **Hot Chocolate v16** and
**GraphQL Inspector** running via .NET Testcontainers. Both CLI and MSTest use the same C# engine.

## How it works

The source of truth is `GraphQL.ContractTests/Schemas/approved-api.graphql` **in `origin/main`**,
not the editable copy in the current feature branch. The current SDL is exported from the C#
API by Hot Chocolate each run. GraphQL Inspector compares them and returns structured breaking
changes through its supported `--onComplete` callback.

Each detected breaking change is identified by a deterministic SHA-256 fingerprint of Inspector's
`type`, `path`, and **recursively canonicalized `meta`**. Human-readable messages, timestamps and
PR numbers do *not* contribute to the fingerprint. Approved exceptions are stored in the
Git-tracked `GraphQL.ContractTests/Approvals/approved-breaking.json` with a reason and UTC date.

The compatibility test **fails only for unapproved BREAKING changes**; additive and dangerous
changes do not require a suppression. The separate schema-synchronization test requires the
checked-in SDL to match the executable code, so that future PRs receive an accurate main baseline.

## Local development

Requirements: .NET 10 SDK, Docker Engine, Git checkout with an existing `origin/main` ref.
If the reference is missing or stale, refresh it explicitly:

```bash
git fetch origin +refs/heads/main:refs/remotes/origin/main
```

Everything can run locally in Rider or a terminal:

```bash
dotnet test GraphQL.ContractTests/GraphQL.ContractTests.csproj
```

If you remove `Book.author`, the compatibility test fails and writes:

`GraphQL.ContractTests/bin/contract-artifacts/Reports/breaking-changes.received.json`

It contains the **fingerprint**, type, path, message and structured metadata of only the
**unapproved** breaking changes. On a clean run the stale received report is deleted.

### Approve an intentional breaking change

1. Inspect `breaking-changes.received.json` and assess impact.
2. Copy the fingerprint for the **specific** intended change.
3. Run this command locally, with a meaningful reason:

   ```bash
   dotnet run --project GraphQL.SchemaApproval -- approve sha256:<fingerprint> --reason "Replaced by Book.writer"
   ```

4. The command records `fingerprint`, `type`, `path`, `message`, `approvedAt` and
   `reason` in `GraphQL.ContractTests/Approvals/approved-breaking.json`.
5. Run `dotnet run --project GraphQL.SchemaApproval -- update-schema` to refresh the **working-tree**
   SDL **after** all breaking changes are approved. This command checks against `origin/main` before
   copying the new schema, so it cannot hide new breaking changes.
6. Rerun `dotnet test`. Commit both the approval JSON and approved SDL in the PR for review.

Use `dotnet run --project GraphQL.SchemaApproval -- status` to regenerate the schema and report
outstanding breaking changes without approving anything.

### How the baseline advances

The copy of `approved-api.graphql` in a feature branch is a **candidate**. The test reads the
previous reference from `origin/main` via `git show`; changing the candidate file cannot bypass
compatibility checks. After review and merge, the newly committed SDL becomes the reference for
the next PR. No custom Azure DevOps Task or PR-specific API is needed.

Approval history remains in Git; v1 does not expire an identical historical fingerprint after
the main baseline advances. For a future stricter policy, add baseline identity or expiry then.

The example also includes independent fixed-SDL fixture tests for additive, removed-field, and
structured Inspector reporting.

## Azure Pipelines

Use built-in tasks, not a custom extension. The hosted/self-hosted agent must have Docker:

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
      projects: 'GraphQL.ContractTests/GraphQL.ContractTests.csproj'
```

The same `dotnet test` command works in GitHub Actions, Azure Pipelines, or Rider.

## Useful links

- [GraphQL Inspector diff](https://the-guild.dev/graphql/inspector/docs/commands/diff)
- [Microsoft package validation / ApiCompat](https://learn.microsoft.com/dotnet/fundamentals/apicompat/package-validation/overview)
