# tools/physics-reference

A small console program (C#, net8.0, referencing `core/ZSim.Core`) that rewrites the physics fixtures from the ride model:

| File | Content |
|---|---|
| `testdata/physics/reference.csv` | Steady-state speeds from `PhysicsReferenceTable.BuildCsv`: pedal power 100–400 W (step 50) × grade −10…+15 % (step 1) × total mass 60–100 kg (step 10), 910 rows, on the Reference conditions (road-hoods CdA 0.320 m², not body-scaled; dry asphalt Crr 0.0040; no wind; sea level). Columns: `power_w, grade_percent, total_mass_kg, cda_m2, crr, altitude_m, headwind_mps, speed_mps, speed_kmh`. |
| `testdata/physics/ride-physics-config.json` | `RidePhysicsConfig.Default` (every constant of the ride physics) serialised with System.Text.Json (public fields, indented). |

Run it from the repository root after every change to the model or its constants, and commit the two files with the change:

```bash
dotnet run --project tools/physics-reference
```

It also prints the four Reference anchors next to the model's values (83 kg, CdA 0.320, asphalt, no wind, sea level: 100 W → 26.1 km/h, 200 W → 33.9, 300 W → 39.4, 250 W on 5 % → 18.0; tolerance ±2 %).

Rules: the CSV is never edited by hand. The core tests (`core/ZSim.Core.Tests/Physics/PhysicsReferenceTests.cs`, `RidePhysicsConfigTests.cs`) read the committed files in place and fail when they no longer match the model, so a forgotten run shows up in `dotnet test core/`.

The project is deliberately not part of `core/ZSim.sln`, so `dotnet test core/` and `dotnet format core/` do not build it; the table logic itself lives in `ZSim.Core` (`Physics/PhysicsReferenceTable.cs`) and is covered by the core tests.

Not generated yet: acceleration and coasting curves (time series) as integration-regression fixtures; the integration is covered by the analytic tests in `RiderDynamicsTests` (standing start, clamps, energy balance) for now.
