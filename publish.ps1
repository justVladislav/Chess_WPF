# Builds the archives for players. Output goes to artifacts\:
#   ChessClient-win-x64-<version>.zip  — a single ChessClient.exe + appsettings.json, no .NET install needed
#   ChessServer-<rid>-<version>.zip    — the server with its own copy of .NET
#
#   .\publish.ps1                                # version 1.0.0, Windows server
#   .\publish.ps1 -Version 1.0.1 -ServerRuntime linux-x64

param(
    [string]$Version = '1.0.0',
    [string]$ServerRuntime = 'win-x64'
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$out = Join-Path $root 'artifacts'

function Invoke-Publish([string]$Project, [string]$Runtime, [string]$Target, [string[]]$Extra) {
    $dir = Join-Path $out $Target
    # DebugType=None: no .pdb, players do not need debug files
    dotnet publish (Join-Path $root $Project) -c Release -r $Runtime --self-contained `
        "-p:Version=$Version" '-p:DebugType=None' -o $dir @Extra
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed: $Project" }

    $zip = Join-Path $out "$Target-$Version.zip"
    Compress-Archive -Path (Join-Path $dir '*') -DestinationPath $zip -Force
    Write-Host "OK $zip"
}

if (Test-Path $out) { Remove-Item $out -Recurse -Force }

# Client: a single exe. WPF native libraries go inside too, otherwise they land next to it.
# Compression roughly halves the exe at the cost of a slightly slower start.
Invoke-Publish 'Chess.Wpf\Chess.Wpf.csproj' 'win-x64' 'ChessClient-win-x64' @(
    '-p:PublishSingleFile=true',
    '-p:IncludeNativeLibrariesForSelfExtract=true',
    '-p:EnableCompressionInSingleFile=true')

# Server: a regular folder; the port is set in appsettings.json (Kestrel:Endpoints)
Invoke-Publish 'Chess.Server\Chess.Server.csproj' $ServerRuntime "ChessServer-$ServerRuntime" @()
