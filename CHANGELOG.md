# Silksong Mobile PC Mod Compatibility API - Changelog

## [v2.9.9.6] - 2026-12-20

### Fixed
- **Direct HK Boss Death Infinite Loading Screen from Godhome Hub (`Source/AssetHelperBridge.cs`)**:
  - Updated `CapturePlayerBenchIfOutsideHk()` to also capture `_savedBenchScene` / `_directHkReturnScene` when launching a direct HK boss (e.g. Absolute Radiance, Elder Hu) while standing in a Godhome hub (`GG_Atrium`, `GG_Workshop`, `GG_Atrium_Roof`).
  - Updated `DirectHk_ReadyForRespawn_Prefix`, `DirectHk_BeginSceneTransition_Prefix`, `ReturnToSavedBenchFromDirectHk`, and `TryInvokeHkCoreLoadScenePrefix` to clear `_directHkBenchReturnUntilRealtime`, ensure the HkCore Addressables scene bridge is registered, and match the normalized scene stem when returning to a Godhome hub bench.
- **HK Dream Boss Particle Black Boxes (`Source/AssetHelperBridge.cs`)**:
  - Added `RefreshNativeAndroidShadersFromSilksongScene()` and `Resources.FindObjectsOfTypeAll<Material>()` scanning with a black-to-alpha fallback so HK dream boss particles bind to native Android additive/screen shaders cleanly.
- **Pharloom Fishing Map Pins (`Source/HarmonyBridge.cs`)**:
  - Hooked `InventoryMapManager.EnsureGameMapSpawned()` to dispatch `GameMap.SetMapManager` Harmony postfixes (bypassing IL2CPP arm64 inlining of the 1-line setter) and refresh `SetupMap(false)` so fishing spots appear on the map.
- **Documentation (`README.md`)**:
  - Removed the resolved Nightmare King Grimm (`GG_Grimm_Nightmare`) intro eyes issue from Known Issues.

## [v2.9.8.93] - 2026-12-19

### Removed
- **HK1/Godhome Boss Damage Multiplier (`Source/SilksongMobileAPIPlugin.cs`)**:
  - Removed `HkSilksongDamageScalingPatch` and `CfgHkSilksongDamageScaling` so Hollow Knight / Godhome bosses deal their original unscaled damage.

### Fixed
- **Mentor Vespa Multi-Sprite Spritesheet Glitch & 31 Missing Drawings (`Source/AssetHelperBridge.cs`, `CecilCore/CecilEngine.cs`, `Source/EmbeddedPayloads.cs`)**:
  - Added Cecil pass `9k` (`CacheVersionTag = "v29893"`) redirecting `Vespa.Boss.Drawings::Reseat(tk2dSpriteCollectionData)` to `AssetHelperBridge.VespaDrawingsReseatWrapper`:
    - **Prefix**: Calls `coll.Init()` before `Drawings.Reseat`/`Overlay` runs so `tk2dBaseSprite.AddComponent<tk2dSprite>` (one line later in `Body.Spawn`) cannot trigger a deferred `coll.Init()` that resets all 15 overlaid `Vespa.repaint.*` `materialInst`s back to `materials[0]` (`atlas0`, the `2048x4096` spritesheet) while leaving their UVs at `(0..1, 0..1)`.
    - **Postfix**: Registers every custom per-definition `Material` into `coll.materials` / `coll.materialInsts` with a matching `def.materialId`, clears stale `def.flipped` (`TPackerCW`) flags on overlaid frames, and synthesizes all 28 missing `SeatedCopies` (`fall0..2`, `spin1..7`, `ddspin1..6`, `step0..1`, `ddcoil`, `ddcock`, `ddstandup`, `ddflat`, `ddrise`, `ddlean`, `ddstance`, `ddfall0..2`, `ball4`, `somoutf`, `somoutb`) plus 5 `Extra` aliases (`throw_old0000..0004` from `sting_shot0000..0004`) directly from `Vespa Boss Cln` on Android where `red_memory.spriteatlas` is absent.

## [v2.9.8.92] - 2026-12-19

### Fixed
- **Scene-Aware Sprite Cache Refresh for Mentor Vespa (`Source/AssetHelperBridge.cs`)**:
  - Confirmed from `LogOutput.log` (31 `sequence: a script names 'fall0'...'ddfall2'` errors) and `Vespa.Boss.Drawings.Reseat` that `AssetHelperBridge.BonemasterGetCachedSpritesArray()` returned a stale Title-Screen sprite snapshot taken before `Memory_Red` loaded, leaving `Drawings.Reseat` with 0 `red_memory` sprites (breaking UV re-seating, `Extra` / `SeatedCopies` sprites, `ChargeArc`, and `ChargeBlade`).
  - Updated `BonemasterGetCachedSpritesArray()` to refresh `_bmCachedSpritesArray` when the active scene handle or loaded scene count changes, and unpack any loaded `red_memory` `SpriteAtlas` once (stripping `(Clone)` from sprite names) if `< 50` `red_memory` sprites are resident.
  - Added lightweight `VespaStateDiagnosticTracker` on `Vespa:Control` to log FSM state transitions and hero floor-clip (`y < 712`) to pinpoint the exact attack causing any remaining floor-push or native `SIGSEGV`.
- **`BepInExShims.EnsureHalfLuts` Thread-Safety & NaN Guard (`Source/BepInExShims.cs`)**:
  - Added `_halfLutLock` with `Volatile.Read`/`Write` for arm64 memory visibility and guarded `float.IsNaN` before `Clamp01`/`Pow`.

## [v2.9.8.91] - 2026-12-19

### Fixed
- **`BossKit.Core.GpuCopy.ToBytes` Lazy LUT Shim (`Source/BepInExShims.cs`, `CecilCore/CecilEngine.cs`, `Source/EmbeddedPayloads.cs`)**:
  - Confirmed from rewritten `Vespa` IL that `CecilEngine.cs:6023` cleared `BossKit.Core.GpuCopy..cctor()`, leaving `GpuCopy.Raw` and `GpuCopy.Srgb` `null` and throwing `NullReferenceException` when `QueensVerdict.GoldOf` called `GpuCopy.ToBytes` during `Vespa.Boss.Brain.Build`.
  - Added lazy-initialized `BepInExShims.GpuCopyToBytes(ushort[], bool)` and redirected `BossKit.Core.GpuCopy::ToBytes` in pass `9i` (keeping `GpuCopy..cctor()` cleared for zero startup overhead on Bonemaster), bumped `CacheVersionTag` to `"v29891"`, and re-embedded `CecilCoreGZip`.

## [v2.9.8.90] - 2026-12-19

### Fixed
- **`BonemasterMachinesOnFsmStart` Multi-Mod `BossKit.Fight.Rig.Relink` & Full Stack Trace (`Source/AssetHelperBridge.cs`)**:
  - Resolved `BossKit.Fight.Rig` from `builder.Method?.DeclaringType?.Assembly` (with fallback to `Bonemaster`) so Mentor Vespa's `BossKit.Fight.Rig.Relink(instance)` runs after `Brain.Build`.
  - Logged full `key` and exception stack trace (`{ex}`) instead of only `{ex.Message}` so any remaining `Brain.Build` NRE pinpoints the exact method.

## [v2.9.8.89] - 2026-12-19

### Fixed
- **`BossKit.Core.GpuCopy.ReadNow` & `Texture2D.GetPixelData<ushort>().ToArray()` Android IL2CPP Shims (`Source/BepInExShims.cs`, `CecilCore/CecilEngine.cs`, `Source/EmbeddedPayloads.cs`)**:
  - Fixes `NullReferenceException` in `BossKit.Core.GpuCopy.ToBytes` caused by IL2CPP-stripped `Texture2D.GetPixelData<ushort>(0).ToArray()` returning `null` inside `Vespa.Boss.Moves.ChargeTheirs.Source.ReadNew` (and `QueensVerdict.cs:1584`).
  - Added `BepInExShims.GpuCopyReadNow(RenderTexture, bool)` (reads via `TextureFormat.RGBA32` + `GetPixels32()` + optional linear-to-sRGB 256-entry LUT, always restoring `RenderTexture.active` and releasing the temporary `RenderTexture`) and `BepInExShims.GetTexturePixelDataUShortArray(Texture2D, int)` (uses non-generic `GetRawTextureData()` + `Buffer.BlockCopy` with `GetPixels()`/`Mathf.FloatToHalf` fallback).
  - Added Cecil passes `9i` and `9j`, bumped `CacheVersionTag` to `"v29889"`, and re-embedded `CecilCoreGZip`.

## [v2.9.8.88] - 2026-12-19

### Fixed
- **Cecil Cache Invalidation (`CecilCore/CecilEngine.cs`, `Source/EmbeddedPayloads.cs`)**: Bumped `CacheVersionTag` from `"v29874"` to `"v29888"` so previously cached rewritten mod binaries (such as `Vespa.dll` in `.cecil_cache_v29874`) are automatically re-rewritten on boot with the `v2.9.8.87` `System.Threading.Tasks.Parallel::For` / `Invoke` Cecil redirect.

## [v2.9.8.87] - 2026-12-19

### Fixed
- **`System.Threading.Tasks.Parallel` Cecil Shim (`CecilCore/CecilEngine.cs`, `Source/BepInExShims.cs`, `Source/EmbeddedPayloads.cs`)**:
  - Fixes `System.MissingMethodException: MethodNotFind System.Threading.Tasks.Parallel::For` in `Vespa.Boss.Moves.ChargeBlade.Get` / `ChargeTheirs` / `NeedleConduction` (which aborted `Vespa.Boss.Body.Spawn` inside `Memory_Red` after `Vespa Boss Anim` loaded).
  - Added sequential `BepInExShims.ParallelForVoid(int, int, Action<int>)` and `BepInExShims.ParallelInvoke(Action[])` (avoiding any reference to IL2CPP-stripped `ParallelLoopResult`) and redirected `System.Threading.Tasks.Parallel::For` (when followed by `Pop`, replaced in-place with `Nop` to preserve branch targets) and `Parallel::Invoke` in `CecilEngine.cs`, then rebuilt and re-embedded `CecilCoreGZip`.

## [v2.9.8.86] - 2026-12-19

### Fixed
- **Mentor Vespa (`Vespa.dll`) Android Split-Bundle Resolution (`AssetHelperBridge`)**:
  - Confirmed from `base.apk` that Android Silksong splits individual tk2d animation/collection assets into space-stripped bundles (`animations2_assets_assets_animations_hornetenemies_vespabossanim.prefab_*.bundle`, `tk2d_assets_assets_collections_vespabossclndata_*.bundle`, `animations2_assets_assets_animations_hornetenemies_silkbossanim.prefab_*.bundle`, `tk2d_assets_assets_collections_silkbossclndata_*.bundle`) rather than PC's `tk2danimations_assets_areamemory.bundle`.
  - Added `"vespabossanim"`, `"vespabossclndata"`, `"silkbossanim"`, `"silkbossclndata"` (plus space-stripped `GameObject` want names with length >= 8) to `CoOpenAndPreloadAllMentorVespaBorrowWants` so the actual Android bundles open at preload.
  - Updated `TryLoadFromIndexedBundles` to also query space-stripped keys (`cleanName.Replace(" ", "")`) so `"Vespa Boss Anim"` and `"Silk Boss Anim"` resolve in O(1) against Android's space-stripped bundle asset paths (`vespabossanim.prefab`, `silkbossanim.prefab`).

## [v2.9.8.85] - 2026-12-19

### Fixed
- **Mentor Vespa (`Vespa.dll`) Bundle Preload & `Memory_Red` Staging (`AssetHelperBridge`)**:
  - Updated `CoOpenAndPreloadAllMentorVespaBorrowWants` to pin `Memory_Red` dependency bundles via `CoHoldSceneDependencyBundles("Memory_Red")`, explicitly include `tk2danimations_assets_areamemory` / `tk2dcollections_assets_areamemory`, collect Addressables `loc.Dependencies` (matching Bonemaster's working loader), populate `BossKit.World.Borrow.openedNames`, refresh global caches with `PrewarmBonemasterGlobalCaches(forceRefreshArrays: true)`, stop permanently blacklisting `"Vespa Boss Anim"` in `_bmFailedWants`, and log any unresolved Borrow want names.
  - Added `CoEnsureMentorVespaArenaActive` on `Memory_Red` load (gated by `[BossFixes] EnableMentorVespaBridge`) to log exact `gate` / `Entry.Hers` / `Body.Ready` / `Room.StagedNow` / `Arena Vespa` diagnostics, late-resolve `"Vespa Boss Anim"` if it only becomes available inside `Memory_Red`, and invoke `BossKit.World.ResidentRoom.Stage` + `Vespa.World.Room.WakeUp` as a fallback so the boss fight stages instead of playing the vanilla starting cutscene.

## [v2.9.8.84] - 2026-12-19

### Fixed
- **`HkSilksongDamageScalingPatch` Android `TypeLoadException` (`SilksongMobileAPIPlugin`)**: Removed the explicit `new[] { ..., typeof(int), ... }` parameter-type array from `[HarmonyPatch(typeof(HeroController), nameof(HeroController.TakeDamage))]`, which caused Unity Android's `GetCustomAttributes` to throw `TypeLoadException: Could not load type 'System.Int32' from assembly 'netstandard, Version=2.1.0.0'` (`HarmonyBridge` L313/L325) and skip installing the `TakeDamage` hook. `HeroController.TakeDamage` has only one overload, so omitting the `Type[]` argument installs the hook cleanly.
- **Mentor Vespa Preload Diagnostics (`AssetHelperBridge`)**: Promoted the two one-time `[MentorVespaBridge]` Shelf and Borrow preload summary lines from `LogDiagnosticInfo` to `LogDiagnosticAlways` so Vespa asset preload status is always visible in `LogOutput.log`.

## [v2.9.8.83] - 2026-12-19

### Added
- **HK-Only Silksong Damage Scaling (`SilksongMobileAPIPlugin`, `AssetHelperBridge`)**: Added `HkSilksongDamageScalingPatch` (Harmony Prefix on 5-param `HeroController.TakeDamage`) with config toggle `[BossFixes] HkSilksongDamageScaling` (default `true`). Strictly gated to active Hollow Knight (`HkCore` / Godhome) scenes via `AssetHelperBridge.IsActiveSceneHk` (single volatile bool fast-exit on all vanilla Silksong scenes/bosses). Scales HK enemy/boss hits (`ENEMY`, `NON_HAZARD`, `EXPLOSION`) from `1 -> 2` masks and `2 -> 3` masks (Attuned `2/3`, Ascended `4/6` via `TakeDamage`'s `BossLevel == 1` multiplier, Radiant unchanged) while excluding `Self`/`Acid`/`SilkAcid`/`NonLethal`/`MidChain` flags and keeping environmental hazards (spikes, pits/falling into empty space, acid, coal, sink, respawn pits) at their original 1-mask damage.

## [v2.9.8.82] - 2026-12-19

### Changed
- **Startup Native Shader Diagnostic (`AssetHelperBridge`)**: Promoted the one-time startup `[HkCoreShaderGuard] Captured ... native Android shader(s)` log from `LogDiagnosticInfo` to `LogDiagnosticAlways` so the full list of Android-native shaders is always visible in `LogOutput.log` and `ModLog.log`.

## [v2.9.8.81] - 2026-12-19

### Fixed
- **Post-Cutscene / Save Creation `SIGSEGV` in `RuntimeType.CheckValue` (`RuntimeHybridCLRAdapterBuilder`, `HarmonyBridge`)**: Traced `tombstone_00` (`#07 0x062dc67c RuntimeType.CheckValue` → `String.Format("Object of type '{0}' cannot be converted to type '{1}'.", ...)` on `x20 = 0x7AF0242358` `Il2CppByRef`) to `CanInvokePatchForInstanceAndResult` skipping `instance`/`resultBox`/`targetArgs` type validation when `meta.NeedsAnyRuntimeTypeCheck` was false, allowing an unsafe/mismatched object into `p.Method.Invoke(null, invokeArgs)`. Always validate non-`object` bindings with a zero-allocation `ReferenceEquals` fast path before `Method.Invoke`, and log rejected field names in `FieldGetValueSafe`/`FieldSetValueSafe` only on the failure branch.
- **`GG_Entrance_Cutscene` Additive Particle Shader Fallback (`AssetHelperBridge`)**: Added `Particles/Additive`, `Sprites/Additive`, and `tk2d/AdditiveVertexColor` to startup native Android shader capture, logged the captured native shader list once at startup, and matched any captured `*Additive*` shader before falling back to alpha-blended `Sprites/Default`.

## [v2.9.8.80] - 2026-12-19

### Fixed
- **Normal & Godseeker Save Creation `SIGSEGV` in `FieldGetValueSafe` / `FieldSetValueSafe` (`HarmonyBridge`)**: Traced `tombstone_00` (`x0 = 0`, `x20 = 0x7AF0242358`, `x5 = "GameManager"`) after `[TypeGuard] Blocked unsafe IsAssignableFrom at 'Cecil.FieldGetValue'` (`Il2CppByRef`) to `FieldGetValueSafe` and `FieldSetValueSafe` interpolating `{field.DeclaringType}`, `{obj.GetType()}`, `{value.GetType()}`, and `{ft}` directly into `ArgumentException` messages (`RuntimeType.ToString()` → `Class::IsGeneric(NULL)`). Replaced all three exception messages with `RuntimeHybridCLRAdapterBuilder.SafeTypeLabel(...)`.
- **Install Mods Screen Stuck on 5 Fallback Mods (`InGameModMenu`)**: `FetchThunderstoreCatalogRoutine()` fetched the full Thunderstore catalog asynchronously without refreshing the open `Install Mods` screen (`_installModsScreen`) and kept `_storeCatalogRequested = true` permanently after a failed/timed-out request. Added `NativeModMenu.RefreshInstallModsScreenIfOpen()`, live `INSTALL MODS (LOADING...)` status row, `try/finally` retry reset on failure, `OnDisable`/`OnDestroy` state reset, and a 30s web request timeout.

## [v2.9.8.79] - 2026-12-18

### Fixed
- **Post-Cutscene `GG_Atrium` `SIGSEGV` When Logging Rejected `Type` (`RuntimeHybridCLRAdapterBuilder`, `HarmonyBridge`)**: Traced `tombstone_01` (`#00 0x04046ec0 Class::IsGeneric(0x0)` ← `#01 0x0311fdc0` ← `#02 0x062dd14c` ← `#03 0x062dd9b4`, with `x5` pointing to `"InvalidTypeEnum_0x24"`) to `SafeIsAssignableFrom` and `EnsureSafeFieldDeclaringType` calling `.FullName` on an already-rejected `Type` during diagnostic logging (`RuntimeType.get_FullName` invokes `Class::IsGeneric(NULL)`). Added `SafeTypeLabel(Type, bool)` so rejected types never invoke `.FullName` / `.Name` / `.ToString()` and instead format safely via `TypeHandle.Value`.

## [v2.9.8.78] - 2026-12-18

### Fixed
- **Mods Not Loading / Missing Godseeker Mode Button (`RuntimeHybridCLRAdapterBuilder`, `HarmonyBridge`)**: Fixed `MissingMethodException` thrown on every `IsValidRuntimeTypeForAssignable` / `SafeIsAssignableFrom` call in `v2.9.8.77` (caused by IL2CPP-stripped `Marshal.ReadByte`/`ReadIntPtr`/`ReadInt32` and unspecialized value-type `ConcurrentDictionary<IntPtr, bool>` / `ConcurrentDictionary<IntPtr, byte>`), which blocked `BaseUnityPlugin` discovery and prevented `HkCore` / `HkBossLoader` from instantiating. Replaced with direct `unsafe` pointer reads (IL `ldind`) and AOT-verified `Dictionary<Type, object>` / `HashSet<string>` caches.

## [v2.9.8.77] - 2026-12-18

### Fixed
- **IL2CPP + HybridCLR `RuntimeType.IsGenericTypeDefinition` Native `SIGSEGV` (`RuntimeHybridCLRAdapterBuilder`, `HarmonyBridge`)**: Traced `#00 pc 0x04046ec0` (`il2cpp::vm::Class::IsGeneric(0x0)`) ← `#01 pc 0x031e5440` (`0x062d9f64` → `0x062efe88` → `0x0311ff24`) in `libil2cpp.so` to `System.RuntimeType.get_IsGenericTypeDefinition()` calling `il2cpp::vm::Class::FromIl2CppType(type, true)` (returning `NULL` for unresolved/open HybridCLR generic instantiations, generic-param arrays, pointers, or function pointers) and tail-calling `Class::IsGeneric(NULL)` without a null check. Added pure-managed 64-bit `Il2CppType*` / `Il2CppGenericClass*` pre-validation (`IsSafeIl2CppTypePointer`) and reordered `IsValidRuntimeTypeForAssignable` so `IsGenericParameter`, `IsByRef`/`IsPointer`, `Il2CppType*` layout checks, and `HasElementType` run strictly before `IsGenericTypeDefinition` / `ContainsGenericParameters`. Added diagnostic `[TypeGuard]` logging if `FieldGetValueSafe`/`FieldSetValueSafe` blocks an unsafe `DeclaringType`.

## [v2.9.8.74] - 2026-12-18

### Fixed
- **Post-Cutscene `GG_Atrium` Native `SIGSEGV` in `MonoField.GetValue` (`HarmonyBridge`, `CecilEngine`)**: Traced `#02 pc 0x061a914c` (`token=0x06002ccd`) in `libil2cpp.so` to AOT `System.Reflection.MonoField.GetValue(object)` calling `DeclaringType.IsAssignableFrom(obj.GetType())` -> `il2cpp::vm::Class::IsAssignableFrom(x19, NULL)` -> `Class::Init(NULL)`. Added `HarmonyBridge.FieldGetValueSafe` / `FieldSetValueSafe` (pure managed `SafeIsAssignableFrom` validation + direct `MonoField.GetValueInternal` / `SetValueInternal` dispatch), rewrote `FieldInfo.GetValue(object)` and `FieldInfo.SetValue(object, object)` in `CecilCore` (`CacheVersionTag = v29874`), and routed `GetFieldValueBestEffort` / `SetFieldValueBestEffort` through the safe shims.
- **`GG_Entrance_Cutscene` Diagnostic Probe (`AssetHelperBridge`)**: Extended the one-shot `GG_Entrance_Cutscene` diagnostic coroutine (`+1s` inactive/active renderers with texture format + `+10s`/`+15s` active renderers & `Blanker White` state) to capture exact live cutscene renderer/texture/blanker state.

## [v2.9.8.68] - 2026-12-18

### Fixed
- **HK1 / Godhome Cutscene & Scene Shaders (`AssetHelperBridge`)**: Captured Silksong's native Android-compiled `Shader` instances at startup (before `HkCore` loads desktop PC shaders from `hk_shaders_glvk.bundle`) and rebound HK1 scene materials (`Renderer`, `tk2dBaseSprite`, non-default `Graphic`, excluding `TextMeshPro/*`) to native Android shaders once per scene load, fixing opaque black/white cloud cutouts and hidden black cutscene dialogue in `GG_Entrance_Cutscene`.

## [v2.9.8.67] - 2026-12-18

### Added
- **OTA Update Screen Changelog Feed (`InGameModMenu`)**: Added a rotating `WHAT'S NEW (1 / N)` card to the IRIS OTA update loading screen that cycles through plain-English `Highlights` from `00_IRIS/plugin.json` every `2.4s`, resets cleanly when fresh manifest notes arrive, and hides automatically on update failure.

### Fixed
- **Godseeker Cutscene Dialogue & Lag (`HarmonyBridge`)**: Streamed `HkCore/hk_lang.json` via `Newtonsoft.Json.JsonTextReader` (loading only the active language + `EN` fallback to avoid a 40–60 MB startup heap spike) and injected missing sheets (`CP3`, etc.) into `TeamCherry.Localization.Language._currentEntrySheets` with automatic reload on `Language.DoSwitch`, fixing broken cutscene text and stack-trace stutter without overwriting vanilla Silksong text.

## [v2.9.8.66] - 2026-12-18

### Fixed
- **Pre-DLC Thunderstore Mod Compatibility (`CecilEngine`, `HarmonyBridge`, `BepInExShims`)**:
  - Audited all 392 eligible pre-DLC Thunderstore code mods (424 DLLs) against Android `Assembly-CSharp.dll` and `BepInEx.dll`.
  - Bridged 13-arg `DialogueYesNoBox.Open(..., TakeItemTypes, DisplayType)` calls to Android's 12-arg overload using branch-safe in-place `Pop` + `Call` rewriting (`RaincloudTheDragon-MerchantStacker`).
  - Bridged 4-arg `BepInEx.Logging.DiskLogListener..ctor` calls to Android's 5-arg constructor (`fileLimit = 5`) with branch-safe in-place `Ldc_I4_5` + `Newobj`/`Call` rewriting (`flibber-RotatingLogs`, `flibber-FilteredLogs`).
  - Bridged `BepInEx.PluginInfo.get_Dependencies` via a thread-safe `ConditionalWeakTable` attribute extractor (`silksong_modding-Modlist`).
  - Bridged `HarmonyLib.HarmonyMethod.after` and `before` fields via `ConditionalWeakTable` metadata helpers (`Fabulator_K-Hold_to_Skip`).
  - Fixed `HarmonyLib.PatchProcessor.Patch()` return type (`MethodInfo`), added fluent `AddPrefix`/`AddPostfix`/`AddTranspiler`/`AddFinalizer`/`AddILManipulator` multi-patch queuing, and guarded `Unpatch(HarmonyPatchType, string)` against wiping unrelated hooks (`Yukikaco-Cinematic_Unity_Explorer`, `UniverseLib.Mono`).
  - Added `OpCodes.Ldsflda` (`0x7F`), `Transpilers.EmitDelegate<T>`, `CodeInstruction.Call` (all 6 Harmony 2.x overloads with `Type::Method` and `UnaryExpression` unwrapping), `LoadField`, and `StoreField` (`archdodo-Extra_Tool_Colors`, `vice-AlternateCrests`, `kaycodes13-ILLine`).
- **Godseeker Mode Fresh Save NRE (`AssetHelperBridge`)**:
  - Initialized `PlayerData.unlockedBossScenes` to an empty `List<string>` when `null` in `HkCoreSyncOverlayToPlayerData()` and on `SceneManager.sceneLoaded` for HK scenes, fixing 4x `NullReferenceException` in `BossScene.IsUnlockedSelf` (`BossSequenceDoor.Start`) when entering `GG_Atrium` on a new Godseeker save (`HkBossLoader` / `HkCore`).

## [v2.9.8.65] - 2026-12-18

### Added & Hardened
- **Pre-DLC Thunderstore Version Lock (`InGameModMenu`)**:
  - Locked Thunderstore catalog resolution to versions published strictly before the *Sea of Sorrow* DLC release (`2026-12-11T15:00:00Z`) so pre-DLC modded Android APK users automatically install the last pre-DLC version of mods and dependencies instead of DLC-updated builds.
- **Low-End Phone Cache Integrity & Atomic Writes (`CecilEngine`, `EmbeddedPayloads`)**:
  - Switched `.shim.bin`, `.res.bin`, and `.rewritten.bin` writes to atomic `.tmp` + `File.Move` and added a `.rewritten.fnv` full-byte FNV-1a integrity digest verified before loading cached bytecode (purging and rebuilding cleanly if truncated by an Android OOM kill).
  - Removed 4-byte sampling on >256 KB DLLs in `ComputeFnv1a64` and auto-derived the cache folder name from `CecilEngine`'s `ModuleVersionId` (`.cecil_cache_<mvid>`) to eliminate cache version drift.
- **OTA SHA-256 Verification & Safe Atomic ZIP Extraction (`InGameModMenu`, `00_IRIS/plugin.json`)**:
  - Added `"Sha256"` digest verification in `IrisRemoteUpdater.CoDownloadAndApplyUpdate` before replacing `IRIS.dll`.
  - Updated `ExtractZipBytesSafe` to extract into a temporary staging folder before committing, enforce a 512 MB uncompressed size cap, and validate `..` path segments without rejecting legitimate filenames like `foo..dll`.
- **Diagnostics & Docs (`PrecompiledHookPool`, `README.md`)**:
  - Added a one-shot warning log when any precompiled Harmony hook pool bucket is exhausted.
  - Updated `README.md` with accurate runtime-patching wording, `.cecil_cache_<mvid>` reference, and Mono.Cecil (MIT) license attribution.

## [v2.9.8.64] - 2026-12-18

### Changed & Cleaned Up
- **Removed Dead Stitchwork Support & Strengthened Auto-Disable (`CecilEngine`, `HarmonyBridge`, `RuntimeHybridCLRAdapterBuilder`, `InGameModMenu`, `SilksongMobileAPIPlugin`)**:
  - Removed all dead Stitchwork runtime IL rewrites, UI touch/tab helpers, dialogue sync, and hook-skip shims.
  - Updated `InvokeImportSkin()` to import skin archives directly into `PatchWork/Skins/`.
  - Hardened auto-disable detection so any detected Stitchwork DLL or folder is automatically renamed to `.dll.disabled` and marked with `disabled.txt`.

## [v2.9.8.63] - 2026-12-18

### Fixed & Improved
- **CecilCore Cache & Disposal (`CecilEngine`, `CecilRuntimeRewriter`, `EmbeddedPayloads`)**:
  - Bumped Cecil disk cache folder to `.cecil_cache_v29863` so stale pre-v2.9.8.52 cached DLLs are pruned and rebuilt with all latest IL rewrite rules.
  - Disposed `AssemblyDefinition` instances via `using` in `RewritePCModAssembly` and `SynthesizeUnifiedFsmUtilAssembly` to reduce startup memory retention.
  - Fixed `CecilRuntimeRewriter.EnsureInitialized()` to only set `_initialized = true` after `CecilEngine` methods bind successfully so transient failures do not permanently lock out rewriting.
- **Harmony Unpatch Support (`HarmonyBridge`, `RuntimeHybridCLRAdapterBuilder`)**:
  - Implemented `UnpatchSelf`, `UnpatchId`, and `UnpatchMethod` backed by `UnregisterAllHooksForOwnerId` and `RemovePatchFromChain` instead of empty no-ops.
- **OTA Updater & Skin Importer (`InGameModMenu`)**:
  - Hardened `.bak` rollback in `CoDownloadAndApplyUpdate` so `IRIS.dll` is never deleted unless `IRIS.dll.bak` is successfully created first.
  - Fixed cache-buster query appending (`?t=` vs `&t=`) for manifest and DLL URLs that already contain query parameters.
  - Fixed `InvokeImportSkin()` to extract skin archives directly into `Stitchwork/Skins/` instead of `BepInEx/plugins/`.
- **Always-On Low-RAM Mode & Build Metadata (`AssetHelperBridge`, `SilksongMobileAPI.csproj`)**:
  - Enforced `IsHkLowRamActive()` to always return `true` so HK1 low-RAM memory protection stays active on all Android devices.
  - Aligned `.csproj` `<Version>` and `<FileVersion>` to `2.9.8.63`.

## [v2.9.8.62] - 2026-12-16

### Changed
- **Default Low-RAM HK1 Mode (`SilksongMobileAPIPlugin`)**: Set `BossFixes.HkLowRamMode` default to `true` so pre-load stale bundle unloading, unused asset purges, `mipmapLimit=2`, and 512px/256px HK1 texture caps are active out of the box.
- **Documentation & Issue Tracking**: Updated `README.md` with AI Disclosure, Note for Mod Authors, refreshed flat dark motion-graphics hero GIF, updated `CHANGELOG.md`, and logged remaining known issues.

## [v2.9.8.61] - 2026-12-16

### Added & Fixed
- **Low-RAM HK1 Memory Guard (`AssetHelperBridge`, `SilksongMobileAPIPlugin`)**:
  - Added `BossFixes.HkLowRamMode` and `IsHkLowRamActive()` (also auto-detects `SystemInfo.systemMemorySize <= 4096`).
  - Upgraded `TrimMemoryForHkTransition` to unload stale per-scene `HkCore.HkScenes.loaded` AssetBundles (`Unload(true)`) and run `Resources.UnloadUnusedAssets()` + GC *before* the next HK1 scene allocates, while never touching `common`, `shared`, `shader`, active, or incoming target bundles.
  - Lowered HK1 texture downscale caps to `512px` (boss) and `256px` `RGBA4444` (arena/background) and `QualitySettings.globalTextureMipmapLimit = 2` when Low-RAM mode is active, restoring the original mipmap limit on exit to Silksong scenes.

## [v2.9.8.60] - 2026-12-16

### Added & Fixed
- **Default Dark Mode & UI Contrast Fixes (`SilksongMobileAPIPlugin`, `InGameModMenu`)**:
  - Added `UI.DarkMode` (`CfgDarkMode`, default `true`) with live `Theme: Dark` / `Theme: Light` toggle in the Mod Console header and instant `ApplyModConsoleTheme()`.
  - Updated `PondUiTheme` across the Mod Console, `FastPreloaderUI`, and IMGUI fallback to flat neutral dark grays (`#0F1115` / `#16191F` / `#1F242D`, 1px `#2A2F3A` borders, `#F1F3F6` ink, `#E06D53` coral accent).
  - Fixed hidden/low-contrast text in `CreateUGuiHoldDownloadButton`, `PondUiTheme.MapButtonColors` / `MapLabelColor`, `IrisUpdateBlinkBehavior`, and IMGUI status colors while leaving the native Silksong Mods menu untouched.

## [v2.9.8.59] - 2026-12-06

### Added & Fixed
- **Mentor Vespa Support (`AssetHelperBridge`, `SilksongMobileAPIPlugin`)**: Added `BossFixes.EnableMentorVespaBridge` loading-screen preloader for `Kiahah-Mentor_Vespa-1.0.1` (`BossKit.World.Shelf` + `Borrow` bundles).
- **Portable Project Paths**: Updated `SilksongMobileAPI.csproj` and `CecilCore/SilksongMobileAPI.CecilCore.csproj` to use relative `../lib/` and `.tmp_build/` paths.

## [v2.9.8.58] - 2026-11-25

### Added & Fixed
- **Direct File Picker & Config Exposure (`SilksongMobileAPIPlugin`, `InGameModMenu`)**: Wired `IMPORT MOD`, `IMPORT SAVE`, and `BACKUP SAVE` directly to `NativeFilePicker`, exposed IRIS configs in the Mod Configs tab, and added two-way Pale Automaton parry freeze sync.

## [v2.9.8.32] - 2026-11-23

### Added & Fixed
- **Third Acolyte (`Kiahah-ThirdAcolyte`) Full Android Support (`AssetHelperBridge`, `CecilEngine`, `SilksongMobileAPIPlugin`)**:
  - Added loading-screen shelf preloading (`Song Reed Grand`) and Borrow bundle preloading (`73/73` wants) behind `BossFixes.EnableThirdAcolyteBridge` (default `true`), plus `THIRD_ACOLYTE_SUPER/MAIN` title seeding.
  - Eliminated mid-fight lag spikes by neutralizing synchronous GPU `ReadPixels` in `ThirdAcolyte.Core.Spray::BodyPoints` and compressed-clip `AudioClip.GetData` in `ThirdAcolyte.Boss.Moves.ChoirBurst/Choir::Transient` (`0.69f`).
  - Restored stripped `UnityEngine.ParticleSystem.EmitParams` and `ParticleSystem.Particle` property accessors (`position`, `velocity`, `startSize`, `startLifetime`, `remainingLifetime`, `startColor`) via native IL field bridges (`ldflda`/`ldfld`/`stfld`), fixing stationary 5-second white-circle particles across `ThirdAcolyte` and `Bonemaster`.
  - Upgraded `BonemasterFindMaterial` and `BonemasterPicturesFind` to refresh once per `(activeScene.handle, sceneCount)` change on miss for additive boss scenes (`Hang_04` + `Hang_04_boss`).
  - Bumped Cecil disk cache to `.cecil_cache_v29832`.

- **Godhome & Pantheon Stability (`AssetHelperBridge`, `SilksongMobileAPIPlugin`, `InGameModMenu`)**:
  - **Skip Pantheon Boss** (`BossFixes.EnablePantheonBossSkip`, default `true`): 2s-debounced skip button in PC Mods & Keys Console supporting both Direct/Journal and Native Godhome Door Pantheons.
  - **Finished HK Boss Unloader** (`BossFixes.UnloadFinishedHkBosses`, default `true`): post-load unloader for finished `GG_*` scenes and non-active per-scene bundles in `HkCore.HkScenes.loaded`, followed by async `Resources.UnloadUnusedAssets()` + Gen0 GC.
  - **Pantheon End Sequence & Entrance Fixes** (`BossFixes.FixPantheonEndSequenceReturn`, `BossFixes.FixPantheonEntranceWhiteScreen`): resolved infinite loading screen & unsaved Pantheon completion on return to `GG_Atrium`/`GG_Atrium_Roof`, and fixed white-screen softlock in `GG_Boss_Door_Entrance`.
  - **Grimm Phase 1 Fix** (`BossFixes.FixGrimmPhase1Stall`): resolved `GG_Grimm` Phase 1 stall in Native Pantheons and Statues.

## [v2.9.8.23] - 2026-11-22

### Added & Enhanced
- **Lost and Chained Integration & Stability (`PlayMakerHybridCLRBridge`, `CecilEngine`, `AssetHelperBridge`)**:
  - Fixed 1000-iteration loop in GMS's `Attack Control` FSM (`Idle -> Idle Choice -> Idle 1`) by updating `CloneFsmStateSafe` to match PC PlayMaker `CopyState` semantics (skipping runtime `Silksong.FsmUtil.Actions.LambdaAction` and `Silksong.FsmUtil.Actions.DelegateAction<>`).
  - Resolved HybridCLR `AllocStackSlot` register overflow in `GMSMain.PatchHand` with compact table-driven bytecode patching (`LostAndChained_PatchHandSafe`).
  - Tightened Cecil Rule 9c parameter validation for `FsmUtil.InsertMethod` and `AddMethod` overload rewriting.
  - Added non-GameObject `ManagedAsset<T>` loading for audio clips and music cues (`ManagedAsset<AudioClip>`, `ManagedAsset<MusicCue>`) directly from APK bundles.
  - Suppressed full-arena white falling dust and persistent rubble particle effects during GMS fight (`LcGateRubbleFieldDust`, `LcDisableTempRoarRubbleOnce`).
  - Added `AssetHelper` v1.2.2 to v1.3.2.1 `ManagedAsset<T>.Load`/`IsLoaded` ABI bridge.

- **Pale Automaton Boss & Parry Freeze (`AssetHelperBridge`, `RuntimeHybridCLRAdapterBuilder`, `SilksongMobileAPIPlugin`)**:
  - Implemented parry freeze frame timing via `DamageHero.NailClash` postfix invoking `GameManager.FreezeMoment(FreezeMomentTypes.NailClashEffect)`, configurable via `BossFixes.PaleAutomatonParryFreeze`.
  - Added `StripPaleAutomatonDeactivateComponents` to remove `DeactivateIfPlayerdata*` and `PersistentBoolItem` components on `hang_17b` ("Boss Scene - To Additive Load") templates, ensuring Song Knight activates cleanly.
  - Guarded and unstuck Song Knight wake transitions in `Arborium_11`.

- **Godhome & Hollow Knight 1 Hub & Arena Fixes (`AssetHelperBridge`, `RuntimeHybridCLRAdapterBuilder`)**:
  - Prevented native IL2CPP `SIGABRT` crashes on inventory/crest switching in Godhome by skipping unsafe `FieldRefAccess` hooks on `InventoryItemToolManager` and `InventoryToolCrestSlot` in `HkBossLoader.HkBindings`.
  - Enabled bench persistence across save & quit in Godhome hubs (`GG_Atrium`, `GG_Workshop`, `GG_Atrium_Roof`) with `BossFixes.AllowGodhomeBenchRespawn`, hooking `GameManager.SetDeathRespawnSimple` and `SaveGame`.
  - Cleaned up statue boss fight completion handling and routed non-lethal pantheon death respawns safely.
  - Added hardware-compressed Android texture detection (`ASTC` / `ETC2`) in memory guards to bypass redundant decompression.
  - Updated Godhome floating bubble launcher with opaque black King's Brand symbol on white circle.

- **Mod Management, Author Credits & Policy (`InGameModMenu`, `SilksongMobileAPIPlugin`)**:
  - Added automatic `credits.txt` generation in mod directories for imported and downloaded mods, thanking original creators and providing takedown contact details (`loremx0` on Discord).
  - Added a themed 7-second startup disclaimer overlay detailing mod porting context and auto-generated credits.
  - Enforced catalog filtering: excluded Architect (+ dependents), Stitchwork skins/assets, SSMP (+ addons), and removed `HkCore`/`HkBossLoader` from online download lists while preserving local runtime loading.
  - Disabled SSMP and SSMP addon runtime bootstrapping.

- **Performance & Cecil Bytecode Cache (`CecilEngine`, `SilksongMobileAPIPlugin`)**:
  - Disabled verbose API diagnostic logging by default (`Diagnostics.EnableVerboseApiLogging = false`) to eliminate idle I/O disk stutters.
  - Cached `DamageHero.NailClash` hook chain for zero-lock O(1) parry dispatch.
  - Bumped Cecil bytecode cache to `.cecil_cache_v2986` with automatic cleanup of obsolete cache directories.

- **Documentation & README Overhaul (`README.md`)**:
  - Streamlined and modernized `README.md` with updated architecture overview, tested mod list highlights, and clean build instructions.

## [v2.9.7.1] - 2026-11-20

### Added & Enhanced
- **Godhome & Hollow Knight 1 Boss Battles (`SilksongMobileAPIPlugin` & `AssetHelperBridge`)**:
  - Integrated 44-boss `HkBossCatalog` (Pure Vessel [APEX], Nightmare King Grimm [DREAM], Absolute Radiance [APEX], Sisters of Battle [ALT], Sly, Sheo, Oro & Mato, etc.) and `HkPantheonCatalog` (Pantheon of the Master, Artist, Sage, Knight, and Hallownest).
  - Implemented native Hunter's Journal UI overlay (`HkNativeJournalController`) with difficulty selection (Attuned, Ascended, Radiant) and binding toggles (Nail, Shell, Charm/Pouch, Soul/Spool).
  - Added direct boss & pantheon fight launcher (`StartDirectHkBossFight`, `StartDirectHkPantheon`, `LaunchSingleHkBossInternal`) with automatic scene transitions.
  - Implemented bench state persistence and dream return safety (`EnsureDirectHkBenchReturnHookInstalled`, `DirectHk_ReadyForRespawn_Prefix`, `DirectHk_BeginSceneTransition_Prefix`, `DirectHk_DoDreamReturn_Prefix`, `ReturnToSavedBenchFromDirectHk`): captures player bench location and state outside HK scenes, cleanly restoring Hornet upon defeat or dream return.
  - Quick Godhome launcher button embedded into the floating bubble with custom icon and UI sound effects.

- **Precompiled Hook Pool (`PrecompiledHookPool` & `RuntimeHybridCLRAdapterBuilder`)**:
  - Implemented zero-allocation precompiled hook pool supporting high-frequency delegate signatures (`I0_V`, `I0_B`, `I0_I`, `I0_S`, `I0_E`, `I1B_V`, `I1S_V`, `I1S_B`, `I1S_S`, `I1S_I`).
  - Integrated fast pool lookup into `RuntimeHybridCLRAdapterBuilder.TryAcquireHookPair`, bypassing runtime dynamic code generation and accelerating mod patch binding on HybridCLR.

- **Addressables Scene Loading Bridge (`AssetHelperBridge`)**:
  - Registered `HkCoreAddressablesSceneLocator` and `HkCoreSceneProviderWrapper` to intercept Addressables scene load requests (`EnsureHkCoreAddressablesSceneBridgeRegistered`), enabling seamless loading of ported Hollow Knight scenes through Addressables.

- **Combat Physics & Pogo Recoil (`RuntimeHybridCLRAdapterBuilder`)**:
  - Added downward pogo bounce (`HeroController.Bounce`, `ResetAirMoves`) and horizontal recoil (`HeroController.Recoil`) for Hornet when striking HK1 boss colliders in HK boss scenes.

- **Mobile Memory Optimization & VRAM Protection (`AssetHelperBridge`)**:
  - Added `DownscaleOversizedHkSceneTextures` to dynamically detect and downscale high-resolution 4K/8K scene textures to mobile GPU-safe dimensions (2048px max), preventing Out-Of-Memory (OOM) crashes.
  - Added proactive memory trimming (`TrimMemoryForHkTransition`, `EnsureHkMemoryGuardInstalled`) to flush unused assets and perform garbage collection prior to heavy scene loads.

- **IL2CPP & Reflection Compatibility (`CecilEngine` & `AssetHelperBridge`)**:
  - Added IL2CPP-safe dictionary access bridges (`SafeDictGet_Str_VT2StrStr`, `SafeDictGetKeys_Str_VT2StrStr`, `SafeDictTryGet_Str_VT2StrArrStrArr`, `SafeDictGet_Str_VT2StrInt`, `SafeDictContainsKey_Str_VT2StrInt`) to prevent generic type stripping crashes in `HkCore` and `HkBossLoader`.
  - Added `TextInfoToTitleCaseSafe` string casing polyfill, replacing stripped `System.Globalization.TextInfo::ToTitleCase`.
  - Allowed `HkCore.PlayerDataOverlay::InHkCode` to execute natively, preserving native Silksong HUD and Hero state in HK scenes.
  - Bumped Cecil cache version to `.cecil_cache_v29626` and automatic cleanup of legacy cache directories.

- **Localization Parsing Guard (`HarmonyBridge`)**:
  - Excluded non-localization JSON manifests (`hk_lang.json`, `hk_common.json`, `hk_playerdata.json`, `manifest.json`, `hall.json`) from generic string-table localization parsing to prevent key collisions.

- **Documentation Overhaul (`README.md`)**:
  - Overhauled project README with architecture deep-dives, developer integration guides (floating bubble registration, settings menus, safe logging), install instructions, profile management, and troubleshooting tips.

## [v2.8.0] - 2026-11-16

### Fixed & Corrected
- **Runtime Mod Hook Deactivation & Unload (`InGameModMenu` & `SilksongMobileAPIPlugin`)**:
  - Implemented `DeactivateLoadedModRuntime` and `UnregisterAllHooksForMod`. When a mod is disabled or uninstalled in-game, its registered prefixes, postfixes, finalizers, and MonoMod detours are detached from runtime chains, preventing leaked invulnerability hooks (such as `AuricAegis` parry gating) from persisting across boss encounters.
  - Automatically destroys child `MonoBehaviour` and `BaseUnityPlugin` instances associated with unloaded mod assemblies.
  - Neutralizes persistent God Mode if `CheatManager.Invincibility == 3`.

- **Enemy Death Hook Bridging (`RuntimeHybridCLRAdapterBuilder` & `HarmonyBridge`)**:
  - Added `InvokeBridgedHealthManagerDieChains(hm, lastHit)` to dispatch `HealthManager::Die` prefix and postfix calls from fatal hits, fixing dropped enemy death hooks in `DoubleEnemiesMod`.

- **Harmony Reflection Shims (`BepInExShims`)**:
  - Implemented `Traverse.GetValueType()`, `Traverse.Fields()`, `Traverse.Properties()`, and `Traverse.Methods()`, resolving `MissingMethodException: HarmonyLib.Traverse::Fields` in `RebalancedCrests`.

- **Debug God Mode Neutralization (`CecilEngine`)**:
  - Strips all `HarmonyPatch` attributes from `Awakened_Grand_Mother_Silk.Source.Patches.DebugPatches` at rewrite time, preventing player God Mode.

- **AssetBundle Platform Path Resolution (`AssetHelperBridge`)**:
  - Added `ResolveAndroidBundlePath` and `LoadAssetBundleFromFileSafe` to resolve missing asset bundles from `aa/Android/` and memory, preventing frame-1 NRE crashes in `AwakenedGrandMotherSilk`.

- **Boss Encounter Flow & Parries (`AssetHelperBridge`)**:
  - Added `PostPrimedSentinelOnFsmEnabled` (clamps scaled Song Knight HP back to 1800 so Phase 2 is reachable) and `PrePrimedSentinelDeathReset` (unsets invincibility and fires `ZERO HP` event upon defeat).

- **Generic MonoMod Detour Hooking (`HarmonyBridge` & `RuntimeHybridCLRAdapterBuilder`)**:
  - Added `RegisterMonoModDetourChain` and generic `OrigTracker` delegates, supporting non-SSMP MonoMod `new Hook(...)` calls for mods like `HeartlessBellhome`.

- **Performance & Assembly Resolution (`CecilEngine` & `HarmonyBridge`)**:
  - Rewrites parameterless `Harmony.PatchAll()` to pass the calling mod assembly name, enabling proper patch discovery under HybridCLR.
  - Stubs `TribeTowerPerformance.BloodHook.Install` to prevent `ObjectPool.Spawn` parameter mismatch errors.
  - Replaces `HKS1in10000` per-pixel bitmap loop with fast `ImageConversion.LoadImage`.

## [v2.7.9] - 2026-11-16

### Fixed & Corrected
- **BepInExShims / ReflectionHelper**:
  - Replaced `System.Threading.Tasks.Parallel.Invoke` inside `PreloadCommonTypes()` with sequential calls to `CacheFields<T>()`. This eliminates runtime `MissingMethodException: MethodNotFind System.Threading.Tasks.Parallel::Invoke` caused by Unity IL2CPP BCL stripping on Android during HybridCLR bootstrap.

## [v2.7.6] - 2026-11-16

### Fixed & Corrected
- **BepInExShims / MobileVirtualInput**:
  - Implemented `ParseKeyName(string)` helper mapping `UnityEngine.InputSystem` button/key names and aliases (`enter`, `ctrl`, `shift`, `alt`) to Unity `KeyCode`.
  - Added `RegisterUnityInputAction(object, KeyCode)` stub to resolve unresolved compiler reference.

## [v2.7.2] - 2026-11-15

### Fixed & Corrected
- **Build Infrastructure & Tooling**:
  - Corrected `apply_v272_fixes.py` heredoc regex delimiter (`EOF_[A-Z_]*`) so all 9 C# source files correctly embed into `build_silksong_mobile_api.bash`.
  - Replaced illegal compile-time reference `typeof(BepInEx.Boot)` in `SilksongMobileAPIPlugin.cs` with safe runtime reflection and fallback to `Instance.gameObject`.
  - Added headless/sandbox fallback for `XDG_RUNTIME_DIR` in `build_silksong_mobile_api.bash` to prevent NuGet mutex `lstat` ENOENT crashes.
  - Bumped version across all components to `v2.7.2` (including `plugin.json` and `.cecil_cache_v272`).

- **AssetHelperBridge**:
  - Keep extracted scene templates `activeSelf=true` inside inactive container GameObject.
  - Ensure bound templates maintain `activeSelf=true` in `TryBindManagedAssetFromTemplateCache`.
  - Exclude additive Coral sub-scenes (`_boss`, `_base`, `_secret`, `_top`, `_mid`, `_left`, `_join`, `_arrow`) from `IsCurrentSceneInCoral`.
  - Filter additive Coral sub-scenes early in `ShouldSkipPharloomsGlorySceneLoaded`.
  - Added `PharloomsGloryGetActiveScene`, `PharloomsGloryBeforeSceneModify`, and `PharloomsGloryAfterSceneModify` with cleanup for `currentlyAddedGameObjects` and `WindCameraRegion`.
  - Added direct IL redirect target `AndroidSceneAssetRepacker_StartExtract_Redirect`.
  - Automatically unload lingering background extraction scenes (`Hang_17b`, `Memory_Coral_Tower`, `Hang_02`, `Hang_03`, `Coral_26`, `Cradle_03`, `Song_24`, `Ant_04`).

- **RuntimeHybridCLRAdapterBuilder**:
  - Extended `ChainCallFrame` to preserve ByRef arguments and `HeroController.willThrowTool`.
  - Fixed `Marshal.SizeOf` on enum underlying types in `IsMultiSlotValueType`.
  - Installed real `nativeHarmony.Patch` on native `AssetHelper.dll` and `Silksong.FsmUtil.dll` methods.
  - Preserved and restored ByRef arguments and `HeroController.willThrowTool` through prefix and postfix call chains.

- **PlayMakerHybridCLRBridge**:
  - Only lock `FsmState` in `GetStateActionsSafe` when custom/mod `FsmStateActions` are present, eliminating lock contention on native states.

- **HarmonyBridge**:
  - Ensured `SceneManager.GetActiveScene()` matches `GameManager.sceneName` prior to `BeginSceneTransition`.
  - Guarded `CrossStitchMadness` Wait/TakeSilk patch on `HeroController.silkSpecialFSM` until initialized and in Idle state.
  - Added and registered `ToolItemManager_GetAttackToolBinding_Postfix` and 3 MemberRef bridges.

- **CecilEngine**:
  - Added IL redirects for `StartExtract`, `PharloomsGloryGetActiveScene`, and MemberRef bridges.
  - Removed `CanThrowTool` from WeaverCrest `IsWeaverEquipped()` override.
  - Weaved `PharloomsGloryAfterSceneModify` at the end of `SceneModifier.Modify(Scene)`.
  - Added `Nullable<T>` return unboxing support in `BuildSingleHookMethod`.

- **SilksongMobileAPIPlugin**:
  - Restored `plugin.json.disabled_architect` and top-level DLLs in `_knownNativeMobileFolders`.
  - Added `EnsureMissedNativeMobilePluginsLoaded` to recover native plugins missed by BepInEx bootstrap.
  - Removed `PantheonOfPharloom` from `_excludedArchitectOrPortingNames`.

- **InGameModMenu**:
  - Guarded against `MenuButtonList.SelectDelayed(null)` NullReferenceExceptions when selectable entries are empty.

---

## [v2.7.1] - 2026-11-15
- Initial diagnostic release for PC mod compatibility testing.
