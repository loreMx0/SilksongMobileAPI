# Silksong.AssetHelper — Android (HybridCLR Bridge) Port (`v1.3.2`)

This package contains the Android HybridCLR port of **[Silksong.AssetHelper](https://github.com/silksong-modding/Silksong.AssetHelper)** (`org.silksong-modding.assethelper`), allowing Silksong boss mods and content mods that depend on `AssetHelper` to load both non-scene and scene assets on Android.

## What Was Fixed for Android HybridCLR

1. **Removed PC-Only `MonoDetour` & `MonoMod.RuntimeDetour` Dependencies**:
   - PC `AssetHelper` hooked `StartManager.Start` using `MonoDetour` (`Md.StartManager.Start.Postfix`) and `Net35Polyfill.CopyToCompat` using `MonoMod.RuntimeDetour.Hook`, both of which fail on Android IL2CPP / HybridCLR.
   - The Android port drives the startup catalog and repacking coroutine directly from `AssetHelperPlugin.Start()` with zero `MonoDetour` or `MonoMod.RuntimeDetour` dependencies.
2. **In-Memory `Addressables` Resource Locator & Bundle Dependency Graph (`~5 ms` Startup)**:
   - On Android, `Application.streamingAssetsPath` points inside the APK (`jar:file:///.../base.apk!/assets`), where `System.IO.File.Exists` and `new FileStream(...)` fail.
   - Instead of opening 2,000+ `.bundle` files on disk with `AssetsTools.NET` at startup, `AddressablesData` constructs the bundle dependency lookup directly from the game's loaded `Addressables.ResourceLocators` in memory and registers an `AndroidInMemoryResourceLocator` (`IResourceLocator`) directly with `Addressables.AddResourceLocator(...)`.
3. **Android `OSFolderName` Auto-Detection (`Android` vs `StandaloneWindows64`)**:
   - PC `AssetPaths.OSFolderName` returned `""` on `RuntimePlatform.Android`. The Android port auto-detects the exact runtime bundle folder (`Android` or `StandaloneWindows64`) from `Addressables.ResourceLocators`.
4. **APK Zip Scene Extraction for `FromSceneAsset` Repacking**:
   - When a mod requests a scene object via `ManagedAsset<GameObject>.FromSceneAsset(sceneName, objPath)` / `AssetRequestAPI.RequestSceneAsset(...)`, `SceneRepacking` automatically extracts just the target scene `.bundle` from the Android APK (`jar:file://.../base.apk!/assets/...`), repacks the requested GameObjects into `BepInEx/cache/AssetHelper/repacked_scenes/{sceneName}.bundle` using `AssetHelperLib.dll` + `AssetsTools.NET.dll`, and deletes the temporary file.
5. **Removed `I18N` Hard Requirement**:
   - Built-in English loading strings replace `TeamCherry.Localization.Language.Get(..., "Mods.org.silksong-modding.assethelper")`.

---

## Building in Termux (`dotnet build -c Release`)

1. Copy `AssetHelper.cs` and `AssetHelper.csproj` into your build folder (e.g. `~/Projects/AssetHelper/`).
2. Copy `AssetHelperLib.dll` and `AssetsTools.NET.dll` (from the PC `AssetHelper` plugin folder) into your `lib/` folder alongside `BepInEx.dll` and `0Harmony.dll`.
   - *(Optional)* If you have `Unity.Addressables.dll`, `Unity.ResourceManager.dll`, and `UnityEngine.AssetBundleModule.dll` from the game's `Managed` folder, place them in `Assemblies/` (or `lib/`) so `AssetHelper.csproj` automatically enables `HAS_ADDRESSABLES_DLL`. Even without them, `AssetHelper.csproj` compiles cleanly out-of-the-box!
3. Run:
   ```bash
   dotnet build -c Release
   ```
4. Place the compiled `AssetHelper.dll` Together with `AssetHelperLib.dll` and `AssetsTools.NET.dll` inside:
   ```text
   /storage/emulated/0/Android/data/com.game.silksong/files/BepInEx/plugins/AssetHelper/
   ├── AssetHelper.dll
   ├── AssetHelperLib.dll
   └── AssetsTools.NET.dll
   ```
5. Also copy the compiled `AssetHelper.dll` into your Termux `lib/` folder so any boss mod you compile in Termux can reference `<Reference Include="AssetHelper"><HintPath>lib/AssetHelper.dll</HintPath></Reference>`.
