# Indo Wild Hike

**[Bahasa Indonesia](README.id.md)** · English

![Matching a 1979 photograph at Sangkala Falls](docs/screenshots/echo-en.webp)

A 3D hiking, survival and mystery game set in the misty mountains of West Java. A wildlife photographer has been missing for three days in the Valley of Mist. You go up as Arga, a professional hiker and rescue volunteer, or Kirana, a wildlife photographer, and the other one comes with you.

The way up runs through rice fields, bamboo forest, an old rope bridge and a lake that breathes fog at night. The way to the truth runs through three photographs from 1979, a village that is no longer on any map, and the manners you were taught as a child: say *punten* before you enter, never whistle after dark, carry your litter home.

| | |
|---|---|
| ![Dawn in Cikabut](docs/screenshots/dawn.webp) | ![Sunrise above the clouds](docs/screenshots/summit.webp) |
| Every expedition starts at dawn in the rice fields | The reward for climbing to Sangkala Summit before sunrise |
| ![Cooking at Lost Lake Camp](docs/screenshots/cook-en.webp) | ![A figure between the trees](docs/screenshots/spirit.webp) |
| Nasi liwet over the campfire | Someone whistled after dark |

## What makes it different

- **Echo photographs.** Find where an old photograph was taken, frame it exactly, and the valley shows you a trail that has not been walked for decades.
- **Pamali.** Local taboos are game rules. Greet sacred places, keep quiet at night, leave nothing behind. The valley keeps count.
- **The Mist breathes.** Fog can close in within seconds. Reach a fire, or keep your lamp on and stay on the trail.
- **A companion with sense.** They gather wood, light the fire, sit down beside it, and tell you when something feels wrong.
- **An expedition that listens.** A director watches how rested, scared and lost you are, and picks what happens next: a gibbon call, footsteps, or nothing at all.
- **Horror is a choice.** Off, Mild, Adventure or Hardcore. The mystery is complete at every level.
- **No animal is a target.** You hunt with a camera. Fights can always be avoided with light, silence, patience or an offering.
- **Three endings**, seven side stories and four campfire tales, in Bahasa Indonesia and English.

Play alone and fully offline, or with two to four hikers on a server you run yourself.

## Install

Take the file for your system from the [releases page](https://github.com/SyubadubinStudios/Indo.Wild.Hike/releases). If it is not there yet, [make it yourself](docs/en/development.md#installers).

| System | File | How |
|---|---|---|
| Windows 10 (2004) or 11, 64-bit | `…-windows-x64-setup.exe` | Open it. If SmartScreen appears: *More info* → *Run anyway*. No administrator needed. |
| macOS 14 or newer | `…-macos-arm64.dmg` (Apple silicon) or `…-macos-x64.dmg` (Intel) | Drag the game to Applications. The first time: *System Settings* → *Privacy & Security* → *Open Anyway*. |
| Ubuntu 24.04, Debian 13 or newer | `…-linux-x64.deb` | `sudo apt install ./IndoWildHike-*.deb` |
| Other Linux with glibc 2.38 and WebKitGTK 4.1 | `…-linux-x64.tar.gz` | Unpack it and run `./install.sh`. `./install.sh --remove` takes it away again. |

The warnings appear because the packages carry no paid certificate. Removing the game never removes your saves.

## Run it from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and [Node.js 22 or newer](https://nodejs.org).

```
dotnet run --project src/IndoWildHike.Desktop.WPF -c Release        # Windows
dotnet run --project src/IndoWildHike.Desktop.Photino -c Release    # Linux and macOS, also runs on Windows
```

The first build also downloads the JavaScript packages. Windows needs the WebView2 runtime, which Windows 11 includes. Linux needs WebKitGTK 4.1 (`libwebkit2gtk-4.1-0` on Debian and Ubuntu).

To hike together, one person starts the server and everyone enters its address and the same party code under **Hike together**:

```
dotnet run --project src/IndoWildHike.Server -c Release --urls http://0.0.0.0:5179
```

## Status

Version 0.1 contains the complete first region and its expedition. It has been built, tested and played on Windows 11 with integrated graphics (Intel UHD 620, 1366×768): about 39 fps on Medium and 48 fps on Low.

The Windows installer was installed, played and removed again on that machine. The Linux and macOS packages were installed on GitHub's machines, where the game started and drew the valley by itself; nobody has played it there yet. [Progress.md](Progress.md) lists exactly what has and has not been checked.

## Documentation

| | English | Bahasa Indonesia |
|---|---|---|
| How to play | [Player guide](docs/en/guide.md) | [Panduan bermain](docs/id/panduan.md) |
| How it works | [Architecture](docs/en/architecture.md) | [Arsitektur](docs/id/arsitektur.md) |
| Build, test, publish | [Development](docs/en/development.md) | [Pengembangan](docs/id/pengembangan.md) |
| Adding places, people, models, sound | [Content and assets](docs/en/content.md) | [Konten dan aset](docs/id/konten.md) |
| Pictures for social media | [Social media kit](docs/marketing/en/README.md) | [Bahan media sosial](docs/marketing/id/README.md) |
| Roadmap and state | [PLAN.md](PLAN.md), [Progress.md](Progress.md) | same files, both languages |

## Credits

**Dibuat oleh Ariana Mischa Fadhila dan Raihanna Feyza Jasmine dari Syubadubin Studios**

*(Made by Ariana Mischa Fadhila and Raihanna Feyza Jasmine of Syubadubin Studios)*

The game is released under the [MIT licence](LICENSE). Third-party work and AI-assisted artwork are listed in [Content and assets](docs/en/content.md#licences-and-credits).
