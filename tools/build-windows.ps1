<#
.SYNOPSIS
    Builds the ZSim Windows x64 player (non-development by default), mirrors it into builds/windows/current/ and
    optionally runs it headless for a few seconds as a smoke test.
.DESCRIPTION
    Runs the Unity CLI build with ZSim.Unity.Editor.Builds.WindowsPlayer (Mono scripting backend, no development
    flags: the player opens no player-connection listener, so Windows Defender Firewall never asks for it, and shows
    no "Development Build" watermark) or, with -Development, ZSim.Unity.Editor.Builds.WindowsDebug (development
    build with the profiler and debugger connection, which makes the firewall prompt once per build folder). The
    IL2CPP shipping build needs the Windows SDK and comes later.
    Unless -NoCurrent is given, the finished build is mirrored into builds/windows/current/ so the latest player is
    always at one fixed path. Unless -NoRun is given, the player then runs with -batchmode -nographics for
    -SmokeSeconds seconds and the ZSim lines of its log are printed (the runtime initialisation and the frame-time
    reports), which is how an unattended check confirms that the build starts.
.PARAMETER Output
    Folder of the build relative to the repository root (default builds/windows/ZSim-player, ignored by git); the
    executable is ZSim.exe inside it.
.PARAMETER Development
    Development build (profiler, script debugging, player connection) instead of the plain player.
.PARAMETER NoCurrent
    Do not mirror the build into builds/windows/current/.
.PARAMETER NoBridge
    Skip publishing the Windows BLE bridge (tools/ble-bridge/publish.ps1) into StreamingAssets before the build.
.PARAMETER NoRun
    Build only.
.PARAMETER SmokeSeconds
    How long the headless smoke run lasts (default 20).
.PARAMETER NoTestTools
    Build without the test tools: Assets/csc.rsp, which defines ZSIM_TEST_TOOLS, is moved aside for
    the build and put back afterwards. Builds have the tools by default.
.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File tools/build-windows.ps1 -Output builds/windows/ZSim-demo-20261016-0810 -NoRun
#>
param(
    [string]$Output = 'builds/windows/ZSim-player',
    [switch]$Development,
    [switch]$NoCurrent,
    [switch]$NoBridge,
    [switch]$NoRun,
    [int]$SmokeSeconds = 20,
    [switch]$NoTestTools
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$project = Join-Path $root 'UnityProject'
if (-not (Test-Path (Join-Path $project 'ProjectSettings\ProjectVersion.txt'))) {
    Write-Error "UnityProject/ not found under $root"
    exit 1
}

$unity = (Get-Command unity -ErrorAction SilentlyContinue).Source
if (-not $unity) {
    $candidate = Join-Path $env:LOCALAPPDATA 'Unity\bin\unity.exe'
    if (Test-Path $candidate) { $unity = $candidate }
}
if (-not $unity) {
    Write-Error 'Unity CLI not found (unity on PATH or %LOCALAPPDATA%\Unity\bin\unity.exe); it is installed by Unity Hub 3.22+'
    exit 1
}

$aside = $null
Push-Location $root
try {
    # Without the test tools: the define file (and its .meta) steps aside while Unity compiles the player.
    $rsp = Join-Path $project 'Assets\csc.rsp'
    $aside = Join-Path $root 'builds\csc.rsp.aside'
    if ($NoTestTools -and (Test-Path $rsp)) {
        New-Item -ItemType Directory -Force (Split-Path $aside) | Out-Null
        Move-Item $rsp $aside -Force
        if (Test-Path "$rsp.meta") { Move-Item "$rsp.meta" "$aside.meta" -Force }
        Write-Host 'test tools: left out of this build'
    }
    if (-not $NoBridge) {
        # The BLE sidecar ships in StreamingAssets (git-ignored); the player finds it there (BridgeProcessLink).
        & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'ble-bridge\publish.ps1')
        if ($LASTEXITCODE -ne 0) {
            Write-Error "bridge publish failed ($LASTEXITCODE)"
            exit $LASTEXITCODE
        }
    }

    $exe = Join-Path $Output 'ZSim.exe'
    $method = if ($Development) { 'ZSim.Unity.Editor.Builds.WindowsDebug' } else { 'ZSim.Unity.Editor.Builds.WindowsPlayer' }
    $flavour = if ($Development) { 'development' } else { 'non-development' }
    & $unity --no-banner --no-color --non-interactive build $project --target StandaloneWindows64 `
        --execute-method $method --output-path $exe --allow-dirty-build --timeout 3600
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    if (-not (Test-Path $exe)) {
        Write-Error "build reported success but $exe is missing"
        exit 1
    }
    $size = [math]::Round(((Get-ChildItem $Output -Recurse -File | Measure-Object -Property Length -Sum).Sum) / 1MB, 1)
    Write-Host "Build: $exe ($size MB in $Output, $flavour build)"

    if (-not $NoCurrent) {
        $current = Join-Path $root 'builds\windows\current'
        robocopy (Resolve-Path $Output).Path $current /MIR /NFL /NDL /NJH /NJS /NP | Out-Null
        if ($LASTEXITCODE -ge 8) {
            Write-Error "mirror into $current failed (robocopy $LASTEXITCODE)"
            exit 1
        }
        Write-Host "Current: $current\ZSim.exe (mirror of $Output)"
    }
    if ($NoRun) { exit 0 }

    $log = Join-Path $Output 'smoke-run.log'
    Remove-Item $log -ErrorAction SilentlyContinue
    $player = Start-Process -FilePath (Resolve-Path $exe) -ArgumentList @('-batchmode', '-nographics', '-logFile', "`"$((Resolve-Path $Output).Path)\smoke-run.log`"") -PassThru
    Write-Host "smoke run: pid $($player.Id) for $SmokeSeconds s"
    $player.WaitForExit($SmokeSeconds * 1000) | Out-Null
    if (-not $player.HasExited) {
        Stop-Process -Id $player.Id -Force
        Write-Host 'smoke run: player stopped after the time limit (expected)'
    } else {
        Write-Host "smoke run: player exited by itself with code $($player.ExitCode)"
    }
    Start-Sleep -Seconds 1
    if (Test-Path $log) {
        Write-Host "--- ZSim lines of $log ---"
        Select-String -Path $log -Pattern '\[App\]|\[Benchmark\]|\[Quality\]|Exception|error' | ForEach-Object { $_.Line } | Select-Object -First 40
    } else {
        Write-Error 'smoke run: no log file was written'
        exit 1
    }
} finally {
    if ($aside -and (Test-Path $aside)) {
        Move-Item $aside $rsp -Force
        if (Test-Path "$aside.meta") { Move-Item "$aside.meta" "$rsp.meta" -Force }
    }
    Pop-Location
}
