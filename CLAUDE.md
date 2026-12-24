# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

Indo Wild Hike is a 3D hiking, survival and mystery game set in Indonesia: .NET 10 for the simulation, Three.js for rendering, Blazor Hybrid for UI. The first region and its expedition are complete. `PLAN.md` holds the roadmap, `Progress.md` what has and has not been verified. The original brief (`IndoWildHike.txt`) and design document (`solution-design.md`) are in Indonesian.

## Commands

```
dotnet build IndoWildHike.slnx                        # also installs and bundles the renderer
dotnet run --project src/IndoWildHike.Desktop.WPF     # Windows; .Desktop.Photino for Linux/macOS
dotnet run --project src/IndoWildHike.Server          # co-op, http://localhost:5179

dotnet test                                           # all C# tests
tests/IndoWildHike.Tests/bin/Debug/net10.0/IndoWildHike.Tests -method "*Returning_the_gong*"   # one test, after a build
tests/IndoWildHike.Tests/bin/Debug/net10.0/IndoWildHike.Tests -class IndoWildHike.Tests.SpiritTests

cd src/IndoWildHike.Renderer && npm run typecheck && npm test
npx vitest run -t "name of the test"                  # one renderer test

dotnet run --project src/IndoWildHike.Tools -- validate lembah-kabut          # after editing content or region.json
dotnet run --project src/IndoWildHike.Tools -c Release -- bake lembah-kabut   # after editing region.json or TerrainBaker
```

Installers (needs Pillow; Inno Setup 6 for Windows), social media pictures:

```
python packaging/package.py win-x64|linux-x64|osx-arm64|osx-x64
python tools/marketing/build_posts.py                 # words in tools/marketing/posts.json; writes docs/marketing/{id,en}
```

- A running game locks the build output on Windows. Close it before building.
- Warnings are errors. Package versions are central in `Directory.Packages.props`; npm versions are pinned exactly.
- Set `IWH_DATA` to a temporary folder when launching the game for testing, so real saves are not touched.
- `IWH_SELFTEST=<file.json>` makes any build start an expedition, write a report and a picture, and quit. The release workflow relies on it.
- `build.yml` tests every push on Windows and Ubuntu; `release.yml` (by hand, or tag `v*`) builds, installs and self-tests every package, macOS included. Terrain is only baked and compared on Windows, because floating point differs in the last digit elsewhere.
- `tools/drive/drive.mjs` drives the running WPF app over the DevTools protocol and takes screenshots; usage is in `docs/en/development.md`.

## Architecture

`docs/en/architecture.md` has the full picture. What you need before changing anything:

- **C# decides, JavaScript shows, Blazor informs.** `GameSession` (Gameplay) ticks at 10 Hz and never touches UI. `GameHost` (UI, scoped) owns the session, the renderer bridge, saves and co-op, and raises `Changed` for screens derived from `GameComponent`.
- **One binary call each way per tick is the whole hot path.** Nothing that happens per frame may cross into .NET. Player movement, camera and physics (Rapier) live in TypeScript.
- **The binary format exists twice**: `Snapshot.cs` in Gameplay and `PlayerReport.cs` in Physics on one side, `core/protocol.ts` in the renderer on the other. Golden bytes in `tests/Contracts` are read by both test suites. After a deliberate change, regenerate with `IWH_UPDATE_CONTRACTS=1` on both suites, then run both without it.
- **`IndoWildHike.Physics` contains movement rules, not a physics engine.** They are shared by the game and the co-op server's plausibility check.
- **The story is data.** Quests, dialogue and co-op sharing all communicate through named facts in `src/IndoWildHike.Gameplay/Content/*.json`.
- **Randomness comes from the session's seeded `Rng`**, which is saved. Do not use `Random` in the simulation.
- **Generated files**: `worlds/*/terrain.iwh`, `src/IndoWildHike.Renderer/wwwroot/assets` (models by `tools/blender`, sound by `tools/audio`, textures by `tools/textures`) and `wwwroot/dist`. Change the generator, not the output.
- Do not quantise models: shaders compute coat patterns from exact bind-pose positions.
- The three echo photographs (`wwwroot/img/echo`) show the baked terrain. Retake them when terrain or vegetation near them changes.

## Rules from the design

- No animal is ever a hunting target in this region, and protected species never anywhere (§8).
- Everything supernatural respects the horror level, including Off, and must react when it is lowered mid-game (§9, `GameSession.SetComfort`).
- Every threat has a way out without combat (§23). Tents and fires only at places marked `camp` (§7).
- Single-player works fully offline (§22).
- Player-facing text always comes in both languages, Indonesian first: `T("Kemah", "Camp")` in Razor, `{ "id", "en" }` in JSON.

## Documentation

- Every document exists in English and Indonesian (`docs/en`, `docs/id`, `README.md`, `README.id.md`). Change both.
- This credit must stay in the documentation and in the app's scrolling credits: "Dibuat oleh Ariana Mischa Fadhila dan Raihanna Feyza Jasmine dari Syubadubin Studios".

- In `docs/marketing`, every picture carries a mark saying whether it is in-game or an illustration. `docs/marketing/{id,en}/README.md` are generated.

## Asset tooling required by the brief

UI work uses the `frontend-design` skill in `.claude/skills/`; the look is based on Mega Mendung batik clouds, with tokens at the top of `src/IndoWildHike.UI/wwwroot/app.css`. Models, rigs and animation use the `blender` MCP server; images use the `rodin` MCP server with GPT Image Flare. Both are in `.mcp.json`, where `rodin` is an absolute path on one Windows machine.
