#Requires -Version 7.0
param(
    [switch]$IncludeSqlServer
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$apiRoot = Split-Path -Parent $PSScriptRoot
$solution = Join-Path $apiRoot 'Taboor.slnx'

function Invoke-Step {
    param(
        [string]$Label,
        [scriptblock]$Command
    )
    Write-Host "==> $Label"
    & $Command
    if ($LASTEXITCODE -ne 0) {
        throw "$Label failed with exit code $LASTEXITCODE."
    }
}

Push-Location -LiteralPath $apiRoot
try {
    Invoke-Step 'dotnet restore (locked mode, NuGet audit)' {
        dotnet restore $solution --locked-mode --force-evaluate
    }
    Invoke-Step 'dotnet format whitespace (verify no changes)' {
        dotnet format whitespace $solution --verify-no-changes --no-restore
    }
    Invoke-Step 'dotnet build (Release)' {
        dotnet build $solution -c Release --no-restore
    }

    if ($IncludeSqlServer) {
        Invoke-Step 'dotnet test (Release, full suite incl. 4-shard SQL Server Testcontainers)' {
            dotnet test $solution -c Release --no-build --verbosity minimal
        }
        Write-Host 'All backend verification checks (including 4-shard SQL Server Testcontainers tests) passed for Taboor apps/api.'
    }
    else {
        Invoke-Step 'dotnet test (Release, RequiresSqlServer!=true)' {
            dotnet test $solution -c Release --no-build --filter 'RequiresSqlServer!=true' --verbosity minimal
        }
        Write-Host 'All default backend verification checks (regular tests, excluding RequiresSqlServer=true) passed for Taboor apps/api.'
    }
}
finally {
    Pop-Location
}
