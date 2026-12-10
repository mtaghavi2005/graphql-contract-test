# GraphQL Contract Tests

.NET 10 / MSTest v4 experiment for snapshot-based GraphQL schema contract testing and breaking-change detection using GraphQL Inspector's published Docker image with Testcontainers.

## Design

The approved `snapshots/schema.graphql` file is stored in Git. Tests read this immutable baseline and compare it with a candidate SDL produced by the example schema provider. GraphQL Inspector checks the baseline against the candidate for breaking changes. No Node.js installation or locally built Docker image is required; Docker Engine is required for the Testcontainers test.

CI is configured in `.github/workflows/test.yml`.

Run: `dotnet test` (Docker required).

The initial commit establishes a clean repository. Additional implementation files are added separately. The implementation and CI results must be verified before treating this as production-ready.
