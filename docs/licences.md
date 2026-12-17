# Third-party material in ZSim

ZSim's own code and material are under the Apache License 2.0 (`LICENSE`, `NOTICE`). This file lists everything in
the repository that ZSim did not make itself, with its licence and where the licence text sits, then the libraries a
build fetches, then Zycle's own brand material, which the Apache licence does not cover. Paths are relative to the
repository root.

## Material in the repository

| What | Where | Licence | Licence text | Obtained |
|---|---|---|---|---|
| **Poppins** Bold, Medium, Regular and Light (TrueType), by the Poppins Project Authors (Indian Type Foundry) | `UnityProject/Assets/ZSim/Art/Fonts/Poppins/` | SIL Open Font License 1.1: free to use, embed and ship with the app; it may not be sold on its own, and a changed version may not be called Poppins | `OFL.txt` beside the fonts | 7 Dec 2026 from the Google Fonts repository, `github.com/google/fonts`, `ofl/poppins` |
| **Liberation Sans** (TrueType and its TextMesh Pro font assets), © 2010 Google Corporation, © 2012 Red Hat, Inc.; the fallback font for the few characters Poppins lacks | `UnityProject/Assets/TextMesh Pro/Fonts/`, `UnityProject/Assets/TextMesh Pro/Resources/Fonts & Materials/` | SIL Open Font License 1.1 | `LiberationSans - OFL.txt` beside the font | With the TextMesh Pro essential resources of Unity UI 2.0.0 |
| **TextMesh Pro essential resources**: shaders, settings, style sheet, line-breaking tables (the EmojiOne sample sprites were removed: their licence is not stated and ZSim shows no emoji) | `UnityProject/Assets/TextMesh Pro/` | Unity Companion License, for Unity-dependent projects | `LICENSE.md` of the `com.unity.ugui` package; unity.com/legal/licenses/unity-companion-license | Imported by Unity from the Unity UI 2.0.0 package |
| Kenney **Nature Kit** 2.1 and **City Kit Suburban** 2.0 | `UnityProject/Assets/ZSim/ThirdParty/Kenney/` | CC0 1.0 (public domain) | `License.txt` in each kit | kenney.nl |
| Poly Haven sky (`spruit_sunrise`) and four texture sets (`aerial_asphalt_01`, `aerial_grass_rock`, `bark_willow_02`, `rock_boulder_dry`) | `UnityProject/Assets/ZSim/ThirdParty/PolyHaven/` | CC0 1.0 (public domain) | `LICENSE.txt` | 16 Oct 2026 from polyhaven.com |

The line icons in `UnityProject/Assets/ZSim/Demo/Resources/Icons/` are ZSim's own, drawn by
`UnityProject/Assets/ZSim/Editor/LineIcons.cs`. The routes, workouts, rider names and test data are ZSim's own.

**SHA-256 of the Poppins files as downloaded:**

| File | SHA-256 |
|---|---|
| `Poppins-Bold.ttf` (155,996 bytes) | `983676516167748b74de6f4771fb384c664fd913acb8b471122ecacf5da5ea6c` |
| `Poppins-Medium.ttf` (158,576 bytes) | `90373e7d838d32468438fc3e152dca0bdb12edcab99ea639f158790b1ba1fd05` |
| `Poppins-Regular.ttf` (160,316 bytes) | `7e65201e9b79159e2300267cc885e16c8dcef2424cdfa09a29bfb0980a94a7ba` |
| `Poppins-Light.ttf` (161,936 bytes) | `650ba57fa99d12ec40c31ccfb680be656be4497fbe14164617d67e32ffe9cd46` |
| `OFL.txt` | `6be04893d770899a015649c7aa3b582f871b272f8747a92b78b17c3e5c8b2573` |

## Libraries a build fetches (not in the repository)

| Library | Used by | Licence |
|---|---|---|
| Newtonsoft.Json 13.0.3 (NuGet) | `core/ZSim.Core` | MIT |
| NUnit 4.3.2, NUnit3TestAdapter 5.0.0, Microsoft.NET.Test.Sdk 17.13.0 (NuGet) | `core/ZSim.Core.Tests` only | MIT |
| Unity packages listed in `UnityProject/Packages/manifest.json` (Universal Render Pipeline, Input System, Cinemachine, Addressables, Splines, Localization, Unity UI and the others listed there) | `UnityProject/` | Unity Companion License or the Unity Terms of Service, as each package states; building the app needs the Unity Editor 6000.3.26f1 under a Unity licence |
| .NET 8 runtime, published into the Windows Bluetooth bridge (`tools/ble-bridge`) | the Windows player | MIT; a binary release of the Windows player should carry the runtime's third-party notices |

## Zycle's own material, not under the Apache licence

These files belong to Zycle and are in the repository only so the app builds as Zycle ships it. They are not licensed
under the Apache License 2.0 (see `NOTICE` and `UnityProject/Assets/ZSim/Art/Brand/LICENSE.txt`); a modified version
should replace them with its own.

| What | Where |
|---|---|
| Zycle logos and app icon | `UnityProject/Assets/ZSim/Art/Brand/`, `UnityProject/Assets/ZSim/Demo/Resources/BrandZycleOnDark.png`, `BrandZycleOnLight.png` |
| RooDol logo | `UnityProject/Assets/ZSim/Demo/Resources/BrandRoodol.png` |
| Zycle team kit and bottle | `UnityProject/Assets/ZSim/Demo/Resources/KitZycleOfficial.png`, `BottleZycle.png` |
| Menu video | `UnityProject/Assets/ZSim/Art/Video/MenuLoop.mp4` |
