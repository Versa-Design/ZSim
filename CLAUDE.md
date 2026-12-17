# ZSim: Claude Code instructions

The rules, the stack, the layout and the commands are in AGENTS.md, shared with every other coding agent:

@AGENTS.md

## For Claude Code

- Read `docs/architecture.md` before a change that crosses the core and the Unity layer.
- A change in `core/` is checked with `dotnet test core/` (about a minute); do that before reaching for Unity.
- Unity batch runs and builds take minutes. Run them in the background and do one at a time: Unity locks the project.
- `docs/zbike-infinity-ble.md`, `testdata/protocol/zbike-infinity-test-vectors.json`, `UnityProject/ProjectSettings/`
  and `UnityProject/Packages/manifest.json` are not to be edited as part of other work. Ask first.
- Keep personal settings in `.claude/settings.local.json`; it is ignored by git.
