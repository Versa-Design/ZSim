<p align="center">
  <img src="UnityProject/Assets/ZSim/Art/Brand/zycle-horizontal-color-transparent.png" alt="Zycle" width="340">
</p>

<h1 align="center">ZSim</h1>

<p align="center">
  <b>Zycle's open-source 3D indoor-cycling simulator for the ZBike 2.0 and the ZBike Infinity.</b><br>
  Ride, train and race in generated worlds, alone or with up to four riders on one screen. Works completely offline.
</p>

<p align="center">
  Windows · Android · iOS planned &nbsp;|&nbsp; Unity 6.3 LTS (URP) &nbsp;|&nbsp; English and Spanish &nbsp;|&nbsp; Apache 2.0 &nbsp;|&nbsp; 2,788 core tests
</p>

<p align="center">
  <img src="docs/media/readme/hero-race-start.jpg" alt="Start of a 41-rider race in ZSim" width="100%">
</p>

## Download

Ready-to-install builds are in the [Release](Release/) folder: a Windows installer (Windows 10 or 11) and an Android
APK (Android 10 or later). No Unity or developer tools needed. The same files are attached to the
[latest release](https://github.com/Versa-Design/ZSim/releases).

## What it is

ZSim connects to a Zycle smart bike over Bluetooth, reads the rider's power and cadence, and moves an avatar through a
3D world with a physics model that accounts for gradient, weight, aerodynamics, rolling resistance and drafting. The
bike receives the slope back, so climbs feel like climbs, and the virtual gears of the ZBike shift from the levers as
they do on the road.

It needs no account and no connection: routes, workouts, rides and profiles live on the device.

The whole app is here, under the Apache License 2.0, so that anyone can build it, change it and make their own app
from it: see [Make it your own](#make-it-your-own) and [Build and test](#build-and-test).

> The pictures below come from the Windows builds of December 2026; the menus have changed a little since some of
> them were taken. The app is available in English and Spanish.

## Riding

| | |
|---|---|
| <img src="docs/media/readme/ride-pace-partner.jpg" alt="Riding with a pace partner group"> | <img src="docs/media/readme/ride-race.jpg" alt="Racing"> |
| **Pace partners and group rides.** Six pacers at fixed W/kg, companions and passing traffic. Stay on a wheel and the draft lowers the resistance on the bike. | **Races.** Up to 40 computer riders with their own strengths, fatigue and tactics, sprint and mountain points, and a results table. |
| <img src="docs/media/readme/ride-junction.jpg" alt="Choosing a road at a junction"> | <img src="docs/media/readme/race-results.jpg" alt="Race results"> |
| **Roads that fork.** Pick a turn at a junction with the bike's buttons. Segments, laps and personal bests are timed as you go. | **Results.** Position, gaps and points when the race ends. |

Ride modes: free ride, route, pace partner, structured workout, FTP and ramp tests, race, time trial against your own
ghost, and Watt Lock (hold a power target whatever the slope).

The head-up display comes in three presets (minimal, standard, data-rich): power, W/kg and zone, cadence, heart rate,
speed, gradient with the profile ahead, a minimap, the riders nearby and the current gear.

## Several riders on one screen

<p align="center">
  <img src="docs/media/readme/split-4.jpg" alt="Four riders on a split screen" width="100%">
</p>

| | |
|---|---|
| <img src="docs/media/readme/split-2.jpg" alt="Two riders on a split screen"> | **Two to four bikes, one screen.** Each rider pairs their own ZBike and gets their own view, position and data. Ride together, or race by distance or by time, with optional boosts picked up at gates on the road. Made for a shop floor, a club evening or a living room with more than one trainer. |

## Worlds and routes

| | |
|---|---|
| <img src="docs/media/readme/world-coast.jpg" alt="Mediterranean Coast world"> | <img src="docs/media/readme/world-valleys.jpg" alt="Northern Valleys world"> |
| **Mediterranean Coast.** Pines, orange groves, a marsh, a headland and a town, with a road network and junctions. | **Northern Valleys.** Green mountain roads, hairpins and a village, with climbs above 10 %. |
| <img src="docs/media/readme/world-city.jpg" alt="City circuit from the handlebar camera"> | <img src="docs/media/readme/world-famous-climb.jpg" alt="A famous climb"> |
| **City circuits.** Short, fast laps for criteriums and sprints. | **Famous climbs.** Twelve well-known mountain passes and two city finales as profile approximations (not the official routes). |

<p align="center">
  <img src="docs/media/readme/routes.jpg" alt="The route library" width="100%">
</p>

The route library shows each route with its profile, distance and ascent, and starts it in any mode. Your own GPX files
become routes too: copy them into the routes folder and they appear under Custom. Several cameras while riding, among
them behind the rider, drone and handlebar.

## Rider and bike

| | |
|---|---|
| <img src="docs/media/readme/garage-kit.jpg" alt="Garage: kit"> | <img src="docs/media/readme/garage-bike.jpg" alt="Garage: bike"> |
| **Kit and rider.** Jerseys, bibs, socks, shoes, gloves, glasses, helmets and hair, plus height, weight and build. | **Bikes, wheels and tyres.** Endurance, aero, time-trial, gravel, mountain and classic steel frames. The panel shows what each choice changes: drag, rolling resistance, weight and the speed at 250 W. |

## Training

| | |
|---|---|
| <img src="docs/media/readme/workouts.jpg" alt="Workout library"> | <img src="docs/media/readme/workout-builder.jpg" alt="Workout builder"> |
| **Workout library.** Thirty built-in sessions by goal, the 20-minute FTP test and the ramp test, all in ERG mode from your FTP. | **Workout builder.** Drag blocks onto a timeline (warm-up, steady, intervals, ramp, free ride, cool-down) and ride it. Workouts import from and export to `.zwo` files. |

## After the ride

<p align="center">
  <img src="docs/media/readme/ride-summary.jpg" alt="Ride summary" width="100%">
</p>

Every ride ends with a summary: time, distance, ascent, average and normalised power, intensity, training load, the
power curve, time in zones, segments and laps. Rides are kept in the history and saved as standard FIT files that
training platforms accept.

## Getting on the bike

| | |
|---|---|
| <img src="docs/media/readme/home.jpg" alt="Home screen"> | <img src="docs/media/readme/devices.jpg" alt="Devices screen"> |
| **Home.** Continue the last route, or go to rides, workouts, the garage, history, devices and settings. Every menu also works from the bike's own buttons. | **Devices.** Finds Zycle smart bikes and a heart-rate monitor over Bluetooth, and reconnects by itself if the link drops. |

- **Bikes:** ZBike 2.0 and ZBike Infinity (virtual gears, slope simulation, ERG mode); other Zycle trainers ride without the gear readout. A demo bike rides without any hardware. Heart-rate straps, armbands and watches that broadcast over Bluetooth.
- **Windows 10/11:** Bluetooth goes through a small companion process shipped with the app (`tools/ble-bridge`); no drivers, no firewall prompts.
- **Android 10 or later** (arm64): phones and tablets, with a Bluetooth plugin written for the app.
- **Languages:** English and Spanish, metric or imperial.

> **Firmware 1.42.** ZBike Infinity firmware 1.42 will be released shortly, and ZSim already accounts for it: the
> handlebar buttons as menu keys and boosts (Button Event) and the rider's weight sent to the bike (Set Masses) need
> it. On earlier firmware ZSim rides normally without those two.

## Under the hood

| Part | What it holds |
|---|---|
| [`core/`](core/) | Everything that is not graphics, as plain C# with no Unity dependency: Bluetooth protocol codecs, gears, the device layer, physics, the trainer controller, routes, workouts, computer riders, the ride engine, FIT files and ride summaries. 2,788 NUnit tests; the simulation is deterministic (injected clock and random, fixed 20 ms step). |
| [`UnityProject/`](UnityProject/) | The Unity 6.3 LTS project (URP): menus, the head-up display, the generated worlds, avatars and the garage, split screen. Unity compiles `core/` as a local package. |
| [`tools/`](tools/) | Build scripts for Windows and Android, the Windows Bluetooth bridge, the physics reference generator, an asset importer. |
| [`testdata/`](testdata/) | Protocol test vectors, physics references, sample routes, workouts, the garage catalogue and a FIT file. |
| [`docs/`](docs/) | The architecture, how to build, the Bluetooth guide of the ZBike Infinity, the route format and the licences. |

The rider's speed always comes from measured power through the physics model, never from the bike's own speed value,
so every rider is treated the same way whatever trainer they use.

## Status

ZSim is at version 1.0 (December 2026).

- Built and tested on Windows; ridden with real ZBike Infinity and ZBike 2.0 bikes through the Windows build.
- The Android build runs on tablets; Bluetooth on Android is still being verified with a bike.
- iOS is planned and has no Bluetooth transport yet.
- Riding with other people over the internet is not part of this version: sharing a ride means the split screen.

## Build and test

You need:

- **Unity 6000.3.26f1** (6.3 LTS) with the Windows build support, and the Android build support for the APK.
- **Unity Hub 3.22 or later**: it installs the `unity` command-line tool that the build scripts call.
- **The .NET 8 SDK** (or later) for the core, its tests and the Windows Bluetooth bridge.
- Windows 10 or 11 with PowerShell. The core and its tests also build on Linux and macOS.

```powershell
# Core tests (about a minute)
dotnet test core/

# Windows player, then a 20-second smoke run
powershell -NoProfile -ExecutionPolicy Bypass -File tools/build-windows.ps1 -Output builds/windows/ZSim-mine

# Android APK (arm64, signed with the debug key, sideloadable)
powershell -NoProfile -ExecutionPolicy Bypass -File tools/build-android.ps1 -NoInstall -Output builds/android/ZSim-mine.apk

# A real bike on Windows, without Unity
dotnet run --project tools/ble-bridge -- --console --seconds 30
```

Without a bike the app rides on its demo bike: start the player with `-zsimDemoBike`, or switch the demo bike on in
Settings (builds made with the test tools, which is the default). [docs/building.md](docs/building.md) has the first opening in the Unity editor, the Unity
tests, every script option and the player's command-line flags. `builds/` is not versioned.

## Make it your own

The licence lets you ship your own app built on ZSim. Four things make it yours:

1. **Name and application id.** `UnityProject/Assets/ZSim/Editor/M0Setup.cs` sets the company (`Zycle`), the product
   (`ZSim`) and the identifier (`eu.zycle.zsim`); change them there and in Unity's Player Settings. The Android
   plugins are in the Java package `eu.zycle.zsim` under `UnityProject/Assets/Plugins/Android/`; an app with another
   identifier still works with them, and they can be renamed together with the class names the C# side asks for.
2. **Brand.** The Zycle and RooDol logos, the team kit, the bottle and the menu video are not under the Apache
   licence ([docs/licences.md](docs/licences.md) lists the files). Replace them with your own: the logos and the app
   icon in `UnityProject/Assets/ZSim/Art/Brand/`, the textures named `Brand*`, `KitZycleOfficial` and `BottleZycle` in
   `UnityProject/Assets/ZSim/Demo/Resources/`, and `UnityProject/Assets/ZSim/Art/Video/MenuLoop.mp4`. Then build
   the scenes again (`ZSim.Unity.Editor.ZSimSetup.CreateAllScenes`), which also sets the splash and the app icons.
3. **Signing.** The repository holds no keystore, so `tools/build-android.ps1` signs with the debug key. For a
   release, create your own keystore outside the repository and run
   `tools/build-android.ps1 -Release -Keystore <file> -KeyAlias <alias>`; the script asks for the passwords and Unity
   stores none of it.
4. **Credit.** Keep the [NOTICE](NOTICE) file with whatever you distribute, and do not present your version as an
   official Zycle product.

Where to start changing things: [docs/architecture.md](docs/architecture.md).

## Documentation

| Document | Read it for |
|---|---|
| [docs/architecture.md](docs/architecture.md) | How the app is put together: the core, the Unity layer, the device layer, a ride from bike to screen, and where to change things. |
| [docs/building.md](docs/building.md) | Requirements, the first opening in Unity, builds, tests, player flags, the test tools, the Android plugins and the Windows bridge. |
| [docs/zbike-infinity-ble.md](docs/zbike-infinity-ble.md) | Zycle's ZBike Infinity Bluetooth Integration Guide, with its test vectors in `testdata/protocol/zbike-infinity-test-vectors.json`. |
| [docs/route-format.md](docs/route-format.md) | The route file format, with JSON schemas in `docs/schemas/`. |
| [tools/ble-bridge/PROTOCOL.md](tools/ble-bridge/PROTOCOL.md) | The Windows Bluetooth bridge and the line protocol between it and the app. |
| [docs/licences.md](docs/licences.md) | Third-party material and its licences, and Zycle's own brand material. |
| [AGENTS.md](AGENTS.md), [CLAUDE.md](CLAUDE.md) | House rules for the people and coding agents working on the code. |

## License

ZSim is open source under the [Apache License 2.0](LICENSE): use it, change it and share it freely, commercially or
not. If you distribute it or anything built on it, keep the [NOTICE](NOTICE) file so Zycle is credited. It comes with
no warranty, and Zycle accepts no liability for its use or misuse. The Zycle and RooDol names and logos are not
licensed for other uses.

## Credits

ZSim is developed by [Zycle](https://www.zycle.eu). The Zycle and RooDol names and logos are trademarks of their
owner.

The app uses freely licensed material: models by Kenney and a sky and textures from Poly Haven (both CC0), and the
Poppins and Liberation Sans typefaces (SIL Open Font License). Details and licence texts:
[docs/licences.md](docs/licences.md) and `UnityProject/Assets/ZSim/ThirdParty/`.
