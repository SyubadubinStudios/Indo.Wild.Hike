# Development

[Bahasa Indonesia](../id/pengembangan.md) · [Back to README](../../README.md)

## Requirements

- .NET SDK 10.0.401 or a newer 10.0 patch (`global.json`)
- Node.js 22 or newer
- Only to rebuild assets: Python 3.12 with `numpy scipy pillow`, ffmpeg, Blender 5.2

## Build and run

```
dotnet build IndoWildHike.slnx
dotnet run --project src/IndoWildHike.Desktop.WPF
```

Building the solution also installs the renderer's packages and bundles it. The bundle is rebuilt only when a TypeScript file changed. While working on the renderer alone:

```
cd src/IndoWildHike.Renderer
npm run typecheck
npm test
npm run watch
```

Close the game before building: Windows locks the running program's files.

## Test

```
dotnet test                                                  # everything in C#
dotnet build tests/IndoWildHike.Tests
tests/IndoWildHike.Tests/bin/Debug/net10.0/IndoWildHike.Tests -class IndoWildHike.Tests.SpiritTests
tests/IndoWildHike.Tests/bin/Debug/net10.0/IndoWildHike.Tests -method "*Returning_the_gong*"
cd src/IndoWildHike.Renderer && npm test                     # everything in TypeScript
```

| Tests | What they hold in place |
|---|---|
| `WorldTests` | The committed terrain is what the baker produces; every place is dry, level and reachable |
| `RulesTests` | Survival, weather, cooking, fishing, photo scores, movement limits, content references |
| `ExpeditionTests` | The whole story played through reports and public actions, to each of the three endings; saves; comfort settings |
| `SpiritTests` | Lamps, fires, stillness and offerings work, at every horror level |
| `CoopTests` | A real server in memory: sharing, refusing cheats, full rooms |
| `ContractTests` and the renderer tests | C# and TypeScript agree on bytes, terrain and water |

After a deliberate change to the binary format or to the terrain baker, rewrite the shared files, then run both test suites once more without the variable. In a POSIX shell:

```
cd src/IndoWildHike.Renderer && IWH_UPDATE_CONTRACTS=1 npm test ; cd ../..
IWH_UPDATE_CONTRACTS=1 dotnet test
```

## Drive the real game

`tools/drive/drive.mjs` clicks, presses keys, waits and takes screenshots in the running Windows app. All screenshots in these documents were made with it.

```powershell
$env:WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS = "--remote-debugging-port=9222"
$env:IWH_DATA = "$env:TEMP\iwh-test"      # keeps your own saves out of it
Start-Process src/IndoWildHike.Desktop.WPF/bin/Debug/net10.0-windows10.0.19041.0/IndoWildHike.exe
node tools/drive/drive.mjs shots "until:!!document.querySelector('.menu')" "click:Ekspedisi baru" "click:Mulai mendaki" "until:!!document.querySelector('.hud')" wait:3000 shot:start
```

`iwh` in the page's console is the running renderer: `iwh.stats()` gives frame rate and draw calls, and `iwh.debugView(x, z, yaw, pitch)` moves the player.

## Installers

One script publishes the game and packs it. It needs Python 3.10 with Pillow, and for Windows also [Inno Setup 6](https://jrsoftware.org/isinfo.php). The result is in `artifacts/installers`.

```
python packaging/package.py win-x64       # setup.exe, about 86 MB; only on Windows
python packaging/package.py linux-x64     # .deb and .tar.gz, 63 and 77 MB; on any system
python packaging/package.py osx-arm64     # .dmg on a Mac, elsewhere a .zip with the same application
python packaging/package.py osx-x64
```

The packages contain .NET, so players install nothing else, apart from WebView2 on some copies of Windows 10 (the installer fetches it) and WebKitGTK on Linux (the `.deb` asks for it). Give Mac players the `.dmg`: only a Mac can sign the application, and macOS calls an unsigned download damaged.

`.github/workflows/release.yml` makes all of them on their own systems, installs each one and lets the game play itself. Start it by hand under *Actions*, which takes ten to thirty minutes because GitHub is often short of Macs, or push a tag such as `v0.1.0` to get a draft release with every file attached. The version is in `Directory.Build.props`.

To check an installed game yourself, set `IWH_SELFTEST` to a file name before you start it. The game begins an expedition, writes a report and a picture there after about twenty seconds, and closes:

```powershell
$env:IWH_DATA = "$env:TEMP\iwh-test"; $env:IWH_SELFTEST = "$env:TEMP\iwh-test\report.json"
```

The co-op server: `dotnet publish src/IndoWildHike.Server -c Release -o artifacts/server`.

## Conventions

- Warnings are errors. Nullable reference types are on everywhere.
- Text for players is always a pair, Indonesian first: `T("Kemah", "Camp")` in screens, `{ "id": …, "en": … }` in content.
- Package versions live in `Directory.Packages.props` and, exactly pinned, in `package.json`.
- Shared screens belong in `IndoWildHike.UI`, never in a desktop project.
- Nothing that happens every frame may call .NET.
