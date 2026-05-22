param(
    [string]$ModName = "SE-MCP Bridge"
)

$ErrorActionPreference = "Stop"

$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$Source = Join-Path $Root "se-workshop-mod"
$ModsRoot = Join-Path $env:APPDATA "SpaceEngineers\Mods"
$Destination = Join-Path $ModsRoot $ModName

if (-not (Test-Path -LiteralPath $Source -PathType Container)) {
    throw "Source mod folder not found: $Source"
}

New-Item -ItemType Directory -Force -Path $ModsRoot | Out-Null

$sourceResolved = (Resolve-Path -LiteralPath $Source).Path
$destinationResolved = $null

if (Test-Path -LiteralPath $Destination) {
    $destinationResolved = (Resolve-Path -LiteralPath $Destination).Path
}

if ($destinationResolved -eq $sourceResolved) {
    Write-Host "Local mod is already linked to the workspace folder:"
    Write-Host "  $Destination -> $Source"
    Write-Host "No copy needed. Space Engineers will see changes from se-workshop-mod directly."
    exit 0
}

New-Item -ItemType Directory -Force -Path $Destination | Out-Null
Copy-Item -LiteralPath (Join-Path $Source "*") -Destination $Destination -Recurse -Force

Write-Host "Updated Space Engineers local mod:"
Write-Host "  Source:      $Source"
Write-Host "  Destination: $Destination"
