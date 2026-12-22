# IRIS Changelog

All notable updates to IRIS (Silksong Mobile PC Mod Compatibility API).

## [v2.9.9.8] - 2026-12-21
- **Safer in-game IRIS updates:** The updater now requires HTTPS from official GitHub hosts, verifies `plugin.json` and the SHA-256 checksum before replacing `IRIS.dll`, checks that the downloaded version still matches, and re-verifies the saved file before swapping it in.
- **Safer mod downloads and ZIP imports:** Online mod installs and manual ZIP/DLL imports now sanitize folder names, block core folders like `00_IRIS`, enforce zip-bomb size limits, strip incompatible PC native DLLs before hot-loading, and extract to a temporary folder before touching an existing mod.
- **Fixed texture pixel reads for non-half-float textures:** Mods reading texture pixel data as half-floats now only copy raw bytes when the texture is actually `RGBAHalf`, falling back cleanly to color conversion otherwise.
- **Version alignment & cleanup:** Synced version metadata to `v2.9.9.8` across the plugin, project file, cache tag, and README, and removed an unreachable duplicate reflection rewrite rule in the Cecil core.

## [v2.9.9.7] - 2026-12-20
- **Fixed infinite loading screen when leaving Godhome:** Exiting Godhome (for example through the Royal Waterways exit) after loading straight into Godhome from the title screen now cleanly takes you back to your Silksong world instead of hanging forever.
- **Fixed frozen controls after leaving Godhome:** Hornet now regains full movement, attack, dash, and pause controls immediately after returning to the normal Silksong world.
- **Safer fallback for missing Hollow Knight rooms:** Trying to enter an unpacked Hollow Knight room now sends you back to Godhome safely instead of softlocking on a loading screen.

## [v2.9.9.6] - 2026-12-20
- **Fixed infinite loading screen after dying to direct HK bosses from Godhome:** Dying to bosses like Absolute Radiance or Elder Hu when launched from inside Godhome now returns you to your bench properly.
- **Fixed black-box particles on Hollow Knight dream bosses:** Dream boss particle effects now render cleanly with proper transparency on Android.
- **Fixed Pharloom Fishing map pins:** Fishing spots and the map key legend now show up on the in-game map.
- **Docs:** Removed the fixed Nightmare King Grimm intro-eyes bug from Known Issues.

## [v2.9.8.93] - 2026-12-19
- **Removed HK boss damage multiplier:** Hollow Knight / Godhome bosses now deal their original, unscaled damage.
- **Fixed Mentor Vespa broken sprites:** Fixed the glitch where Vespa flashed the entire spritesheet and restored all missing attack and movement frames on Android.

## [v2.9.8.92] - 2026-12-19
- **Fixed Mentor Vespa missing animations on scene load:** Refreshed the sprite cache when entering the arena so Vespa's custom animations and effects actually load.

## [v2.9.8.91] - 2026-12-19
- **Fixed Mentor Vespa crash during boss setup:** Added a fallback for GPU color conversion that was crashing when Vespa built her attacks.

## [v2.9.8.90] - 2026-12-19
- **Fixed Mentor Vespa boss rig hookup:** Made sure Vespa's fight rig links up properly alongside other BossKit mods, with clearer error logs if anything fails.

## [v2.9.8.89] - 2026-12-19
- **Fixed Mentor Vespa texture-reading crash on Android:** Replaced stripped PC texture-read calls with an Android-safe fallback so Vespa's charge attacks don't crash.

## [v2.9.8.88] - 2026-12-19
- **Cache refresh:** Forced cached mods (including Mentor Vespa) to re-process on startup so the parallel-loop fix actually applies.

## [v2.9.8.87] - 2026-12-19
- **Fixed Mentor Vespa spawn crash:** Added an Android fallback for `Parallel.For` / `Parallel.Invoke`, which were missing on mobile and stopped Vespa from spawning.

## [v2.9.8.86] - 2026-12-19
- **Fixed Mentor Vespa missing Android bundles:** Matched Android's split bundle filenames so Vespa's and Silk's animation assets actually get found at preload.

## [v2.9.8.85] - 2026-12-19
- **Improved Mentor Vespa arena loading:** Kept memory-arena bundles loaded and added a fallback to wake up the boss fight instead of playing the vanilla intro cutscene.

## [v2.9.8.84] - 2026-12-19
- **Fixed HK damage hook failing to load on Android:** Simplified the hook signature so Android loads it without throwing a type error.
- **Always show Vespa preload summary in logs** to make debugging easier.

## [v2.9.8.83] - 2026-12-19
- **Added optional HK-to-Silksong damage scaling** (later removed in `v2.9.8.93` to keep original HK damage).

## [v2.9.8.82] - 2026-12-19
- **Improved shader startup logs** so captured Android shaders are always visible when troubleshooting graphics bugs.

## [v2.9.8.81] - 2026-12-19
- **Fixed crash after cutscenes and when creating a new save:** Added stricter type checks before running mod patches so bad objects can't crash the game.
- **Improved Godhome entrance cutscene particles:** Captured more native additive shaders on startup.

## [v2.9.8.80] - 2026-12-19
- **Fixed crash when creating Normal or Godseeker saves:** Stopped error messages from touching unsafe types during save creation.
- **Fixed Install Mods menu getting stuck on 5 fallback mods:** The list now refreshes live once the Thunderstore catalog finishes loading, with a loading indicator and proper retry on timeout.

## [v2.9.8.79] - 2026-12-18
- **Fixed post-cutscene crash in Godhome:** Stopped diagnostic logs from reading unsafe type names that could crash Android.

## [v2.9.8.78] - 2026-12-18
- **Fixed mods not loading & missing Godseeker button:** Replaced stripped mobile runtime calls introduced in `v2.9.8.77` so `HkCore`, `HkBossLoader`, and other mods load properly again.

## [v2.9.8.77] - 2026-12-18
- **Fixed random Android crashes in generic mod code:** Added safer checks before inspecting generic types at runtime.

## [v2.9.8.74] - 2026-12-18
- **Fixed post-cutscene crash in Godhome:** Added safe field read/write wrappers for mods running on Android.

## [v2.9.8.68] - 2026-12-18
- **Fixed broken Godhome cutscene graphics and black dialogue:** Replaced PC shaders in Hollow Knight scenes with Silksong's native Android shaders so clouds and text render properly.

## [v2.9.8.67] - 2026-12-18
- **Added "What's New" feed to the in-game updater:** Shows plain-English update highlights while IRIS downloads an update.
- **Fixed missing Godseeker cutscene dialogue & lag:** Loaded only the active language from `hk_lang.json` to save RAM and fix missing cutscene text.

## [v2.9.8.66] - 2026-12-18
- **Broad pre-DLC Thunderstore mod compatibility pass:** Audited ~400 pre-DLC PC mods and bridged missing Android methods/constructors (fixes for MerchantStacker, RotatingLogs, FilteredLogs, Modlist, Hold to Skip, Cinematic Unity Explorer, Extra Tool Colors, AlternateCrests, and more).
- **Fixed crash on fresh Godseeker saves** when entering Godhome for the first time.

## [v2.9.8.65] - 2026-12-18
- **Locked Thunderstore downloads to pre-DLC mod versions:** Automatically installs the last pre-*Sea of Sorrow* version of mods so pre-DLC mobile builds stay compatible.
- **Safer mod cache & OTA updates:** Added corruption checks for cached mods, SHA-256 verification before applying IRIS updates, and safer ZIP extraction.

## [v2.9.8.64] - 2026-12-18
- **Removed dead Stitchwork support:** Cleaned up old Stitchwork code, routed skin imports straight to `PatchWork/Skins/`, and auto-disabled leftover Stitchwork files.

## [v2.9.8.63] - 2026-12-18
- **Added real Harmony unpatching:** Mods can now cleanly remove their hooks at runtime.
- **Safer OTA rollback:** Keeps a verified backup of `IRIS.dll` before replacing it.
- **Always-on Low-RAM protection** for Hollow Knight scenes on Android.

## [v2.9.8.62] - 2026-12-16
- **Enabled Low-RAM HK1 mode by default** to prevent out-of-memory crashes on mobile devices.
- **Updated README** with AI disclosure, mod author notes, and known issues.

## [v2.9.8.61] - 2026-12-16
- **Added Low-RAM memory guard for Hollow Knight scenes:** Unloads old HK room bundles and caps oversized arena/boss textures before loading the next fight.

## [v2.9.8.60] - 2026-12-16
- **Added Dark Mode by default** across the in-game Mod Console and preloader, with a live Dark/Light toggle and improved text contrast.

## [v2.9.8.59] - 2026-12-06
- **Added initial Mentor Vespa preload support** during the loading screen.
- **Switched build files to portable relative paths.**

## [v2.9.8.58] - 2026-11-25
- **Added native Android file picker** for importing mods, importing saves, and backing up saves.
- **Exposed IRIS settings inside the Mod Configs tab** and improved Pale Automaton parry freeze sync.

## [v2.9.8.32] - 2026-11-23
- **Full Android support for Third Acolyte:** Preloads assets cleanly, removes mid-fight lag spikes, and fixes stuck white-circle particles (also fixes Bonemaster particles).
- **Godhome & Pantheon stability:** Added a Pantheon boss skip button, automatic unloading of finished HK boss rooms to save RAM, and fixes for Pantheon end-screen softlocks, white-screen entrance locks, and Grimm Phase 1 stalls.

## [v2.9.8.23] - 2026-11-22
- **Lost and Chained stability:** Fixed infinite attack loops, hand-patch crashes, audio loading from APK bundles, and arena dust/rubble clutter.
- **Pale Automaton fixes:** Added parry freeze frames and fixed Song Knight activation/wake-up softlocks.
- **Godhome improvements:** Fixed inventory/crest crashes in Godhome, enabled saving at Godhome benches, and updated the Godhome floating button icon.
- **Mod credits & catalog cleanup:** Auto-generates `credits.txt` for installed mods and hides incompatible mods (Architect, SSMP, Stitchwork) from the online browser.
- **Reduced idle stutter** by turning off verbose logging by default.

## [v2.9.7.1] - 2026-11-20
- **Godhome & Hollow Knight 1 boss battles:** Added 44 HK bosses and all 5 Pantheons with an in-game Hunter's Journal UI, difficulty & binding toggles, direct fight launching, and automatic bench return.
- **Combat & mobile optimizations:** Added Hornet pogo bounce/recoil against HK bosses, automatic texture downscaling to prevent OOM crashes, faster hook binding, and Android compatibility fixes for `HkCore` / `HkBossLoader`.

## [v2.8.0] - 2026-11-16
- **Clean mod disabling/uninstalling:** Turning off a mod in-game now properly unhooks its patches and destroys its components so effects don't linger.
- **Broad mod fixes:** Fixed enemy death hooks (`DoubleEnemiesMod`), Harmony reflection helpers (`RebalancedCrests`), debug God Mode leaks (`AwakenedGrandMotherSilk`), Song Knight HP clamping (`PrimedSentinel`), and MonoMod hooks (`HeartlessBellhome`).

## [v2.7.9] - 2026-11-16
- **Fixed startup crash** caused by stripped `Parallel.Invoke` calls on Android.

## [v2.7.6] - 2026-11-16
- **Added virtual key-name mapping** so PC mod keybinds map cleanly to Unity `KeyCode` on mobile.

## [v2.7.2] - 2026-11-15
- **Early Android compatibility & build fixes:** Improved scene extraction cleanup (`Pharloom's Glory`), WeaverCrest/CrossStitchMadness stability, native mobile plugin discovery, and safer in-game menu focus handling.

## [v2.7.1] - 2026-11-15
- Initial diagnostic release for PC mod compatibility testing on Android.
