# Forsaken Sentinels (Mobile Port)

A duo boss mod for **Hollow Knight: Silksong**, ported to Android mobile (BepInEx / HybridCLR).

## Overview

Forsaken Sentinels introduces a intense duo boss encounter pitting Hornet against both **Phantom** and **Second Sentinel** simultaneously at the Exhaust Organ.

### How to Access the Fight
1. Wake the **Second Sentinel** using the Cogwork Heart.
2. Visit the **Exhaust Organ** *before* defeating Phantom.
3. The encounter modifies the arena entrance, phase transitions, and victory conditions to accommodate both bosses battling in unison.

## Mobile Port Details

- **Platform**: Android ARM64 (`com.game.silksong`).
- **Runtime**: Unity IL2CPP with HybridCLR.
- **Port Adjustments**:
  - Rewrote Harmony patches (`PhantomPatches.cs`) and custom state actions (`Actions.cs`) for mobile stability.
  - Eliminated desktop-specific detour hooks in favor of native HybridCLR-safe method injection.
  - Synchronized boss audio and state machines to avoid lockups when both bosses execute attacks concurrently.

## Dependencies

- **BepInEx** (v5.4.2304+ for Silksong Android)

## Project Structure

- `PhantinelBossPlugin.cs` — Plugin initialization, BepInEx lifecycle hooks, and mod metadata.
- `PhantomPatches.cs` — Harmony patches adjusting boss FSM states, spawn logic, and health tracking.
- `Actions.cs` — Custom PlayMaker FSM actions for coordinating duo behavior.
- `PhantinelBoss.csproj` — C# project file targeting `.NET Standard 2.1`.

## Building

Targeting `.NET Standard 2.1`:
```bash
dotnet build -c Release PhantinelBoss.csproj
```
Reference libraries (`Assembly-CSharp.dll`, `BepInEx.dll`, `PlayMaker.dll`, `UnityEngine.*`) must be supplied in your compilation path.
