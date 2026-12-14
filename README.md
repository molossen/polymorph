<p align="center">
  <img src="docs/img/hero.jpg" alt="Polymorph — 3D modelling for GTA V and FiveM" width="100%">
</p>

<p align="center">
  <a href="https://molossen.github.io/polymorph/#download"><b>⬇ Download for Windows (free)</b></a>
  &nbsp;·&nbsp;
  <a href="https://molossen.github.io/polymorph/">Website</a>
  &nbsp;·&nbsp;
  <a href="https://molossen.github.io/polymorph/#workflows">Workflow films</a>
  &nbsp;·&nbsp;
  <a href="CHANGELOG.md">Changelog</a>
  &nbsp;·&nbsp;
  <a href="https://discord.gg/RWB28mvJU9">Discord</a>
</p>

<p align="center">
  <a href="https://molossen.github.io/polymorph/#download"><img alt="Latest release" src="https://img.shields.io/badge/dynamic/json?url=https%3A%2F%2Fmolossen.github.io%2Fpolymorph%2Fversion.json&query=%24.version&label=version&color=2ea043"></a>
  <img alt="Windows 10/11" src="https://img.shields.io/badge/Windows-10%20%2F%2011-0078d4">
  <img alt="Free" src="https://img.shields.io/badge/price-free%20forever-ffb000">
</p>

# Polymorph

**The 3D editor made for GTA V and FiveM.** Model a prop, build an MLO interior or edit the game's map, then export a
FiveM resource ready to `ensure`, in one free program.

| | |
|---|---|
| ![MAP mode](docs/img/map.jpg) **The whole map** drawn like the game, every model clickable and editable | ![MLO Room Builder](docs/img/mlo.jpg) **MLO interiors** from a floor plan: closed rooms, portals, doors |
| ![Modelling](docs/img/mapedit.jpg) **Modelling** with a modifier stack, snaps and Edit Poly | ![Paint](docs/img/paint.jpg) **Paint and GTA textures**: layers, smart materials, export to DDS |

## Workflows

Each one from start to finish, in the app as it is today.

### 1 · A model in the game
1. **MODEL** tab. Build it (Create menu) or bring it in: *File > Import model* (`.fbx .obj .glb .ydr .yft`...).
2. Give it GTA materials in the **Material Editor** (shader, textures).
3. Open the **GTA panel** (`F10`) and run the **checker**: its one-click fixes take care of what would break in game.
4. **Export resource**: a name, an output folder, the position where it goes (paste a `vector3` from FiveM), **EXPORT**.
5. Put the folder in your server's `resources`, add `ensure <name>` to `server.cfg` (or click **SEND TO MY FIVEM SERVER**).

### 2 · Edit the game's map
1. **MAP** tab. The first time, show Polymorph your GTA V folder (*GTA > Game files browser*).
2. Click any model: its map opens for editing. Move, turn, delete it; add game props from **Place props**.
3. **Layers**: parked cars (car generators), occlusion and the navmesh around the camera. Click a car spot or an
   occluder to edit it; **Box from selection** puts an occluder inside a building.
4. **SAVE MAP RESOURCE** writes a FiveM resource with every changed `.ymap`.

### 3 · An MLO interior
1. *GTA > MLO Room Builder*: draw the rooms on the plan (or read them from a picture), add doors and windows.
2. **BUILD IN THE SCENE**: closed rooms, portals between them, door frames, the shell in the limbo room.
3. Finish the rooms like any model, then **Export resource** (workflow 1, step 4).

**Room timecycles (source preview)** — In *GTA > MLO > Custom ambience*, choose a room, pick a preset and adjust the five sliders. Export writes the room reference, XML and manifest entries. The optional FiveM preview still needs in-game validation. [Guide en français](docs/TIMECYCLE-FR.md).

### 4 · Characters and animations
*GTA > Characters*: the game's 1,100 peds and animals, their outfits and the 20,000 animation dictionaries, played in
a loop. One click copies the `TaskPlayAnim` line for your script.

### 5 · Interior AI (beta)
*GTA > Interior AI*: write what the place is ("city hall lobby with offices", "a bank", "open space office",
"convenience store", "jewelry store"...) and **Generate**: rooms, finishes, lights, the game's own furniture and doors
fitted to their frames. Pick a building of the game first (in MAP the selected one, in MODEL by name) and the interior
is built inside it, the entrance cut, the occluders removed, the collision rebuilt, ready to stream.
It is a beta: it works, with limits. Look over the result before you ship it.

[![Interior AI](docs/img/interior_ai_features.jpg)](docs/media/interior_ai_features.mp4)
*Interior AI: what it does, 70 s ([video](docs/media/interior_ai_features.mp4)): the prompt, places, a real game building,
the condition, the furniture, arches, skirting and frames, modular interiors*

Doorways, skirting and door frames vary with the place (many round arches in a mansion, a few flat ones in an office)
or take exactly what you ask, in the prompt ("arched doorways", "arcs surbaissés", "tall skirting, black skirting",
"walnut door frames", "peeling paint") or in the window: doorway heads and how many, skirting and frame profiles,
their colours, and the game's own skirting textures, from fresh paint to peeling.

[![Arches, skirting and door frames](docs/img/interior_ai_trim.jpg)](docs/media/interior_ai_trim.mp4)
*Arches, skirting and door frames, 30 s ([video](docs/media/interior_ai_trim.mp4))*

The films of workflows 1 and 2 are on the [website](https://molossen.github.io/polymorph/#workflows).

## What's inside

- **Modelling**: Edit Poly and Unwrap UVW as modifiers, Array, Mirror, Solidify, Subdivision, booleans, Wall Opening,
  Line tool, vertex / edge / face snaps, copy and paste between the model and the map, your own shortcuts.
- **Surface**: GTA shaders, Smart UV, sculpt brushes, **Molo Paint** (layers, masks, smart materials, node materials),
  bake, export to DDS / PNG / TGA, animation timeline written as a `.ycd`.
- **GTA V and FiveM**: `.ydr .yft .ydd .ybn .ytyp .ymap` in and out, collisions with materials and RoomID, GTA lights,
  MLO Room Builder, the checker, **Ped Forge**, **Weapon Forge**, **Vehicle Forge**.
- **MAP mode**: the whole map with its levels of detail, water, sky, shadows and night lights; edit any map; car spots,
  occlusion, navmesh; walk on it (**Play**); open a FiveM resource folder and edit it in place.
- **Scripting**: Python inside the app (`import poly`), add-ons, and an MCP server so an AI assistant can drive it.

Every version and what changed: [CHANGELOG.md](CHANGELOG.md).

## Install

1. [Download the installer](https://molossen.github.io/polymorph/#download) and run it (no admin rights needed).
2. Start Polymorph from the Start menu or the desktop shortcut.
3. Updates: when a new version is out, a green **Update** button shows in the menu bar. One click downloads it,
   installs it over your copy and restarts Polymorph — your settings, keys and library are kept (Help > Check for updates).

Prefer no installer? The same app as a zip on the [download page](https://molossen.github.io/polymorph/#download): unzip anywhere and run `Polymorph.exe`.

Needs Windows 10 / 11 64-bit and a DirectX 11 graphics card. For the game files, your own copy of GTA V:
Polymorph reads your install and ships no game file.

## Help & bugs

- **Bugs and ideas**: [GitHub issues](https://github.com/molossen/polymorph/issues/new/choose) — a screenshot and the steps help a lot.
- **Questions, show your work**: the [Polymorph Discord](https://discord.gg/RWB28mvJU9).

## Build from source

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```
build.bat      :: core tests, build into out\ and start out\Polymorph.exe
release.bat    :: self-contained zip in release\
installer\    :: NSIS script for the setup .exe (makensis installer\polymorph.nsi)
```

Project layout:

| Folder | What |
|---|---|
| `MoloMax/` | the app: editor, viewport, GTA panels, self tests |
| `MoloMax.Core/` | geometry, GTA formats, MAP, paint, export (no UI) |
| `MoloMax.Core.Tests/` | core tests (`dotnet run --project MoloMax.Core.Tests`) |
| `python/` | the `poly` Python API, add-ons, MCP server |
| `Addons/` | example add-on |
| `installer/` | NSIS setup script |
| `third_party/`, `libs/` | bundled libraries and their licences |
| `docs/img/` | README pictures |

Scripting: Python runs inside Polymorph like `bpy` in Blender (`import poly`, add-ons, a script editor), plus an MCP server so Claude can drive it (see `python/README.md`).

## Licence

Free to use, all rights reserved: no resale, no redistribution, no decompiling. See [LICENSE](LICENSE).
Third-party components keep their own licences: see [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).
Grand Theft Auto V belongs to Rockstar Games / Take-Two Interactive; Polymorph is a free community tool, not affiliated with them.
