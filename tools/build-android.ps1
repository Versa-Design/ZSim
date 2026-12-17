<#
.SYNOPSIS
    Builds the ZSim Android debug APK, installs it on the connected phone and starts a filtered logcat.
.DESCRIPTION
    Runs the Unity CLI build with ZSim.Unity.Editor.Builds.AndroidDebug (arm64, IL2CPP, minSdk 29, development
    build), then `adb install -r` on the device listed by `adb devices` and `adb logcat` filtered on
    Unity's tag, which carries the ZSim logger lines. Requires the pinned editor with the Android module (CLAUDE.md)
    and the Unity CLI that Unity Hub installs (%LOCALAPPDATA%\Unity\bin\unity.exe).
.PARAMETER Output
    APK path relative to the repository root (default Builds/Android/ZSim-debug.apk, ignored by git).
.PARAMETER NoInstall
    Build only.
.PARAMETER NoLogcat
    Build and install, do not start logcat.
.PARAMETER Release
    Builds with ZSim.Unity.Editor.Builds.AndroidRelease instead: no Development flag, no script debugging, no watermark.
     Signed with the keystore given by -Keystore and -KeyAlias, else with the debug key,
    which installs by sideloading but not on Google Play. The project itself names no keystore, so a fork builds with
    the debug key. With a keystore the script asks for the keystore and key passwords (hidden input) unless
    ZSIM_KEYSTORE_PASS / ZSIM_KEYALIAS_PASS are already set, and hands all of it to Unity for this build only; Unity
    stores none of it.
.PARAMETER Keystore
    Release keystore file (default: the ZSIM_KEYSTORE environment variable). Keep it outside the repository.
.PARAMETER KeyAlias
    Key alias in that keystore (default: the ZSIM_KEYALIAS environment variable).
.PARAMETER NoTestTools
    Build without the test tools: Assets/csc.rsp, which defines ZSIM_TEST_TOOLS, is moved aside for
    the build and put back afterwards. Builds have the tools by default.
.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File tools/build-android.ps1
#>
param(
    [string]$Output = 'builds/android/ZSim-debug.apk',
    [switch]$NoInstall,
    [switch]$NoLogcat,
    [switch]$NoTestTools,
    [switch]$Release,
    [string]$Keystore = $env:ZSIM_KEYSTORE,
    [string]$KeyAlias = $env:ZSIM_KEYALIAS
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
$bridge = Join-Path $project 'Assets\StreamingAssets\BleBridge'
$bridgeAside = Join-Path $root 'builds\BleBridge.aside'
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
    # The Windows Bluetooth bridge (42 MB) is of no use on Android: it steps aside like the define file.
    if (Test-Path $bridge) {
        New-Item -ItemType Directory -Force (Split-Path $bridgeAside) | Out-Null
        if (Test-Path $bridgeAside) { Remove-Item -Recurse -Force $bridgeAside }
        Move-Item $bridge $bridgeAside -Force
        if (Test-Path "$bridge.meta") { Move-Item "$bridge.meta" "$bridgeAside.meta" -Force }
    }
    # Gradle updates its last APK in place and leaves the replaced entries as holes (about 45 MB more a build);
    # without it the APK is written afresh.
    $stale = Join-Path $project 'Library\Bee\Android\Prj\IL2CPP\Gradle\launcher\build\outputs\apk'
    if (Test-Path $stale) { Remove-Item -Recurse -Force $stale }
    # The release keystore, its alias and passwords: passed to this build only, cleared in the finally block.
    $askedPass = $false
    $setKeystore = $false
    if ($Release -and $Keystore) {
        if (-not (Test-Path $Keystore -PathType Leaf)) {
            Write-Error "keystore not found: $Keystore"
            exit 1
        }
        if (-not $KeyAlias) {
            Write-Error 'a keystore needs its key alias: -KeyAlias or ZSIM_KEYALIAS'
            exit 1
        }
        $setKeystore = ($env:ZSIM_KEYSTORE -ne $Keystore) -or ($env:ZSIM_KEYALIAS -ne $KeyAlias)
        $env:ZSIM_KEYSTORE = (Resolve-Path $Keystore).Path
        $env:ZSIM_KEYALIAS = $KeyAlias
    }
    if ($Release -and $Keystore -and -not $env:ZSIM_KEYSTORE_PASS) {
        $plain = { param($secure) [Runtime.InteropServices.Marshal]::PtrToStringBSTR([Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)) }
        $env:ZSIM_KEYSTORE_PASS = & $plain (Read-Host 'Keystore password' -AsSecureString)
        $alias = & $plain (Read-Host 'Key (alias) password, Enter if the same' -AsSecureString)
        $env:ZSIM_KEYALIAS_PASS = if ($alias) { $alias } else { $env:ZSIM_KEYSTORE_PASS }
        $alias = $null
        $askedPass = $true
    }
    & $unity --no-banner --no-color --non-interactive build $project --target Android `
        --execute-method $(if ($Release) { 'ZSim.Unity.Editor.Builds.AndroidRelease' } else { 'ZSim.Unity.Editor.Builds.AndroidDebug' }) --output-path $Output --allow-dirty-build --timeout 3600
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    if (-not (Test-Path $Output)) {
        Write-Error "build reported success but $Output is missing"
        exit 1
    }
    Write-Host "APK: $Output ($([math]::Round((Get-Item $Output).Length / 1MB, 1)) MB)"
    if ($NoInstall) { exit 0 }

    $adb = (Get-Command adb -ErrorAction SilentlyContinue).Source
    if (-not $adb) {
        $version = ((Get-Content (Join-Path $project 'ProjectSettings\ProjectVersion.txt') | Select-String '^m_EditorVersion: (.+)$').Matches[0].Groups[1].Value).Trim()
        $adb = "C:\Program Files\Unity\Hub\Editor\$version\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools\adb.exe"
    }
    if (-not (Test-Path $adb)) {
        Write-Error "adb not found on PATH nor in the editor's Android SDK ($adb)"
        exit 1
    }
    & $adb devices
    & $adb install -r $Output
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    if ($NoLogcat) { exit 0 }
    & $adb logcat -c
    & $adb logcat -s Unity:V
} finally {
    if ($askedPass) {
        Remove-Item Env:ZSIM_KEYSTORE_PASS, Env:ZSIM_KEYALIAS_PASS -ErrorAction SilentlyContinue
    }
    if ($setKeystore) {
        Remove-Item Env:ZSIM_KEYSTORE, Env:ZSIM_KEYALIAS -ErrorAction SilentlyContinue
    }
    if (Test-Path $bridgeAside) {
        Move-Item $bridgeAside $bridge -Force
        if (Test-Path "$bridgeAside.meta") { Move-Item "$bridgeAside.meta" "$bridge.meta" -Force }
    }
    if ($aside -and (Test-Path $aside)) {
        Move-Item $aside $rsp -Force
        if (Test-Path "$aside.meta") { Move-Item "$aside.meta" "$rsp.meta" -Force }
    }
    Pop-Location
}
