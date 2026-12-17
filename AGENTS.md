# ZSim: rules for people and coding agents

These are the house rules of the repository. They apply to anyone changing the code, human or AI. Paths are relative
to the repository root.

## What this is

ZSim is Zycle's 3D indoor-cycling simulator for the ZBike 2.0 and the ZBike Infinity (virtual gears), for Windows and
Android, with iOS planned. It is open source under the Apache License 2.0 so that others can build their own apps on
it.

- How it is put together: [docs/architecture.md](docs/architecture.md)
- How to build, test and run it: [docs/building.md](docs/building.md)
- The Bluetooth protocol of the bike: [docs/zbike-infinity-ble.md](docs/zbike-infinity-ble.md), with its test vectors
  in `testdata/protocol/zbike-infinity-test-vectors.json`

## Stack (pinned)

- Unity 6000.3.26f1 (6.3 LTS) with URP 17.3.0, Input System 1.20.0, Cinemachine 3.1.7, Addressables 2.10.3,
  Splines 2.9.1, Localization 1.5.8, Unity UI 2.0.0 with TextMeshPro, com.unity.nuget.newtonsoft-json 3.2.2.
- `core/`: plain C# 9 on netstandard2.1, no UnityEngine. Its only NuGet package is Newtonsoft.Json 13.0.3. NUnit tests
  on net8.0.
- Unity compiles `core/ZSim.Core` as the local package `com.zycle.zsim.core` (the asmdef is in `core/ZSim.Core`).
  Unity writes a `.meta` next to every core file: commit them.
- Bluetooth: on Android the app's own Java plugin (`UnityProject/Assets/Plugins/Android/zsim-ble`); on Windows a
  companion process (`tools/ble-bridge`) that the player starts and talks to over stdin and stdout.

Do not upgrade a pinned version, add a package or add an asset as a side effect of another change. Propose it first.

## Layout

| Path | What it holds |
|---|---|
| `core/ZSim.Core/` | The app without graphics: `Protocol`, `Gears`, `Devices`, `Physics`, `Trainer`, `Routes`, `Workouts`, `Npc`, `Demo`, `Session`, `Ride`, `Local`, `Fit`, `RideSummary`, `Garage`, `Profiles`, `Quality`, `Diagnostics`, `Threading` |
| `core/ZSim.Core.Tests/` | NUnit tests, one folder per namespace; fixtures find `testdata/` by walking up |
| `UnityProject/Assets/ZSim/Runtime/` | The Unity layer: `App` (menus and flow), `Devices`, `Demo` (the ride scene and its HUD), `World` (the generated world), `Avatars`, `Split` (2 to 4 riders on one screen) |
| `UnityProject/Assets/ZSim/Editor/` | Scene builders, setup tools and the build entry points |
| `UnityProject/Assets/ZSim/Tests/` | Unity EditMode and PlayMode tests |
| `UnityProject/Assets/Plugins/Android/` | The Android manifest and the Java plugins (Bluetooth, files) |
| `testdata/` | Protocol vectors, physics references, routes, workouts, the garage catalogue, a FIT file |
| `tools/` | `build-windows.ps1`, `build-android.ps1`, `ble-bridge/`, `physics-reference/`, `import-cc0-assets.py` |
| `docs/` | Architecture, building, the Bluetooth guide, the route format and its schemas, licences |
| `builds/` | Build output; not versioned |

## Rules

**Architecture**

- Logic goes in `core/` with tests. MonoBehaviours only adapt: they read input, call the core and draw.
- The simulation is deterministic: injected clock and random source, a fixed 20 ms step, no allocations per step in
  hot paths. Do not read `DateTime.Now`, `UnityEngine.Time` or `System.Random` inside the core.
- The avatar's speed comes from measured power through the physics model, never from the bike's speed field.
- Bluetooth callbacks arrive on other threads. They go through `MainThreadQueue`; nothing touches a UnityEngine
  object from a device thread.
- Scenes are built by code (`Editor/MenuSetup.cs`, `DemoRideSetup.cs` and the others). Change the builder and run it;
  do not hand-edit a generated scene.
- Every text the rider sees is in `UnityProject/Assets/ZSim/Localization/strings.csv` or `content.csv`, in English and
  Spanish. Build the tables again after changing them.

**The bike**

- Protocol codecs must pass every vector in `testdata/protocol/`. `TryDecode` never throws and never allocates;
  `Decode` throws `ProtocolFormatException`.
- `docs/zbike-infinity-ble.md` and `testdata/protocol/zbike-infinity-test-vectors.json` are copies of Zycle's
  published package. Never edit them. New frames go into another vector file.
- Use only what Zycle's guide publishes. Anything it calls reserved is "do not send". The app names only the Zycle
  commands it sends: Version, Get Cogs, Get Race Mode, Set Masses and Get Masses.
- Never change a setting the bike stores. Race mode is the rider's choice: read it after connecting and work at the
  rate found (five notifications per second when on, one when off).
- The Infinity's gear table is built from its Get Cogs answer (ratio = chainring teeth / sprocket teeth). No Infinity
  ratios are stored in the app. The ZBike 2.0 table is fixed. Without a cogs answer the gear is not shown.
- Never hard-code the FTMS resistance or power scale. Read Supported Resistance Level Range (0x2AD6) and Supported
  Power Range (0x2AD8) at connect, and handle the control-point result 0x03 (invalid parameter) as well as 0x01,
  0x02 and 0x05.
- Control-point writes are serialised: one outstanding request, a 2 s timeout, matched to its indication.
- Simulation parameters are sent again when the grade changes by 0.1 % or more, or every second, whichever comes
  first.
- Reconnection is automatic with exponential backoff (1, 2, 4, 8 s, then every 8 s). The interface shows the state
  and never blocks on it.
- The simulated bike (`core/ZSim.Core/Demo`) is a generic model for development. Do not make it copy a real device.

**What stays out**

- No other company's protocol, service, name or mark: the app speaks the standard Bluetooth services (Fitness
  Machine, Cycling Power, Heart Rate, Device Information, Battery), Zycle's own service and the Bkool trainer
  profile that older Zycle trainers carry. Nothing else.
- No secrets, keystores, personal data or paths of somebody's machine.
- Third-party material needs a licence that allows redistribution and a row in `docs/licences.md`.
- The Zycle and RooDol brand files are in the repository so the app builds as Zycle ships it; they are not under the
  Apache licence (see `NOTICE`).

**Working method**

- Plan before a change that touches more than three files, and keep to the plan.
- Small diffs. No drive-by refactors, features or upgrades; list them as suggestions instead.
- Say what you verified and how, and what still needs a look in the editor or on a device.
- `testdata/physics/reference.csv` is never edited by hand: regenerate it with `tools/physics-reference`.
- Core files use LF line ends; `dotnet format core/ --verify-no-changes` must stay clean for the files you touch.

## Commands

Run from the repository root.

```powershell
# Core: tests, format check, physics reference files
dotnet test core/
dotnet format core/ --verify-no-changes
dotnet run --project tools/physics-reference

# Unity in batch mode (replace the path with your editor's; -Wait because Unity is a windowed program)
$unity = "C:\Program Files\Unity\Hub\Editor\6000.3.26f1\Editor\Unity.exe"
New-Item -ItemType Directory -Force builds/tests | Out-Null
Start-Process $unity -Wait -ArgumentList "-batchmode -quit -nographics -projectPath UnityProject -executeMethod ZSim.Unity.Editor.ZSimSetup.CreateAllScenes -logFile builds/setup.log"
Start-Process $unity -Wait -ArgumentList "-batchmode -nographics -projectPath UnityProject -runTests -testPlatform EditMode -testResults `"$PWD\builds\tests\EditMode.xml`" -logFile builds/tests/editmode.log"
Start-Process $unity -Wait -ArgumentList "-batchmode -projectPath UnityProject -runTests -testPlatform PlayMode -testResults `"$PWD\builds\tests\PlayMode.xml`" -logFile builds/tests/playmode.log"

# Builds (need the Unity command-line tool that Unity Hub 3.22+ installs)
powershell -NoProfile -ExecutionPolicy Bypass -File tools/build-windows.ps1 -Output builds/windows/ZSim-<name> -SmokeSeconds 20
powershell -NoProfile -ExecutionPolicy Bypass -File tools/build-android.ps1 -NoInstall -Output builds/android/ZSim-<name>.apk

# A real trainer on Windows without Unity
dotnet run --project tools/ble-bridge -- --console --seconds 30
```

The PlayMode run takes about nine minutes and the Windows build about eight. Unity allows one instance per project:
close the editor before a batch run.
