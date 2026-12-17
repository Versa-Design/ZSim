# ZSim route format (`route.json`)

**Status:** draft 1, 16 October 2026. **Machine-readable schema:** `schemas/route.schema.json` (identical to the schema printed in section 11; edit the file first). **Producers:** the GPX and FIT importer, the world authoring tools (EasyRoads3D export), the Any-Route generator, the minimap baker. **Consumers:** `RouteTrack` in `ZSim.Core` (physics lookups, NPC placement, HUD), the world validator, the recorder (segments, laps). The format is the single contract between content and the ride engine: the runtime never depends on the authoring tool.

## 1. Conventions

| Topic | Rule |
|---|---|
| Encoding | UTF-8, LF, no BOM; extension `.route.json`; file name `<id>.route.json` |
| Units | metres, degrees, percent; time of day as `HH:MM` local solar time |
| Coordinates | the Unity world frame: `x` east, `y` up, `z` north, metres, left-handed. **`y` is the elevation above sea level**, so air density uses it directly |
| Distance `s` | metres along the centre line, **measured on the 3D polyline** (slope distance), increasing in the direction of travel; `s = 0` at the first sample |
| Grade | percent, rise over horizontal run, see section 3 |
| Lateral position | metres to the right of the centre line in the direction of travel; riders use −2.5 to +2.5 m |
| Numbers | at most 2 decimals for `s`, `x`, `y`, `z`, `grade`, `width`, 1 for `bank` |
| Versions | `schema` names the format (`zsim-route/1`); `version` counts revisions of the route's content and increases whenever the geometry changes (personal bests are stored with the route version) |
| Localisation | `name` is the English default; the app looks up `route.<id>.name` in the string tables first |

## 2. Top-level fields

| Field | Type | Req. | Meaning |
|---|---|---|---|
| `schema` | `"zsim-route/1"` | no | Format identifier; written by every tool, optional when reading older files |
| `$schema` | string | no | Editor hint, e.g. `urn:zycle:zsim:route:1` |
| `id` | string `^[a-z][a-z0-9_]{1,63}$` | yes | Stable identifier, also the key for PBs and junction targets |
| `name` | string, 1 to 80 | yes | Display name |
| `world` | string | yes | World package id (`w1`, `w2`, `w3`, `anyroute`) |
| `version` | integer ≥ 1 | yes | Content revision |
| `lengthM` | number | yes | Length of one lap in metres; equals the last sample's `s` |
| `ascentM` | number ≥ 0 | yes | Sum of the positive elevation changes of one lap |
| `direction` | `forward` or `reverse` | no | Whether the samples run along (`forward`) or against (`reverse`) the authored road direction. Reverse routes are produced by the importer by reversing the samples; the field only labels them. Default `forward` |
| `loop` | boolean | no | The last sample joins the first (distance wraps at `lengthM`). Default false |
| `laps` | integer ≥ 1 | no | How many times a loop is ridden; total distance = `lengthM` × `laps` (the Town Crit is one 1.5 km lap ridden 6 times). Default 1 |
| `roadDefaults` | object | no | Values a sample inherits from (section 3) |
| `samples` | array ≥ 2 | yes | The centre line |
| `segments` | array | no | Sprints, KOMs, laps |
| `junctions` | array | no | Places where the rider can turn onto another route |
| `spawns` | array of `s` | no | Start positions; the first is the default. Default `[0]` |
| `cameras` | array | no | Landmark and drone cameras |
| `defaults` | object | no | Default time of day and weather for this route; defaults `17:30` and `clear` |
| `meta` | object | no | Provenance: `source` (`authored`, `gpx`, `fit`, `library`, `drawn`), `sourceId`, `generator`, `seed`, `biome`, `createdUtc` |

`additionalProperties` is false everywhere: an unknown key is an error, so typos are caught.

## 3. Samples

At most 5 m apart; the importer writes 5 m, or 2.5 m through tight bends.

| Field | Type | Req. | Meaning |
|---|---|---|---|
| `s` | number ≥ 0 | yes | Cumulative distance |
| `x`, `y`, `z` | numbers | yes | Position; `y` in −500 to 9000 m |
| `grade` | number −20 to 20 | yes | Smoothed gradient: the slope between `s − 2.5 m` and `s + 2.5 m` (with 5 m spacing, the mean of the two adjacent segments); `100 · Δy / √(Δs² − Δy²)`; clamped to ±20 % at import. The ride engine reads this value, it does not recompute it |
| `surface` | `asphalt`, `cobbles`, `gravel`, `dirt`, `wood` | no | Rolling-resistance class; wet roads multiply Crr by 1.10 |
| `width` | number 2 to 20 | no | Road width in metres, edge to edge, shoulders included |
| `bank` | number −45 to 45 | no | Roll in degrees; positive lowers the right edge (a right-hand bend). The velodrome uses up to 42° |
| `lanes` | 1, 3 or 5 | no | Number of lateral lane slots for NPC positioning; slot `i` (−2 to 2) is at `i × 1.25 m` |
| `cover` | `open`, `tunnel`, `bridge`, `covered` | no | Lets weather, light and audio react to tunnels and bridges |

**Inheritance.** Only `s`, `x`, `y`, `z` and `grade` must appear in every sample. A missing `surface`, `width`, `bank`, `lanes` or `cover` keeps the value of the previous sample; the first sample takes `roadDefaults`, then the built-in defaults (`asphalt`, 6.0, 0, 5, `open`). This keeps a 45 km file near 1 MB.

**Interpolation.** Position by centripetal Catmull-Rom through four neighbours (no kinks at bends); `y`, `grade`, `width` and `bank` linearly; `surface`, `lanes` and `cover` stepwise from the preceding sample. Heading is the derivative of the position spline. Lookups beyond the ends clamp, or wrap on loops.

## 4. Segments, junctions, spawns, cameras

**Segments** (`segments[]`): `id`, `type` (`sprint`, `kom`, `lap`), `startS`, `endS`, `name`, and for a `kom` an optional `category` (`4`, `3`, `2`, `1`, `HC`). A `lap` segment on a loop spans one lap (`0` to `lengthM`) and is what the recorder counts. Segments may overlap (a sprint inside a KOM).

**Junctions** (`junctions[]`): `s` where the road splits; `branches[]` with `route` (id of the target route in the same world package), `lane` (−2 to 2, the lateral slot the branch leaves from; positive is right), `toS` (entry point on the target, default 0), `turn` (`left`, `right`, `straight`, for the arrow) and `label`; `default` is `continue` or one of the branch route ids and is taken when the rider does nothing; `prompt` is the distance ahead at which the choice is offered (default 150 m). Junctions are at least 200 m apart so two prompts never overlap.

**Spawns:** `s` positions where free rides and races may start.

**Cameras:** `s`, `type` (`landmark`, `drone`), `pos` as an offset in the road frame at `s` (x right, y up, z forward, metres; the example `[10, 8, -20]` is 10 m to the right, 8 m up, 20 m behind), optional `lookAt` (`rider` or a point in the same frame), `fov` (20 to 90) and `duration` (1 to 60 s). They feed the cinematic camera.

## 5. Validator rules

JSON Schema covers shape and ranges. The importer and the world validator also enforce these; an error blocks the route, a warning is listed.

| Id | Rule | Severity |
|---|---|---|
| R001 | The first sample has `s = 0` | error |
| R002 | `s` strictly increases and consecutive samples are at most 5 m apart (warning below 0.5 m) | error |
| R003 | On a loop the last sample is within 1 m of the first and the heading differs by at most 10° | error |
| R004 | `grade` agrees with the value recomputed from `y` and `s` (section 3) within 0.5 % | warning |
| R005 | `ascentM` equals the recomputed ascent within 5 % or 5 m | error |
| R006 | Segments lie inside `[0, lengthM]`, `startS < endS`, ids are unique | error |
| R007 | Junction `s` inside the route, at least 200 m apart; every branch route exists in the world package; `default` is `continue` or a branch id | error |
| R008 | Spawns and cameras lie inside `[0, lengthM]` | error |
| R009 | `lengthM` equals the last sample's `s` within 0.5 m | error |
| R010 | The 3D distance between consecutive samples equals `Δs` within 1 % | error |
| R011 | `width` is at least 2 m, and at least 4 m where `lanes` is 3 or 5 | warning |
| R012 | Coordinates are finite and within ±100 km of the world origin | error |
| R013 | No grade above 20 % in absolute value remains after clamping, and the clamp changed fewer than 1 % of the samples (otherwise the source data is probably bad) | warning |

## 6. Producing a route

```mermaid
flowchart LR
  A["GPX / FIT / library profile / drawn profile"] --> B["Resample to 5 m (2.5 m in bends)"]
  B --> C["Smooth elevation (Savitzky-Golay), clamp grade to ±20 %"]
  C --> D["Synthesise 3D path (curvature from GPS headings, or generated from the grade)"]
  D --> E["Classify surface, width, cover"]
  E --> F["Detect hairpins, place segments, spawns, cameras"]
  F --> G["route.json + minimap texture"]
  G --> H["World validator R001-R013"]
```

Hand-made worlds export the same file from the road spline. Any-Route writes `meta.source`, `meta.biome` and `meta.seed` so the same input produces the same world. A packed binary cache of the samples may be generated for Addressables; it is an implementation detail and never replaces this format as the interchange.

## 7. Runtime contract (`RouteTrack`)

`RouteTrack` loads a route once and answers, in O(log n) with a cached segment index: `Position(s)`, `Heading(s)`, `Grade(s)`, `Surface(s)`, `Width(s)`, `Bank(s)`, `Cover(s)`, `LateralToWorld(s, lateral)`, `ProfileAhead(s, length, step)` for the HUD strip, `NextSegment(s)`, `NextJunction(s)`. The ride engine calls `Grade(s + v · t_la)` with the lookahead. All lookups are allocation-free. The class lives in `ZSim.Core` with tests: distance and position round trips, grade sampling, junction resolution, loop wrap.

## 8. The world package (informative)

A route belongs to a world package. `world.json` holds `id`, `name`, `biome`, `latitude` (for the sun path), `bounds`, `routes[]` (ids), the minimap texture reference and the 1 km tile size. Routes reference the world by `world`; junction branches reference routes by `id` inside the same package.

## 9. Example

A 60 m test route with a 5 % ramp, one sprint, one junction, two spawns and a camera; it validates against the schema and satisfies rules R001, R002 and R004 to R010 (R003 applies to loops only); it is the fixture the importer tests can start from.

```json
{
  "$schema": "urn:zycle:zsim:route:1",
  "schema": "zsim-route/1",
  "id": "ramp_60m",
  "name": "Ramp 60 m",
  "world": "w1",
  "version": 1,
  "lengthM": 60,
  "ascentM": 1.0,
  "direction": "forward",
  "loop": false,
  "laps": 1,
  "samples": [
    {"s": 0, "x": 0.0, "y": 12.3, "z": 0.0, "grade": 0.0, "surface": "asphalt", "width": 6.0, "bank": 0, "lanes": 5, "cover": "open"},
    {"s": 5, "x": 0.0, "y": 12.3, "z": 5.0, "grade": 0.0},
    {"s": 10, "x": 0.0, "y": 12.3, "z": 10.0, "grade": 0.0},
    {"s": 15, "x": 0.0, "y": 12.3, "z": 15.0, "grade": 0.0},
    {"s": 20, "x": 0.0, "y": 12.3, "z": 20.0, "grade": 2.5},
    {"s": 25, "x": 0.0, "y": 12.55, "z": 24.99, "grade": 5.01},
    {"s": 30, "x": 0.0, "y": 12.8, "z": 29.99, "grade": 5.01},
    {"s": 35, "x": 0.0, "y": 13.05, "z": 34.98, "grade": 5.01},
    {"s": 40, "x": 0.0, "y": 13.3, "z": 39.97, "grade": 2.5},
    {"s": 45, "x": 0.0, "y": 13.3, "z": 44.97, "grade": 0.0},
    {"s": 50, "x": 0.0, "y": 13.3, "z": 49.97, "grade": 0.0},
    {"s": 55, "x": 0.0, "y": 13.3, "z": 54.97, "grade": 0.0},
    {"s": 60, "x": 0.0, "y": 13.3, "z": 59.97, "grade": 0.0}
  ],
  "segments": [{"id": "ramp_sprint", "type": "sprint", "startS": 20, "endS": 40, "name": "Ramp Sprint"}],
  "junctions": [{"s": 45, "branches": [{"route": "ramp_exit", "lane": 1, "toS": 0, "turn": "right", "label": "Exit"}], "default": "continue"}],
  "spawns": [0, 30],
  "cameras": [{"s": 25, "type": "landmark", "pos": [10, 8, -20], "lookAt": "rider"}],
  "defaults": {"timeOfDay": "17:30", "weather": "clear"},
  "meta": {"source": "authored", "generator": "hand", "createdUtc": "2026-10-16T00:00:00Z"}
}
```

Optional fields beyond the minimum: `schema`, `direction`, `loop`, `laps`, `roadDefaults`, `meta`, per-sample `lanes` and `cover`, segment `category`, junction `toS`, `turn`, `label`, `prompt`, camera `lookAt`, `fov`, `duration`. All are optional.

## 10. Open points

1. `direction` labels a reversed route; that meaning is an interpretation.
2. Junction `lane` is read as the lateral slot the branch leaves from.
3. Camera `pos` is read as an offset in the road frame.
4. `lanes` as 1, 3 or 5 slots at 1.25 m, and the 200 m minimum between junctions, are proposals.

## 11. JSON Schema

```json
{
  "$schema": "https://json-schema.org/draft/2020-12/schema",
  "$id": "urn:zycle:zsim:route:1",
  "title": "ZSim route (route.json)",
  "description": "Runtime route format shared by hand-made worlds and Any-Route worlds. See docs/route-format.md for the semantics and the validator rules that JSON Schema cannot express.",
  "type": "object",
  "required": ["id", "name", "world", "version", "lengthM", "ascentM", "samples"],
  "additionalProperties": false,
  "properties": {
    "$schema": { "type": "string" },
    "schema": { "const": "zsim-route/1" },
    "id": { "type": "string", "pattern": "^[a-z][a-z0-9_]{1,63}$" },
    "name": { "type": "string", "minLength": 1, "maxLength": 80 },
    "world": { "type": "string", "pattern": "^[a-z][a-z0-9_]{0,31}$" },
    "version": { "type": "integer", "minimum": 1 },
    "lengthM": { "type": "number", "exclusiveMinimum": 0, "maximum": 300000 },
    "ascentM": { "type": "number", "minimum": 0 },
    "direction": { "enum": ["forward", "reverse"], "default": "forward" },
    "loop": { "type": "boolean", "default": false },
    "laps": { "type": "integer", "minimum": 1, "default": 1 },
    "roadDefaults": { "$ref": "#/$defs/roadProps" },
    "samples": { "type": "array", "minItems": 2, "items": { "$ref": "#/$defs/sample" } },
    "segments": { "type": "array", "default": [], "items": { "$ref": "#/$defs/segment" } },
    "junctions": { "type": "array", "default": [], "items": { "$ref": "#/$defs/junction" } },
    "spawns": { "type": "array", "default": [0], "minItems": 1, "items": { "type": "number", "minimum": 0 } },
    "cameras": { "type": "array", "default": [], "items": { "$ref": "#/$defs/camera" } },
    "defaults": {
      "type": "object",
      "additionalProperties": false,
      "properties": {
        "timeOfDay": { "type": "string", "pattern": "^([01][0-9]|2[0-3]):[0-5][0-9]$", "default": "17:30" },
        "weather": { "enum": ["clear", "scattered", "overcast", "rain", "fog"], "default": "clear" }
      }
    },
    "meta": {
      "type": "object",
      "additionalProperties": false,
      "properties": {
        "source": { "enum": ["authored", "gpx", "fit", "library", "drawn"] },
        "sourceId": { "type": "string", "maxLength": 128 },
        "generator": { "type": "string", "maxLength": 64 },
        "seed": { "type": "string", "maxLength": 64 },
        "biome": { "enum": ["mediterranean", "alpine", "gravel", "desert"] },
        "createdUtc": { "type": "string", "maxLength": 32 }
      }
    }
  },
  "$defs": {
    "roadProps": {
      "type": "object",
      "additionalProperties": false,
      "properties": {
        "surface": { "enum": ["asphalt", "cobbles", "gravel", "dirt", "wood"], "default": "asphalt" },
        "width": { "type": "number", "minimum": 2, "maximum": 20, "default": 6.0 },
        "bank": { "type": "number", "minimum": -45, "maximum": 45, "default": 0 },
        "lanes": { "enum": [1, 3, 5], "default": 5 },
        "cover": { "enum": ["open", "tunnel", "bridge", "covered"], "default": "open" }
      }
    },
    "sample": {
      "type": "object",
      "required": ["s", "x", "y", "z", "grade"],
      "additionalProperties": false,
      "properties": {
        "s": { "type": "number", "minimum": 0 },
        "x": { "type": "number" },
        "y": { "type": "number", "minimum": -500, "maximum": 9000 },
        "z": { "type": "number" },
        "grade": { "type": "number", "minimum": -20, "maximum": 20 },
        "surface": { "enum": ["asphalt", "cobbles", "gravel", "dirt", "wood"] },
        "width": { "type": "number", "minimum": 2, "maximum": 20 },
        "bank": { "type": "number", "minimum": -45, "maximum": 45 },
        "lanes": { "enum": [1, 3, 5] },
        "cover": { "enum": ["open", "tunnel", "bridge", "covered"] }
      }
    },
    "segment": {
      "type": "object",
      "required": ["id", "type", "startS", "endS", "name"],
      "additionalProperties": false,
      "properties": {
        "id": { "type": "string", "pattern": "^[a-z][a-z0-9_]{1,63}$" },
        "type": { "enum": ["sprint", "kom", "lap"] },
        "startS": { "type": "number", "minimum": 0 },
        "endS": { "type": "number", "minimum": 0 },
        "name": { "type": "string", "minLength": 1, "maxLength": 60 },
        "category": { "enum": ["4", "3", "2", "1", "HC"] }
      }
    },
    "junction": {
      "type": "object",
      "required": ["s", "branches", "default"],
      "additionalProperties": false,
      "properties": {
        "s": { "type": "number", "minimum": 0 },
        "branches": {
          "type": "array",
          "minItems": 1,
          "items": {
            "type": "object",
            "required": ["route", "lane"],
            "additionalProperties": false,
            "properties": {
              "route": { "type": "string", "pattern": "^[a-z][a-z0-9_]{1,63}$" },
              "lane": { "type": "integer", "minimum": -2, "maximum": 2 },
              "toS": { "type": "number", "minimum": 0, "default": 0 },
              "turn": { "enum": ["left", "right", "straight"] },
              "label": { "type": "string", "maxLength": 60 }
            }
          }
        },
        "default": { "type": "string", "minLength": 1, "maxLength": 64 },
        "prompt": { "type": "number", "minimum": 50, "maximum": 500, "default": 150 }
      }
    },
    "camera": {
      "type": "object",
      "required": ["s", "type", "pos"],
      "additionalProperties": false,
      "properties": {
        "s": { "type": "number", "minimum": 0 },
        "type": { "enum": ["landmark", "drone"] },
        "pos": { "type": "array", "minItems": 3, "maxItems": 3, "items": { "type": "number" } },
        "lookAt": {
          "oneOf": [
            { "const": "rider" },
            { "type": "array", "minItems": 3, "maxItems": 3, "items": { "type": "number" } }
          ]
        },
        "fov": { "type": "number", "minimum": 20, "maximum": 90 },
        "duration": { "type": "number", "minimum": 1, "maximum": 60 }
      }
    }
  }
}
```
