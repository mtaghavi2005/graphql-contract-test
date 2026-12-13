#!/usr/bin/env pwsh
<#
.SYNOPSIS
Cross-platform end-to-end smoke test for the Verify-style GraphQL contract workflow.
Works on Windows, macOS, and Linux (PowerShell 7+). Always restores modified tracked files on exit.
#>

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$Root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$TypesCs = Join-Path $Root 'samples/GraphQL.SampleApi/Types.cs'
$ApprovedSchema = Join-Path $Root 'samples/GraphQL.SampleApi.ContractTests/Schemas/approved-api.graphql'
$ReceivedSchema = Join-Path $Root 'samples/GraphQL.SampleApi.ContractTests/Schemas/approved-api.received.graphql'
$ApprovedBreaking = Join-Path $Root 'samples/GraphQL.SampleApi.ContractTests/Approvals/approved-breaking.json'
$ReceivedBreaking = Join-Path $Root 'samples/GraphQL.SampleApi.ContractTests/Approvals/approved-breaking.received.json'
$TestProject = Join-Path $Root 'samples/GraphQL.SampleApi.ContractTests/GraphQL.SampleApi.ContractTests.csproj'
$Utf8NoBom = [System.Text.UTF8Encoding]::new($false)

function Invoke-ContractTests {
    $previousDiffDisabled = $env:DiffEngine_Disabled
    $env:DiffEngine_Disabled = 'true'
    try {
        & dotnet test $TestProject --no-restore --filter 'FullyQualifiedName~ActualApiSchemaTests' --logger 'console;verbosity=normal' | Out-Host
        return $LASTEXITCODE
    }
    finally {
        if ($null -eq $previousDiffDisabled) {
            Remove-Item Env:DiffEngine_Disabled -ErrorAction SilentlyContinue
        }
        else {
            $env:DiffEngine_Disabled = $previousDiffDisabled
        }
    }
}

$Originals = @{
    $TypesCs          = [System.IO.File]::ReadAllBytes($TypesCs)
    $ApprovedSchema   = [System.IO.File]::ReadAllBytes($ApprovedSchema)
    $ApprovedBreaking = [System.IO.File]::ReadAllBytes($ApprovedBreaking)
}

try {
    Write-Host '::group::1. Introduce breaking change and verify dotnet test fails with received files'
    $source = [System.IO.File]::ReadAllText($TypesCs, $Utf8NoBom)
    $updated = $source -replace 'public string Hello\(\)', 'public string Greetings()'
    if ($updated -eq $source) {
        throw "Could not find 'public string Hello()' in $TypesCs"
    }
    [System.IO.File]::WriteAllText($TypesCs, $updated.Replace("`r`n", "`n"), $Utf8NoBom)

    $firstExit = Invoke-ContractTests
    if ($firstExit -eq 0) {
        throw 'Expected dotnet test to fail after removing Query.hello.'
    }
    if (-not (Test-Path -LiteralPath $ReceivedBreaking) -or -not (Test-Path -LiteralPath $ReceivedSchema)) {
        throw 'Expected both approved-breaking.received.json and approved-api.received.graphql to be created.'
    }

    $data = [System.IO.File]::ReadAllText($ReceivedBreaking, $Utf8NoBom) | ConvertFrom-Json
    $entries = @($data.approvedBreakingChanges)
    if ($entries.Count -ne 1 -or $entries[0].path -ne 'Query.hello') {
        throw "Unexpected received approval entries: $($entries | ConvertTo-Json -Compress)"
    }
    if (-not $entries[0].reason.StartsWith('TODO:', [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "Expected placeholder TODO reason, got: $($entries[0].reason)"
    }
    Write-Host '::endgroup::'

    Write-Host '::group::2. Verify copying received file with untouched TODO reason is rejected'
    Copy-Item -LiteralPath $ReceivedBreaking -Destination $ApprovedBreaking -Force
    $todoExit = Invoke-ContractTests
    if ($todoExit -eq 0) {
        throw 'Expected dotnet test to reject placeholder TODO reason.'
    }
    Write-Host '::endgroup::'

    Write-Host '::group::3. Provide real reason, accept received files, and verify dotnet test passes'
    $entries[0].reason = 'Smoke test: deliberately renamed Query.hello to Query.greetings'
    $json = ($data | ConvertTo-Json -Depth 10).Replace("`r`n", "`n") + "`n"
    [System.IO.File]::WriteAllText($ApprovedBreaking, $json, $Utf8NoBom)
    Copy-Item -LiteralPath $ReceivedSchema -Destination $ApprovedSchema -Force

    $passExit = Invoke-ContractTests
    if ($passExit -ne 0) {
        throw 'Expected dotnet test to pass after approving breaking change and schema.'
    }
    if ((Test-Path -LiteralPath $ReceivedBreaking) -or (Test-Path -LiteralPath $ReceivedSchema)) {
        throw 'Stale .received.* files should be deleted after a passing test run.'
    }
    Write-Host '::endgroup::'

    Write-Host 'Smoke test passed.'
}
finally {
    foreach ($pair in $Originals.GetEnumerator()) {
        [System.IO.File]::WriteAllBytes($pair.Key, $pair.Value)
    }
    foreach ($received in @($ReceivedBreaking, $ReceivedSchema)) {
        if (Test-Path -LiteralPath $received) {
            Remove-Item -LiteralPath $received -Force
        }
    }
}
