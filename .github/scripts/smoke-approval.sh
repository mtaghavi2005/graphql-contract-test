#!/usr/bin/env bash
set -euo pipefail

# This deliberately modifies only the disposable GitHub Actions checkout.
# The modification is NOT committed to the PR.
sed -i 's/public string Hello()/public string Greetings()/' GraphQL.SampleApi/Types.cs
grep -q 'public string Greetings()' GraphQL.SampleApi/Types.cs

REPORT="GraphQL.ContractTests/bin/contract-artifacts/Reports/breaking-changes.received.json"

echo "::group::1. Unapproved removal must fail"
set +e
dotnet run --project GraphQL.SchemaApproval -- status
status=$?
set -e
if [[ "$status" -ne 1 || ! -s "$REPORT" ]]; then
  echo "Expected status=1 and a received report for the removed Query.hello."
  exit 1
fi
echo "::endgroup::"

fingerprint=$(python3 - <<'PY'
import json
with open("GraphQL.ContractTests/bin/contract-artifacts/Reports/breaking-changes.received.json", encoding="utf-8") as f:
    changes = json.load(f)["breakingChanges"]
if len(changes) != 1 or changes[0]["path"] != "Query.hello":
    raise SystemExit(f"Unexpected breaking changes: {changes}")
print(changes[0]["fingerprint"])
PY
)

echo "::group::2. Approve only that fingerprint"
dotnet run --project GraphQL.SchemaApproval -- approve "$fingerprint" --reason "CI smoke test: deliberately renamed Query.hello"
if [[ -f "$REPORT" ]]; then
  echo "Received report should be removed after the last breaking change is approved."
  exit 1
fi
echo "::endgroup::"

echo "::group::3. Advance candidate SDL after approval"
dotnet run --project GraphQL.SchemaApproval -- update-schema
git diff -- GraphQL.ContractTests/Schemas/approved-api.graphql GraphQL.ContractTests/Approvals/approved-breaking.json
echo "::endgroup::"

echo "::group::4. Same local MSTest command must pass"
dotnet test GraphQL.ContractTests/GraphQL.ContractTests.csproj --no-restore --logger "console;verbosity=normal"
if [[ -f "$REPORT" ]]; then
  echo "No received report should remain on a successful run."
  exit 1
fi
echo "::endgroup::"
