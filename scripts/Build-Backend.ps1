[CmdletBinding()]
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",

    [switch]$SkipTests
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$repositoryRoot = Split-Path -Parent $PSScriptRoot
$solutionPath = Join-Path $repositoryRoot "TableTop.slnx"

$framework = "netstandard2.1"

$projects = @(
    "TableTop.Core",
    "TableTop.Persistence",
    "TableTop.Multiplayer",
    "TableTop.Networking",
    "TableTop.Networking.LiteNetLib"
)

function Invoke-DotNet
{
    param(
        [string[]]$Arguments
    )

    Write-Host ""
    Write-Host "dotnet $($Arguments -join ' ')" `
        -ForegroundColor Cyan

    & dotnet @Arguments

    if ($LASTEXITCODE -ne 0)
    {
        throw "dotnet command failed with exit code $LASTEXITCODE."
    }
}

if (-not (Test-Path -LiteralPath $solutionPath))
{
    throw "TableTop solution not found: $solutionPath"
}

if (-not $SkipTests)
{
    Write-Host ""
    Write-Host "Running TableTop regression tests..." `
        -ForegroundColor Yellow

    Invoke-DotNet -Arguments @(
        "test",
        $solutionPath,
        "--configuration",
        $Configuration,
        "--nologo"
    )
}

foreach ($project in $projects)
{
    $projectPath = Join-Path `
        $repositoryRoot `
        "src/$project/$project.csproj"

    if (-not (Test-Path -LiteralPath $projectPath))
    {
        throw "Required project not found: $projectPath"
    }

    Invoke-DotNet -Arguments @(
        "build",
        $projectPath,
        "--configuration",
        $Configuration,
        "--framework",
        $framework,
        "--nologo",
        "-p:CopyLocalLockFileAssemblies=true"
    )
}

Write-Host ""
Write-Host "TableTop backend build completed successfully." `
    -ForegroundColor Green