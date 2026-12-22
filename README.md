# IRIS — Silksong Mobile Modding API

On-device compatibility layer for running PC BepInEx, Harmony, and MonoMod mods on *Hollow Knight: Silksong* for Android (`com.game.silksong`).

[![Version](https://img.shields.io/badge/IRIS-v2.9.9.8-3b3f46?style=flat-square)](CHANGELOG.md)
[![Platform](https://img.shields.io/badge/Android-ARM64-3b3f46?style=flat-square)](#installation)
[![License](https://img.shields.io/badge/License-MIT-3b3f46?style=flat-square)](LICENSE)

<p align="center">
  <img src="docs/media/01_hero.gif" alt="IRIS — Silksong Mobile Modding API" width="100%" />
</p>

## Table of Contents

- [AI Disclosure](#ai-disclosure)
- [Note for Mod Authors](#note-for-mod-authors)
- [Features](#features)
- [Installation](#installation)
- [Tested Mods](#tested-mods)
- [Build](#build)
- [Logs](#logs)
- [Known Issues](#known-issues)
- [License](#license)

## AI Disclosure

- **AI tools used**: Gemini Neon in task mode, Gemini Helium.
- **What AI helped with**: code, debugging, and README.
- **What I did myself**: testing only.

## Note for Mod Authors

Original mod files remain untouched on disk; IRIS patches assemblies in memory at runtime for Android/IL2CPP compatibility and caches rewritten bytecode locally. If you still don't want your mod to be associated with IRIS, kindly contact me.

## Features

- **Runtime Bytecode Rewriter (`CecilCore`)**: Rewrites PC mod DLLs on-device (BCL redirects, overload and struct field bridges, IL2CPP guards) with integrity-checked atomic disk caching (`.cecil_cache_<mvid>`) and automatic pruning of older cache folders.
- **AOT-Safe Harmony & MonoMod Bridge**: Routes desktop Harmony and MonoMod patches through precompiled, JIT-free HybridCLR hook slots (`PrecompiledHookPool`, `RuntimeHybridCLRAdapterBuilder`) and native detours.
- **Compatibility, Asset & Boss Bridges**: Bridges missing .NET Standard 2.1 and Unity 6 APIs, repairs PC shaders, supports `AssetHelper`, `FsmUtil`, `BossKit`, and `I18N`, unloads finished HK boss scenes/bundles to reduce Android OOM crashes, and provides toggleable boss/arena fixes.
- **Touch-First In-Game Console & Native Mod Menu**: Flat dark-mode-by-default Mod Console (with live Dark/Light toggle), collapsible mod config sections, `0–9` and `A–Z` touch keybind tabs, in-game mod/save import and backup, and native Silksong `Install / Manage / Uninstall Mods` screens (pinned to pre-Sea-of-Sorrow DLC Thunderstore mod versions).
- **In-Game OTA Updater**: Checks `00_IRIS/plugin.json` on startup, alerts when a newer release is available, downloads `00_IRIS/IRIS.dll` with SHA-256 and PE (`MZ`) header validation, and keeps a `.bak` copy for rollback.

## Installation

### Prerequisites

- *Hollow Knight: Silksong* for Android (`com.game.silksong`) with Mobile BepInEx installed.

### Steps

1. Copy the `00_IRIS` folder (`IRIS.dll` and `plugin.json`) to:
   ```text
   /storage/emulated/0/Android/data/com.game.silksong/files/BepInEx/plugins/00_IRIS/
   ```
2. Place PC BepInEx mod folders or DLLs under `BepInEx/plugins/` (or import `.zip` archives in-game through the Mod Console).
3. Launch the game. IRIS scans, rewrites, and caches compatible PC mod assemblies on startup.
4. **Updating**: Once installed, IRIS checks `00_IRIS/plugin.json` automatically on startup. Apply updates from the **Profile** tab in the Mod Console and restart the game.

## Tested Mods

- **Bosses & Expansions**: Godhome (`HkCore` + `HkBossLoader`), *Third Acolyte*, *Bonemaster*, *Lost & Chained*, *Pale Automaton*, *Rebellious Second Sentinel*, *Aeternal Everwatcher*,*Final Judge*, *Boss Rush*, *Mentor Vespa*.
- **Mechanics & QoL**: *Needleforge*, *Benchwarp*, *MapWarp*, *Crest Wheel*, *Rebalanced Crests*, *Architect Pogo QoL*, *CustomTranslation*, *SilkGoddess*, *Tribe Tower Performance*.

## Build

### Prerequisites

- [.NET SDK 8.0+](https://dotnet.microsoft.com/) (projects target `netstandard2.1`)
- Mobile Silksong reference DLLs in `../lib/` relative to the repository root (including `Mono.Cecil.dll` for `CecilCore`)

### Commands (Linux)

```bash
dotnet build CecilCore/SilksongMobileAPI.CecilCore.csproj -c Release
dotnet build SilksongMobileAPI.csproj -c Release
```

The main build outputs `IRIS.dll` to `.tmp_build/Main/IRIS.dll`. Copy it into `00_IRIS/IRIS.dll` when packaging a release.

> Note: Earlier instructions referenced an external script at `~/Projects/build_silksong_mobile_api.bash`, which is not part of this repository.

## Logs

Pull BepInEx logs from a connected Android device with `adb`:

```bash
adb pull /storage/emulated/0/Android/data/com.game.silksong/files/BepInEx/LogOutput.log .
adb pull /storage/emulated/0/Android/data/com.game.silksong/files/BepInEx/ModLog.log .
```

## Known Issues

- P2 softlock at Mantis Lords.
- Mantis Lords and Sisters of Battle not ending properly.
- Grey Prince Zote not appearing in P3.
- Sometimes Pantheon gates are not unlocked when entering Godhome using the Run button; in that case, edit the JSON file to unlock them.
- Installing the mobile port of the Relax Mode mod causes the game to crash with IRIS.
- `HkCore` / `HkBossLoader` out-of-memory crashes on low-RAM Android devices (mitigated by `BossFixes.HkLowRamMode`, enabled by default; off-device ASTC/ETC2 bundle compression recommended for 3–4 GB phones).

See [CHANGELOG.md](CHANGELOG.md) for release history and [Issues](https://github.com/loreMx0/SilksongMobileAPI/issues) to track or report bugs.

## License

MIT — original compatibility bridge and UI code only (no game binaries or third-party mod assets). See [LICENSE](LICENSE).

Includes [Mono.Cecil](https://github.com/jbevain/cecil) (MIT License, Copyright (c) Jb Evain).
