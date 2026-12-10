# GraphQL Contract Tests

Executable .NET 10 + MSTest v4 + Hot Chocolate v16 + GraphQL Inspector compatibility example.

## What gets tested

- The ASP.NET Core project `GraphQL.SampleApi` exposes real GraphQL `Query` and `Mutation` resolvers.
- CI **exports SDL from the actual executable schema** with Hot Chocolate v16's built-in schema export command. It does not hand-author the current schema.
- The exported schema is compared byte-for-byte (after newline normalization) against `GraphQL.ContractTests/Schemas/approved-api.graphql`, which is reviewed and versioned in Git.
- GraphQL Inspector compares approved vs current SDL inside its published Docker image via Testcontainers (.NET). No Node.js installation or Dockerfile required.
- Extra fixed-SDL tests demonstrate that an additive field is compatible while removing a field is rejected.

## Run locally

Requires .NET 10 SDK and Docker Engine:

```bash
dotnet run --project GraphQL.SampleApi/GraphQL.SampleApi.csproj -- schema export --output "$PWD/GraphQL.ContractTests/Schemas/current-api.graphql"
dotnet test GraphQL.ContractTests/GraphQL.ContractTests.csproj
```

For the API endpoint:

```bash
dotnet run --project GraphQL.SampleApi/GraphQL.SampleApi.csproj
```

Open `http://localhost:5210/graphql` (see launch settings).

Sample GraphQL operations:

```graphql
query { hello bookById(id: 1) { id title author } }
mutation { createBook(title: "Example", author: "Someone") { id title author } }
```

## Approving schema changes

1. Edit the C# Query/Mutation/domain types.
2. Run the export and contract tests. Any schema drift causes the snapshot test to fail.
3. Review GraphQL Inspector compatibility findings before approving anything.
4. Only after explicit code review, copy `current-api.graphql` over `approved-api.graphql` and commit the approved version.
5. Never update `approved-api.graphql` automatically during CI; that would bypass compatibility review.

**Note:** A non-zero exit code from a tool can also indicate execution errors. The test checks input existence, but the prototype's Inspector wrapper should be further hardened to distinguish operational failures from schema compatibility results. Never accept a tool error as proof of a breaking change.

CI definition: `.github/workflows/test.yml`.
