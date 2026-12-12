#!/usr/bin/env python3
"""Cross-platform end-to-end smoke test for the Verify-style GraphQL contract workflow.

Works on Windows, macOS, and Linux. Always restores modified tracked files on exit.
"""

from __future__ import annotations

import json
import os
import shutil
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
TYPES_CS = ROOT / "GraphQL.SampleApi" / "Types.cs"
APPROVED_SCHEMA = ROOT / "GraphQL.ContractTests" / "Schemas" / "approved-api.graphql"
RECEIVED_SCHEMA = ROOT / "GraphQL.ContractTests" / "Schemas" / "approved-api.received.graphql"
APPROVED_BREAKING = ROOT / "GraphQL.ContractTests" / "Approvals" / "approved-breaking.json"
RECEIVED_BREAKING = ROOT / "GraphQL.ContractTests" / "Approvals" / "approved-breaking.received.json"
TEST_PROJECT = ROOT / "GraphQL.ContractTests" / "GraphQL.ContractTests.csproj"


def run_dotnet_test() -> subprocess.CompletedProcess[str]:
    env = os.environ.copy()
    env["DiffEngine_Disabled"] = "true"
    return subprocess.run(
        [
            "dotnet",
            "test",
            str(TEST_PROJECT),
            "--no-restore",
            "--filter",
            "FullyQualifiedName~ActualApiSchemaTests",
            "--logger",
            "console;verbosity=normal",
        ],
        cwd=ROOT,
        env=env,
        text=True,
    )


def main() -> int:
    originals = {
        TYPES_CS: TYPES_CS.read_bytes(),
        APPROVED_SCHEMA: APPROVED_SCHEMA.read_bytes(),
        APPROVED_BREAKING: APPROVED_BREAKING.read_bytes(),
    }

    try:
        print("::group::1. Introduce breaking change and verify dotnet test fails with received files")
        source = TYPES_CS.read_text(encoding="utf-8")
        updated = source.replace("public string Hello()", "public string Greetings()", 1)
        if updated == source:
            raise RuntimeError("Could not find 'public string Hello()' in GraphQL.SampleApi/Types.cs")
        TYPES_CS.write_text(updated, encoding="utf-8", newline="\n")

        first = run_dotnet_test()
        if first.returncode == 0:
            raise RuntimeError("Expected dotnet test to fail after removing Query.hello.")
        if not RECEIVED_BREAKING.is_file() or not RECEIVED_SCHEMA.is_file():
            raise RuntimeError(
                "Expected both approved-breaking.received.json and approved-api.received.graphql to be created."
            )

        data = json.loads(RECEIVED_BREAKING.read_text(encoding="utf-8"))
        entries = data["approvedBreakingChanges"]
        if len(entries) != 1 or entries[0]["path"] != "Query.hello":
            raise RuntimeError(f"Unexpected received approval entries: {entries}")
        if not entries[0]["reason"].startswith("TODO:"):
            raise RuntimeError(f"Expected placeholder TODO reason, got: {entries[0]['reason']}")
        print("::endgroup::")

        print("::group::2. Verify copying received file with untouched TODO reason is rejected")
        shutil.copyfile(RECEIVED_BREAKING, APPROVED_BREAKING)
        todo_run = run_dotnet_test()
        if todo_run.returncode == 0:
            raise RuntimeError("Expected dotnet test to reject placeholder TODO reason.")
        print("::endgroup::")

        print("::group::3. Provide real reason, accept received files, and verify dotnet test passes")
        entries[0]["reason"] = "Smoke test: deliberately renamed Query.hello to Query.greetings"
        APPROVED_BREAKING.write_text(json.dumps(data, indent=2) + "\n", encoding="utf-8", newline="\n")
        shutil.copyfile(RECEIVED_SCHEMA, APPROVED_SCHEMA)

        passed = run_dotnet_test()
        if passed.returncode != 0:
            raise RuntimeError("Expected dotnet test to pass after approving breaking change and schema.")
        if RECEIVED_BREAKING.exists() or RECEIVED_SCHEMA.exists():
            raise RuntimeError("Stale .received.* files should be deleted after a passing test run.")
        print("::endgroup::")

        print("Smoke test passed.")
        return 0
    finally:
        for path, content in originals.items():
            path.write_bytes(content)
        for received in (RECEIVED_BREAKING, RECEIVED_SCHEMA):
            if received.exists():
                received.unlink()


if __name__ == "__main__":
    sys.exit(main())
