# Aeternal Everwatcher (Mobile Port)

An overhaul boss mod for the Everwatcher in **Hollow Knight: Silksong**, ported to Android mobile (BepInEx / HybridCLR).

## Overview

Aeternal Everwatcher transforms the vanilla Everwatcher encounter into an intense, multi-phase, Elden Ring-inspired boss fight in the `Coral_39` arena.

### Key Features
- **Multi-Phase Choreography**: Dynamic phase transitions featuring custom animations, dramatic pauses, and specialized state machines.
- **Elden Ring Style Patches**: High-aggression move pool, delayed combo strings, and synchronized attack waves.
- **Custom Projectile Pools**: Object-pooled bullet hell projectiles with optimized collision routines.
- **Desperation Phase**: High-stakes final combat sequence with frantic projectile patterns and environmental pressure.
- **Persistent Scene Watcher**: Background scene runner that automatically hooks into the arena upon entering `Coral_39`.

## Mobile Port Details

- **Platform**: Android ARM64 (`com.game.silksong`).
- **Runtime**: Unity IL2CPP with HybridCLR.
- **Optimizations**:
  - Replaced desktop-only hooks with safe PlayMaker state transitions and Harmony patches.
  - Pre-allocated object pools (`Pools.cs`) to eliminate frame drops and memory spikes on mobile devices.
  - Safe lifecycle management that prevents crashes when BepInEx chainloader GameObjects unload.

## Dependencies

- **BepInEx** (v5.4.2304+ for Silksong Android)
- **Silksong.AssetHelper** (v1.3.2+ for asset and scene binding)
- **Silksong.FsmUtil** (v0.3.17+ for PlayMaker state manipulation)

## Project Structure

- `AeternalEverwatcherPlugin.cs` — Main plugin entry point, configuration, and scene detection runner.
- `PatchesLikeFromEldenRing.cs` — Harmony patches altering boss behavior, attacks, and phase flow.
- `CustomBehaviour.cs` — Custom MonoBehaviours driving arena mechanics, attacks, and visual effects.
- `Pools.cs` — Object pooling manager for projectiles and visual fx.
- `ProjectileMover.cs` — Movement controller for custom projectiles.
- `Helpers.cs` — Utility methods for FSM lookups, math, and component management.
- `Settings.cs` — Mod configuration entries and settings.
- `StateData.cs` — State tracking during combat phases.

## Building

Targeting `.NET Standard 2.1`:
```bash
dotnet build -c Release AeternalEverwatcher.csproj
```
Ensure reference DLLs (`Assembly-CSharp.dll`, `BepInEx.dll`, `AssetHelper.dll`, `Silksong.FsmUtil.dll`, `PlayMaker.dll`, and `UnityEngine.*`) are available in your build environment.
