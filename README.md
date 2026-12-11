# GraphQL Contract Tests

.NET 10, MSTest v4, Hot Chocolate v16 and GraphQL Inspector in Testcontainers.

## Policy: block breaking changes only

- A MSTest `[ClassInitialize]` automatically exports the **actual C# API schema** to `GraphQL.ContractTests/bin/Debug/net10.0/Schemas/current-api.graphql`.
- `GraphQL.ContractTests/Schemas/baseline-api.graphql` is the separately versioned *published compatibility baseline*. GraphQL Inspector compares it with the current schema; breaking changes cause the compatibility test to fail.
- Non-breaking SDL changes are **allowed** by the compatibility test. There is deliberately no assertion requiring an exact approved snapshot match.
- `GraphQL.ContractTests/Schemas/approved-api.graphql` is an optional, human-reviewed snapshot for recording the current expected schema; approving it **never** updates the compatibility baseline.
- The example `SchemaContractTests` retains standalone fixtures for additive, removed-field, and exact snapshot comparison demonstrations. The exact snapshot test uses static fixture files only and is **not** checking the live C# DTOs.

## One-command test

Requires .NET 10 SDK and Docker Engine:

```bash
dotnet test GraphQL.ContractTests/GraphQL.ContractTests.csproj
```

No separate export step, Node.js installation, or local Dockerfile is needed.

## Snapshot review and approval (optional)

After editing Query, Mutation, or a DTO:

```bash
dotnet run --project GraphQL.SchemaApproval -- status
```

This exports a fresh schema to `GraphQL.ContractTests/Schemas/current-api.received.graphql` and reports whether it differs from `approved-api.graphql`. Inspect the SDL and diff. To explicitly accept:

```bash
dotnet run --project GraphQL.SchemaApproval -- approve
```

The `approve` command regenerates the received SDL and copies it to `approved-api.graphql`. Commit that file after review. The received file stays untracked; the approved snapshot is Git-tracked.

**Important:** Approval does not waive breaking changes. `baseline-api.graphql` remains untouched. It must only change as part of an intentional, separately reviewed API-version/release-baseline process; never automatically as part of snapshot approval.

## Example operations

```graphql
query { hello bookById(id: 1) { id title author } }
mutation { createBook(title: "Example", author: "Someone") { id title author } }
```

Run the sample ASP.NET server with `dotnet run --project GraphQL.SampleApi`.

CI: `.github/workflows/test.yml`.
