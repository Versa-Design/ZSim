# ZSim architecture

How the app is put together, for someone about to change it. Paths are relative to the repository root.

## The two halves

ZSim is split in two on purpose.

- **`core/ZSim.Core`** is the app without graphics: the Bluetooth protocol, the device layer, the physics, the ride
  engine, routes, workouts, computer riders, FIT files and ride summaries. It is plain C# with no Unity dependency,
  so it builds and tests with `dotnet` alone, in about a minute.
- **`UnityProject/`** is the thin layer that shows it: menus, the head-up display, the generated worlds, avatars and
  the split screen. Unity compiles `core/ZSim.Core` as a local package, so there is one copy of the code.

The rule that keeps this working: logic goes in the core with tests, and MonoBehaviours only adapt. If you are about
to put a formula, a state machine or a file format into a MonoBehaviour, it belongs in the core.

## A ride, from the bike to the screen

1. **The bike notifies.** A ZBike sends power and cadence once a second, or five times a second with race mode on.
   `core/ZSim.Core/Devices/ZBike/ZBikeDeviceController.cs` receives it through the platform's Bluetooth transport.
2. **The Unity adapter reads it.** `Runtime/Devices/ZBikeDevice` (a real bike) and `SimulatedBikeDevice` (the demo
   bike) implement `IBikeDevice`, the one seam the ride knows. `DeviceManager` owns the connected devices.
3. **The ride engine steps.** `core/ZSim.Core/Ride/RideEngine.cs` advances in fixed 20 ms steps: it takes the latest
   power, runs the physics (`Physics/RideForceModel`, `RiderDynamics`, `DraftModel`) for the player and every computer
   rider, and moves them along the route (`Routes/RouteTrack`). The speed always comes from power through the
   physics, never from the bike's own speed value.
4. **The trainer gets the road back.** `Trainer/TrainerController` turns the slope, the draft and the ride mode into
   commands (simulation parameters, a power target or a resistance level), which go out through the device
   controller's serialised control-point queue.
5. **The scene draws it.** `Runtime/Demo/DemoRideController` (the ride scene, whatever the ride mode) interpolates
   the riders between engine steps, drives the cameras and feeds the HUD (`Runtime/Demo/DemoHud`).
6. **The ride is saved.** At the end `Fit/` writes a FIT activity file and `RideSummary/` computes the statistics the
   summary screen and the history show.

The engine is deterministic: the clock (`Session/IClock`) and the random source (`Session/IRandomSource`) are
injected. `Ride/HeadlessRide` runs a complete ride with the simulated bike and no screen, which is how most of the
ride is tested.

## The core, namespace by namespace

| Namespace | What it holds |
|---|---|
| `Protocol` | Codecs for what goes over Bluetooth: `Ftms`, `CyclingPower`, `HeartRate`, `Dis` (device information), `Zycle` (Zycle's own service) and `Btp` (the Bkool trainer profile of older Zycle trainers). Each has `TryDecode` (never throws) and `Decode`. |
| `Devices` | The device layer above a transport: scanning, connecting, the configuration sequence, reconnection, the control-point queue. `ZBike/` for trainers, `HeartRate/` for sensors, `Ble/` for the transport interfaces, `Android/` and `Bridge/` for the two transports. |
| `Gears` | The gear table: built from the bike's chainrings and sprockets on an Infinity, fixed on a ZBike 2.0. |
| `Physics` | The force model, rider dynamics, drafting and the constants (`RidePhysicsConfig`). |
| `Trainer` | What to tell the trainer: simulation, ERG, resistance, the ERG low-cadence guard. |
| `Ride` | The ride engine and its parts: modes, laps and segments, races, boosts, personal bests, ghosts, the telemetry buffer. |
| `Routes` | The route model and file format, GPX import, generated climbs (`Generation/`), the two hand-laid road networks (`Worlds/`) and the route library. |
| `Workouts` | The workout model, the built-in library, FTP tests, the session state machine, the builder's draft model and `.zwo` files. |
| `Npc` | Computer riders: personalities, the brain that decides power and lane every step, race fields, pace partners. |
| `Demo` | The simulated bike and its virtual rider, for development without hardware. A generic model, not a copy of a real bike. |
| `Local` | Split screen: the lobby that seats riders and the pane layout. |
| `Session` | Clock and random interfaces, rider snapshots and their interpolation between steps. |
| `Fit`, `RideSummary` | FIT files, and the statistics of a ride (normalised power, zones, power curve, laps). |
| `Garage`, `Profiles` | The rider's kit and bikes with their effect on the physics, and rider profiles (FTP, weight, zones, units). |
| `Quality` | Rendering tiers and what each device starts on, the adaptive render scale and frame statistics. |
| `Diagnostics`, `Threading` | The structured logger, and `MainThreadQueue`, which carries device callbacks to the simulation's thread. |

Tests mirror these folders under `core/ZSim.Core.Tests/`.

## The device layer

```
ZBikeDeviceController          scan, connect, configure, reconnect, control writes
        |
IBleScanner / IBleConnector / IGattClient     the transport interfaces (core/ZSim.Core/Devices/Ble)
        |
  +-----+--------------------+
  |                          |
AndroidBleClient          BridgeClient
  |                          |
Java plugin (zsim-ble)    ZSim.BleBridge.exe (tools/ble-bridge), over stdin and stdout
```

- On **Android** the transport is the app's own Java plugin, `UnityProject/Assets/Plugins/Android/zsim-ble`.
- On **Windows** it is a small companion process, `tools/ble-bridge`, which uses the Windows Runtime Bluetooth API.
  Its line protocol is in [tools/ble-bridge/PROTOCOL.md](../tools/ble-bridge/PROTOCOL.md).
- **iOS** has no transport yet. Adding one means implementing the three interfaces of `Devices/Ble/IBlePlatform.cs`.
- In tests the transport is a fake bike (`core/ZSim.Core.Tests/Devices/Fakes`), so the whole configuration and
  reconnection logic runs without a radio.

What the app uses of a ZBike:

- Fitness Machine Service for telemetry and control, with the ranges read from the bike at connect.
- Zycle's own service for the gear in use, the handlebar buttons, and five commands:
  Version, Get Cogs, Get Race Mode, Set Masses and Get Masses. The app never changes a setting the bike stores.
- On a ZBike 2.0 without Zycle's service, the Bkool trainer profile for the gear readout.

[docs/zbike-infinity-ble.md](zbike-infinity-ble.md) is Zycle's guide to the protocol. Only what it publishes is used.

## The Unity layer

| Folder (`UnityProject/Assets/ZSim/`) | What it holds |
|---|---|
| `Runtime/App` | The flow between scenes (`AppFlow`), Home and its panels, the Routes screen, the Garage, the workout builder, ride summary and history, localisation (`Loc`), the test tools. |
| `Runtime/Devices` | `DeviceManager`, the `IBikeDevice` adapters, the Devices screen, and the two transports' Unity sides (`Android/`, `Windows/`). |
| `Runtime/Demo` | The ride scene: `DemoRideController`, the HUD, the computer riders on screen, the minimap, cameras, the scripted capture. The name is historical; every ride runs here. |
| `Runtime/World` | The world generated at ride start from a route: ground, road, vegetation, villages and towns, water, sky, spectators. Presentation only: nothing here affects the simulation. |
| `Runtime/Avatars` | The rider and the bike built in code from the garage's choices. |
| `Runtime/Split` | Two to four riders on one screen: the lobby, a camera and a HUD per pane, boosts. |
| `Editor` | Scene builders and setup: `ZSimSetup` (everything), `MenuSetup`, `DemoRideSetup`, `LocalizationSetup`, `FontSetup`, `BrandSetup`, `M0Setup` (quality tiers and project identity), and `Builds` (the build entry points). |
| `Localization` | `strings.csv` and `content.csv`, the source of every text, and the tables built from them. |
| `Scenes` | `Home`, `Devices`, `Routes`, `Garage`, `DemoRide` (the ride) and `Benchmark`. All generated by the builders. |
| `Tests` | EditMode and PlayMode tests. |

The scenes are generated: to change a menu, change its builder in `Editor/` and run it. The ride's world is not in a
scene at all; it is built when the ride starts.

## Where the rider's data lives

Everything is local, under Unity's `Application.persistentDataPath`:

| File or folder | What |
|---|---|
| `profiles.json` | Riders: name, FTP, weight, height, zones, units |
| `garage.json` | Each rider's presets of kit and bike |
| `rides/` | One FIT file and one summary per ride, with `index.json` |
| `personal-bests.json`, `ghosts/` | Best times per route and segment, and the rides behind them |
| `routes/` | The rider's own GPX and route files, listed under Custom |
| `workouts/` | The rider's own workouts |

## Where to change things

| To do this | Start here |
|---|---|
| Add a route | A GPX or a route file ([docs/route-format.md](route-format.md)) in the rider's `routes/` folder needs no code. Built-in routes: `core/ZSim.Core/Routes/Library` and `Routes/Worlds`. |
| Add a workout | `core/ZSim.Core/Workouts/WorkoutLibrary*.cs`, with its text in `Localization/content.csv`. |
| Change how riding feels | `core/ZSim.Core/Physics/RidePhysicsConfig.cs` and `Trainer/TrainerPolicyConfig`, then `tools/physics-reference` to regenerate the reference files. |
| Change the computer riders | `core/ZSim.Core/Npc` (`NpcBrain`, `NpcBrainTuning`, `RaceFieldGenerator`). |
| Change a menu | Its builder in `UnityProject/Assets/ZSim/Editor` and its screen class in `Runtime/App`. |
| Change the HUD | `Editor/DemoHudBuilder.cs` and `Runtime/Demo/DemoHud.cs`. |
| Change the world's look | `Runtime/World` and the shaders in `UnityProject/Assets/ZSim/Demo/Resources`. |
| Add kit or a bike | `core/ZSim.Core/Garage/GarageContent.cs` and `testdata/garage/catalog.json`. |
| Support another trainer | `core/ZSim.Core/Protocol/Dis/BikeModel.cs` (recognition) and `Devices/ZBike/BikeCapabilities.cs`. |
| Add a language | A column in the two CSV files and a locale in `Editor/LocalizationSetup.cs`. |
| Add a platform's Bluetooth | The interfaces in `core/ZSim.Core/Devices/Ble`, then a `BlePlatform` case in `Runtime/Devices`. |
