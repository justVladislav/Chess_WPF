# Сборка для раздачи (F2). Результат — в artifacts\:
#   ChessClient-win-x64-<версия>.zip  — один ChessClient.exe + appsettings.json, .NET ставить не нужно
#   ChessServer-<rid>-<версия>.zip    — сервер со своей копией .NET
#
#   .\publish.ps1                                # версия 1.0.0, сервер под Windows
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
    # DebugType=None — без .pdb: игроку файлы отладки не нужны
    dotnet publish (Join-Path $root $Project) -c Release -r $Runtime --self-contained `
        "-p:Version=$Version" '-p:DebugType=None' -o $dir @Extra
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed: $Project" }

    $zip = Join-Path $out "$Target-$Version.zip"
    Compress-Archive -Path (Join-Path $dir '*') -DestinationPath $zip -Force
    Write-Host "OK $zip"
}

if (Test-Path $out) { Remove-Item $out -Recurse -Force }

# Клиент: один exe. Нативные библиотеки WPF тоже внутри, иначе они лягут рядом.
# Сжатие уменьшает exe примерно вдвое ценой чуть более долгого запуска.
Invoke-Publish 'Learning_C#\Learning_CSharp.csproj' 'win-x64' 'ChessClient-win-x64' @(
    '-p:PublishSingleFile=true',
    '-p:IncludeNativeLibrariesForSelfExtract=true',
    '-p:EnableCompressionInSingleFile=true')

# Сервер: обычная папка; порт задаёт appsettings.json (Kestrel:Endpoints)
Invoke-Publish 'Chess.Server\Chess.Server.csproj' $ServerRuntime "ChessServer-$ServerRuntime" @()
