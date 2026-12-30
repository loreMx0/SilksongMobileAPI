# IZote - Invincible Zote (Mobile Port)

A character transformation mod for **Hollow Knight: Silksong** allowing the player to control **Grey Prince Zote**, ported to Android mobile.

## Overview

IZote replaces the player character with Grey Prince Zote, bringing Zote's complete moveset, animations, flailing sword swings, jumping shockwaves, and triumphant battle roars into active gameplay.

### Key Features
- **Grey Prince Moveset**: Custom state rewriting allowing Hornet/the Knight to execute Zote's signature leap attacks, flail combos, and shockwave slams.
- **Menu Integration**: Configurable via in-game pause options (Pause -> Options -> Mods -> IZote).
- **Spawn & Lifecycle Hooks**: Automatic preload hooks for Zote asset templates (`GG_Grey_Prince_Zote` and `GG_Mighty_Zote`).

## Mobile Port Details

- **Platform**: Android ARM64 (`com.game.silksong`).
- **Runtime**: Unity IL2CPP with HybridCLR.
- **Mobile Enhancements**:
  - **Auto-Transform on Gameplay Entry**: Eliminates desktop keyboard shortcut dependencies (like F2) by providing an auto-transform mode on scene transitions.
  - **Roar State Watchdog**: Implements watchdog timeouts (`_roarStartWatchdogTime`) to prevent animation/FSM lockups during roars on mobile.
  - **Mobile Compat Shims**: Custom compatibility layer (`MobileCompatShims.cs`) providing safe reflection bridges without MonoMod dynamic method crashes.

## Dependencies

- **BepInEx** (v5.4.2304+ for Silksong Android) / Silksong Modding API

## Project Structure

- `Source/IZote/`
  - `IZote.cs` — Main mod class, menu entry registration, and transformation lifecycle.
  - `KnightRewriter.cs` — Player character animator and controller overrides.
  - `ZoteRewriter.cs` — Zote FSM state rewiring and attack synchronization.
  - `MobileCompatShims.cs` — Android/HybridCLR compatibility shims.
  - `SpawnHack.cs` — Dynamic entity spawner and template binding.
- `Source/IZote.csproj` — C# project file targeting `.NET Standard 2.0`.

## Building

Targeting `.NET Standard 2.0`:
```bash
dotnet build -c Release Source/IZote.csproj
```
Reference assemblies (`Assembly-CSharp.dll`, `PlayMaker.dll`, `UnityEngine.*`) must be supplied in your build configuration.
