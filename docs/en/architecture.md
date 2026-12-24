# Architecture

[Bahasa Indonesia](../id/arsitektur.md) · [Back to README](../../README.md)

## The idea in one picture

```mermaid
flowchart LR
  subgraph net[".NET 10 process"]
    Host["WPF or Photino window"] --> UI["Blazor UI (IndoWildHike.UI)"]
    UI --> Session["GameSession: 10 ticks per second"]
    Session --> AI["AI, weather, story, survival"]
    Session --> Save[("SQLite saves")]
  end
  subgraph web["Web view"]
    Three["Three.js scene"] --- Rapier["Rapier physics"]
    Three --- Audio["Web Audio"]
    Input["Keyboard, mouse, gamepad"] --> Rapier
  end
  Rapier -- "48-byte player report" --> Session
  Session -- "one binary snapshot" --> Three
  Session <-. "SignalR, co-op only" .-> Server["IndoWildHike.Server"]
```

C# decides what is true. JavaScript decides what it looks like. Blazor shows it to the player.

## Why the split is where it is

Calls between .NET and a web view are slow and are serialised as text. Sending every tree and limb across at 60 fps would cost more than drawing them. So:

- **Everything per frame stays in JavaScript**: movement, camera, animation, particles, sound positions.
- **Exactly one call each way per tick**, ten times a second. The renderer sends 48 bytes about the player. C# answers with a 44-byte header, 28 bytes per visible creature or person, and rare events as JSON. A typical tick in the bamboo forest is about 400 bytes.
- The renderer interpolates between snapshots, so ten updates a second look smooth.
- Names of models and animations are sent once at start-up. After that they are numbers.

Both languages read the same committed bytes in `tests/Contracts`, so a format change that only one side knows about fails a test.

## Projects

| Project | Responsibility | Depends on |
|---|---|---|
| `Core` | Maths, noise, seeded random numbers, two-language text | nothing |
| `World` | Region definition, terrain baking, water, surfaces, vegetation | Core |
| `Physics` | Movement *rules*: speed, stamina, slipping, fall damage, plausibility | Core, World |
| `AI` | Navigation grid, behaviour trees, utility choice, planner, animals, villagers, spirits | World, Physics |
| `Gameplay` | The game: `GameSession`, story, quests, inventory, weather, director, content files | AI |
| `Persistence` | Saves (SQLite) and settings (JSON) | Gameplay |
| `Networking` | Messages and client for co-op | Physics |
| `Server` | ASP.NET Core SignalR server | Gameplay, Networking |
| `Renderer` | TypeScript: Three.js, Rapier, Web Audio, shaders, and the game's assets | nothing in .NET |
| `UI` | Blazor screens, `GameHost`, the bridge to the renderer | all of the above |
| `Desktop.WPF` | Windows window | UI |
| `Desktop.Photino` | Linux and macOS window, also runs on Windows | UI |
| `Tools` | Bake, validate, preview and export regions | Gameplay |

There are two things called physics on purpose. Rapier in the renderer answers *where does the capsule end up*, every frame. `IndoWildHike.Physics` holds the rules both the game and the co-op server need: how fast a tired hiker with 15 kg may go, and whether a reported move was possible.

## A tick

`GameSession.Tick` runs these in order: read the report, advance weather and vitals, let agents think, let the director decide, check quests, write the snapshot. It never touches the UI. Screens listen to `GameHost.Changed` and redraw from the session's state.

A session takes its random numbers from one seeded generator whose state is saved. Loading a save continues the same expedition, dice included.

## AI

| Technique | Used for |
|---|---|
| A* on a 4 m grid, with trails cheaper than undergrowth | Everyone who walks |
| Behaviour tree | The companion: talk, catch up, camp, sit by the fire, follow |
| Goal-oriented planner | The companion's camp chores: wood → fire pit → fire |
| Utility scores | The director choosing the next moment |
| State machines | Animals and spirits, which need sharp, readable reactions |
| Timetables | Villagers through the day |

The director scores each possible moment by hour, place, recent tension, the player's condition and broken taboos, and also by horror level. It then waits one to two minutes, less when the valley is restless. Nothing supernatural scores above zero when horror is off.

## Terrain

`worlds/<region>/region.json` places heights, a river, a lake, trails and places. `Tools bake` turns it into `terrain.iwh`:

1. Interpolate authored heights, add ridges and a mountain rim.
2. Run 210,000 droplets of hydraulic erosion.
3. Cut water, building pads and trails last, so authored places keep their exact height.
4. Paint six surfaces and scatter vegetation by slope, height, moisture and distance to trails.

The result is one 1025×1025 height map for 4 km², embedded in the World assembly. The same bytes drive the simulation, the physics and the picture.

## Rendering

- **Terrain**: chunks of one shared flat grid per level of detail, displaced on the GPU from the height map, with skirts to hide the seams and surface textures blended by height.
- **Vegetation**: instanced, with distant trees drawn as single quads photographed into an atlas while loading. Wind is in the vertex shader.
- **Light**: a keyed sky with sun, moon, stars and clouds, one shadow map that follows the player in whole texels, and image-based light re-baked when the sky changes.
- **Mist**: height fog computed per pixel from one formula shared by every material, so nothing glows through it.
- **Post-processing**: ambient occlusion (High and Ultra), bloom, AgX tone mapping, grading, SMAA. *Low* has none; the grade moves into the materials.
- **Dynamic resolution** lowers the pixel count when frames are late and restores it when there is room.

WebGL 2 was chosen over WebGPU because the game must run in three different web views (WebView2, WKWebView and WebKitGTK), and WebGL 2 is what they have in common.

## Co-op

The server owns the clock, the weather, positions and discovered facts. Each client simulates its own vitals, pack, animals and spirits. The server checks each move with the same `MovementRules` the game uses and sends the hiker back when the move was impossible. It accepts only facts that exist in the content, and rooms close when empty. Shared expeditions are not saved.

There are no accounts or passwords: a room is protected only by its six-character code. Put a TLS reverse proxy in front before exposing a server to the internet.

## Decisions worth knowing

| Decision | Reason |
|---|---|
| No Rust | The hot loops are in the GPU and in Rapier, which already is Rust compiled to WebAssembly. A whole C# tick takes about 0.1 ms on a 2017 laptop processor. Another toolchain would buy nothing. |
| Shipped models are not quantised | Coat patterns are computed from exact vertex positions. All models together are 17 MB on disk. |
| Audio is synthesised by scripts | No licences to track, and every sound can be rebuilt and tuned. |
| No language model for dialogue | Not needed for this story. [PLAN.md](../../PLAN.md) describes the conditions for adding one. |
| `GameHost` is a scoped service | A web view's JavaScript runtime belongs to its scope. A singleton would hold a dead one after a reload. |
