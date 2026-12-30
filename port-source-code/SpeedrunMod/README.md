# SpeedrunMod (Mobile Port)

A practice and quality-of-life toolkit tailored for speedrunners and mod testers in **Hollow Knight: Silksong**, ported to Android mobile.

## Overview

SpeedrunMod provides a collection of modular tools designed to eliminate downtime, standardize RNG, practice room sequences, and inspect gameplay logic.

### Included Modules
- **FasterLoads**: Optimizes scene transition and preload delays.
- **FastText**: Instant dialogue and narration rendering.
- **FastMenus**: Accelerated UI animations and menu transitions.
- **SkipCutscenes**: Direct cutscene bypass.
- **FixRng**: Deterministic boss patterns and drop logic for consistent routing.
- **FixDashmaster & FixFireballs**: Input and trajectory stabilization.
- **FixTerrain & FixVolume**: Environmental collision fixes and audio level normalization.
- **InfinitePoP**: Infinite checkpoint retries for Path of Pain style platforming segments.
- **LemmSellAll**: Bulk item turn-ins without repetitive menu interactions.
- **Custom Triggers**: `ShadeSoulTrigger`, `VengefulSpiritTrigger`, and `Lever` practice spawners.

## Mobile Port Details

- **Platform**: Android ARM64 (`com.game.silksong`).
- **Runtime**: Unity IL2CPP with HybridCLR.
- **Performance**:
  - Replaced per-frame polling loops with event-driven ModHooks.
  - Cached reflection calls to prevent GC pressure and frame drops on Android.
  - Compatible with mobile touch inputs and on-screen controls.

## Dependencies

- **BepInEx** (v5.4.2304+ for Silksong Android) / Silksong Modding API

## Project Structure

- `Source/SpeedrunMod/`
  - `SpeedrunMod.cs` — Main mod controller, lifecycle, and module loader.
  - `Settings.cs` — Mod configuration and persistence.
  - `VasiCompat.cs` — Compatibility layer for utility hooks.
- `Source/SpeedrunMod.Modules/`
  - Independent speedrun modules (`FasterLoads.cs`, `FastText.cs`, `FixRng.cs`, `SkipCutscenes.cs`, etc.).
- `Source/SpeedrunMod.Components/`
  - Custom gameplay helper components (`ShadeSoulTrigger.cs`, `Lever.cs`, etc.).
- `Source/SpeedrunMod.csproj` — C# project file targeting `.NET Standard 2.1`.

## Building

Targeting `.NET Standard 2.1`:
```bash
dotnet build -c Release Source/SpeedrunMod.csproj
```
Reference assemblies (`Assembly-CSharp.dll`, `PlayMaker.dll`, `UnityEngine.*`) should be provided in your local library path.
