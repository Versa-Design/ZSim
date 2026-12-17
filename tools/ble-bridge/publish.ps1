# Publishes ZSim.BleBridge.exe (the Windows BLE sidecar, PROTOCOL.md) self-contained, single-file, win-x64 into
# UnityProject/Assets/StreamingAssets/BleBridge/, where a Windows player finds it (BridgeProcessLink.FindExecutable).
# The output is git-ignored: it is rebuilt from source, before every Windows player build. No Windows SDK is needed;
# the Windows Runtime projection and the win-x64 runtime come from NuGet.
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools/ble-bridge/publish.ps1 [-Configuration Release] [-Output <dir>]
#
# Size (16 Oct 2026, .NET SDK 10.0.402, net8.0-windows10.0.19041.0, compressed single file): see PROTOCOL.md, "Building".
param(
    [string]$Configuration = 'Release',
    [string]$Output
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$project = Join-Path $PSScriptRoot 'ZSim.BleBridge.csproj'
if (-not $Output) {
    $Output = Join-Path $root 'UnityProject\Assets\StreamingAssets\BleBridge'
}

New-Item -ItemType Directory -Force -Path $Output | Out-Null
# Remove what an earlier publish left; keep Unity's .meta files so their GUIDs stay stable.
Get-ChildItem -Path $Output -File | Where-Object { $_.Extension -ne '.meta' } | Remove-Item -Force

& dotnet publish $project --nologo -c $Configuration -r win-x64 --self-contained true -o $Output `
    -p:PublishSingleFile=true `
    -p:EnableCompressionInSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=embedded
if ($LASTEXITCODE -ne 0) {
    Write-Error "dotnet publish failed with exit code $LASTEXITCODE"
    exit $LASTEXITCODE
}

$exe = Join-Path $Output 'ZSim.BleBridge.exe'
if (-not (Test-Path $exe)) {
    Write-Error "dotnet publish produced no ZSim.BleBridge.exe in $Output"
    exit 1
}

$files = @(Get-ChildItem -Path $Output -File | Where-Object { $_.Extension -ne '.meta' })
foreach ($file in $files) {
    '{0,-24} {1,8:N1} MB' -f $file.Name, ($file.Length / 1MB)
}

# Smoke test: the published bridge answers --help without a .NET install on the PATH.
$usage = & $exe --help 2>&1 | Select-Object -First 1
if ($LASTEXITCODE -ne 0) {
    Write-Error "the published bridge did not start (exit code $LASTEXITCODE)"
    exit 1
}

"published $exe ($([math]::Round((Get-Item $exe).Length / 1MB, 1)) MB): $usage"
exit 0
