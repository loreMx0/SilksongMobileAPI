# Silk Goddess (Mobile Port)

A high-difficulty endgame boss mod for **Hollow Knight: Silksong**, featuring the **Silk Goddess** (Any Radiance / Absolute Radiance inspired encounter), ported to Android mobile (BepInEx / HybridCLR).

## Overview

Silk Goddess delivers an intense bullet-hell encounter that pushes player mechanics to the limit. The mod overhauls boss combat behaviors with rapid-fire attack choreography, complex projectile geometry, and escalating phase difficulty.

### Key Features
- **High-Speed Attack Pool**: Features specialized moves including `Circleslash`, `SilkHand`, `Threadstorm`, `SilkPin`, and `Wraith` summon patterns.
- **Dynamic Phase Transitions**: Custom boss patches that regulate attack frequencies and arena hazard densities.
- **Custom Coroutine Execution**: Safe asynchronous invocation (`InvokeCoroutine.cs` & `InvokeMethod.cs`) tailored for mobile performance.
- **Android Asset Management**: Dedicated asset loading pipeline (`AndroidAssetHelper.cs` & `AssetManager.cs`) ensuring textures and audio load cleanly on Android storage structures.

## Mobile Port Details

- **Platform**: Android ARM64 (`com.game.silksong`).
- **Runtime**: Unity IL2CPP with HybridCLR.
- **Fixes for Android**:
  - Guarded against BepInEx Chainloader Manager GameObject destruction during `OnDestroy` to prevent accidental unpatching or asset unloading.
  - Safe PlayMaker FSM interop via `Silksong.FsmUtil` and custom `DelegateAction` delegates.
  - Harmony patching tuned for HybridCLR AOT runtime constraints.

## Dependencies

- **BepInEx** (v5.4.2304+ for Silksong Android)
- **Silksong.AssetHelper** (v1.3.2+)
- **Silksong.FsmUtil** (v0.3.17+)

## Project Structure

- `Source/SilkGoddess/`
  - `Plugin.cs` — BepInEx plugin entry point and lifecycle manager.
  - `AndroidAssetHelper.cs` & `AssetManager.cs` — Asset bundle and sprite loading on Android.
  - `ActionUtils.cs`, `FsmHelpers.cs`, `FsmUtil.cs` — PlayMaker state manipulation helpers.
  - `PatchHelper.cs` & `InternalLogger.cs` — Harmony initialization and debug logging.
- `Source/SilkGoddess.Patches/`
  - `BossPatches.cs` & `MainPatches.cs` — Combat hooks and behavior modifications.
- `Source/SilkGoddess.Behaviours/`
  - Attack behaviors: `Circleslash.cs`, `SilkGod.cs`, `SilkHand.cs`, `SilkPin.cs`, `Threadstorm.cs`, `Wraith.cs`, `ImportLoader.cs`.
- `Source/Silksong.FsmUtil.Actions/`
  - `DelegateAction.cs` — Custom action callbacks for FSM integration.

## Building

Targeting `.NET Standard 2.1`:
```bash
dotnet build -c Release Source/SilkGoddess.csproj
```
Reference libraries (`Assembly-CSharp.dll`, `BepInEx.dll`, `AssetHelper.dll`, `Silksong.FsmUtil.dll`, `PlayMaker.dll`, `UnityEngine.*`) must be placed in your assembly library path.
