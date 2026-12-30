# Pale Automaton (Mobile Port)

A custom boss encounter mod for **Hollow Knight: Silksong**, introducing the **Pale Automaton** (Song Knight Boss), ported to Android mobile (BepInEx / HybridCLR).

## Overview

Pale Automaton brings a brand-new mechanical boss fight into Pharloom. The boss features dynamic mechanical attack choreography, moving arenas, projectile waves, and unique arena containment mechanics.

### Key Features
- **Song Knight Encounter**: Fully animated custom boss with multi-phase behavior routines.
- **Infinite Terrain Scrolling**: Dynamic background and ground movement (`InfiniteTerrainMover.cs`) for simulated high-speed traversal during the fight.
- **Custom Arena Bounds**: Scene border adjustments (`SceneBorderRemover.cs`) and positioning constraints (`KeepHornetInPlace.cs`) to keep combat focused within the scrolling zone.
- **Bell-Bind & Spikes**: Custom projectile hazards, ground spike patterns, and bell-binding effects.
- **Pre-allocated Pools**: Efficient pooling for mechanical projectiles and visual sparks to keep performance smooth.

## Mobile Port Details

- **Platform**: Android ARM64 (`com.game.silksong`).
- **Runtime**: Unity IL2CPP with HybridCLR.
- **Technical Adaptations**:
  - Configured specifically for local Android compilation (`PaleAutomaton.AndroidLocal.csproj`).
  - Utilizes `Silksong.AssetHelper` for dynamic loading of base game templates (`SK_ASSET`, `BIG_TITLE`, `GROUND_SPIKES`, `BELL_BIND_EFFECT`).
  - Employs `Silksong.FsmUtil` for robust state transitions that avoid IL2CPP JIT hook crashes.

## Dependencies

- **BepInEx** (v5.4.2304+ for Silksong Android)
- **Silksong.AssetHelper** (v1.3.2+)
- **Silksong.FsmUtil** (v0.3.17+)

## Project Structure

- `PaleAutomatonPlugin.cs` — Core plugin class, BepInEx entry point, asset binding, and encounter triggers.
- `CustomBehaviour.cs` — Custom MonoBehaviours governing boss AI, attack patterns, and effects.
- `Patches.cs` — Harmony patches for scene management and combat overrides.
- `InfiniteTerrainMover.cs` — Handler for scrolling background and floor elements.
- `KeepHornetInPlace.cs` — Relative position lock during scrolling phases.
- `SceneBorderRemover.cs` — Modifies room borders to support the expanded encounter area.
- `ProjectileMover.cs` & `Pools.cs` — Projectile kinematics and object pooling.
- `Settings.cs` & `StateData.cs` — Configuration parameters and internal boss state tracking.

## Building

Targeting `.NET Standard 2.1`:
```bash
dotnet build -c Release PaleAutomaton.AndroidLocal.csproj
```
Reference assemblies (`Assembly-CSharp.dll`, `BepInEx.dll`, `AssetHelper.dll`, `Silksong.FsmUtil.dll`, `PlayMaker.dll`, `UnityEngine.*`) must be placed in your assembly reference directory.
