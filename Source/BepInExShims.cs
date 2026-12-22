// ============================================================================
// BepInExShims.cs — IRIS (SilksongMobileAPI) Desktop & Modding API Shim Layer
// ============================================================================
// Provides runtime-resolvable namespaces, attributes, helpers, polyfills, and
// Android/IL2CPP+HybridCLR bridges inside IRIS.dll so Cecil-redirected PC mods
// for Hollow Knight: Silksong load and execute on Android ARM64 (Unity 6).
//
// Major shimmed subsystems in this file:
//   - SilksongMobileAPI       : GradientColorKey & Cecil Harmony patch metadata helpers
//   - BepInEx.*               : Plugin metadata attributes, MobileVirtualInput, UnityInput,
//                               ThreadingHelper, KeyboardShortcut, Chainloader, TypeLoader
//   - HarmonyLib.*            : IL stubs (OpCodes/Label/ILGenerator), attributes, Transpilers,
//                               CodeMatcher, PatchProcessor, Traverse, HarmonyFileLog
//   - Silksong.ModMenu.*      : Screens, UI elements, models, ConfigEntryFactory, Registry
//   - MonoMod.RuntimeDetour/Cil/Utils : Hook/ILHook bridges, ILCursor/Pattern stubs, Extensions
//   - PrepatcherPlugin        : PlayerDataVariableEvents & PlayerDataAccess bridges
//   - Silksong.UnityHelper.*  : UnityExtensions, SpriteUtil, Tk2dUtil, WavUtil
//   - MonoDetour.*            : MonoDetourHook/Manager bridged to RuntimeHybridCLRAdapterBuilder
//   - Silksong.FsmUtil.*      : PlayMakerFSM mutation/actions bridged to PlayMakerHybridCLRBridge
//   - Modding.*               : Newtonsoft.Json AOT defaults, Vector2/3 converters,
//                               AndroidCrashReporter, ReflectionHelper, HybridCLRRuntimeTuner,
//                               PlayMakerPrefabPreprocessor
//   - Third-party & .NET polyfills : Steamworks, AssetHelperLib, CustomFont, NAudio,
//                               DanielSteginkUtils, BepInExUtils, CanvasUtil, WishUtil,
//                               DebugMod.Hitbox, InControl, SkongGamemodes, SuperJumpRaycast,
//                               Index/Range, MathF, HashCode, CollectionExtensions, IO/Enumeration
// ============================================================================
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

// ============================================================================
// SilksongMobileAPI: Core IRIS shim helpers & Cecil Harmony metadata attribute
// ============================================================================
namespace SilksongMobileAPI
{
    /// <summary>Static helper container for Cecil-redirected Unity value-type construction shims.</summary>
    public static class BepInExShims
    {
        /// <summary>Constructs a <see cref="UnityEngine.GradientColorKey"/> with explicit color and normalized keyframe time.</summary>
        public static UnityEngine.GradientColorKey CreateGradientColorKey(UnityEngine.Color col, float time)
        {
            UnityEngine.GradientColorKey key = default;
            key.color = col;
            key.time = time;
            return key;
        }

        /// <summary>Sequential fallback for IL2CPP-stripped <see cref="System.Threading.Tasks.Parallel.For(int, int, Action{int})"/> when the return value is discarded.</summary>
        public static void ParallelForVoid(int fromInclusive, int toExclusive, Action<int> body)
        {
            if (body == null) return;
            for (int i = fromInclusive; i < toExclusive; i++)
                body(i);
        }

        /// <summary>Sequential fallback for IL2CPP-stripped <see cref="System.Threading.Tasks.Parallel.Invoke(Action[])"/>.</summary>
        public static void ParallelInvoke(Action[] actions)
        {
            if (actions == null) return;
            for (int i = 0; i < actions.Length; i++)
                actions[i]?.Invoke();
        }

        private static byte[] _linearByteToSrgb;

        private static byte[] GetLinearByteToSrgbLut()
        {
            if (_linearByteToSrgb != null) return _linearByteToSrgb;
            var lut = new byte[256];
            for (int i = 0; i < 256; i++)
            {
                float lin = i / 255f;
                float srgb = (lin <= 0.0031308f) ? (lin * 12.92f) : (1.055f * UnityEngine.Mathf.Pow(lin, 5f / 12f) - 0.055f);
                lut[i] = (byte)UnityEngine.Mathf.RoundToInt(UnityEngine.Mathf.Clamp01(srgb) * 255f);
            }
            _linearByteToSrgb = lut;
            return lut;
        }

        /// <summary>
        /// Android IL2CPP-safe replacement for <c>BossKit.Core.GpuCopy.ReadNow(RenderTexture, bool)</c>:
        /// avoids stripped <c>Texture2D.GetPixelData&lt;ushort&gt;()</c> and <c>RGBAHalf</c> readback issues
        /// by reading directly into <see cref="UnityEngine.TextureFormat.RGBA32"/> and optionally sRGB-encoding RGB.
        /// Always releases <paramref name="rt"/> via <see cref="UnityEngine.RenderTexture.ReleaseTemporary"/>.
        /// </summary>
        public static UnityEngine.Color32[] GpuCopyReadNow(UnityEngine.RenderTexture rt, bool encode)
        {
            if (rt == null) return Array.Empty<UnityEngine.Color32>();
            UnityEngine.RenderTexture prev = UnityEngine.RenderTexture.active;
            UnityEngine.Texture2D tex = null;
            try
            {
                int w = rt.width;
                int h = rt.height;
                if (w <= 0 || h <= 0) return Array.Empty<UnityEngine.Color32>();
                UnityEngine.RenderTexture.active = rt;
                tex = new UnityEngine.Texture2D(w, h, UnityEngine.TextureFormat.RGBA32, false, true);
                tex.ReadPixels(new UnityEngine.Rect(0f, 0f, (float)w, (float)h), 0, 0, false);
                var pixels = tex.GetPixels32();
                if (pixels == null) return Array.Empty<UnityEngine.Color32>();
                if (encode)
                {
                    var lut = GetLinearByteToSrgbLut();
                    for (int i = 0; i < pixels.Length; i++)
                    {
                        var c = pixels[i];
                        pixels[i] = new UnityEngine.Color32(lut[c.r], lut[c.g], lut[c.b], c.a);
                    }
                }
                return pixels;
            }
            finally
            {
                UnityEngine.RenderTexture.active = prev;
                UnityEngine.RenderTexture.ReleaseTemporary(rt);
                if (tex != null) UnityEngine.Object.Destroy(tex);
            }
        }

        private static byte[] _halfToRawByte;
        private static byte[] _halfToSrgbByte;

        private static float HalfToFloat(ushort h)
        {
            int sign = (h >> 15) & 1;
            int exp = (h >> 10) & 0x1F;
            int frac = h & 0x3FF;
            float val = exp switch
            {
                31 => (frac == 0) ? float.PositiveInfinity : float.NaN,
                0 => (float)frac / 16777216f,
                _ => (1f + (float)frac / 1024f) * UnityEngine.Mathf.Pow(2f, (float)(exp - 15)),
            };
            return (sign == 1) ? (0f - val) : val;
        }

        private static readonly object _halfLutLock = new object();

        private static void EnsureHalfLuts()
        {
            if (System.Threading.Volatile.Read(ref _halfToSrgbByte) != null) return;
            lock (_halfLutLock)
            {
                if (_halfToSrgbByte != null) return;
                var raw = new byte[65536];
                var srgb = new byte[65536];
                for (int i = 0; i < 65536; i++)
                {
                    float f = HalfToFloat((ushort)i);
                    float lin = float.IsNaN(f) ? 0f : UnityEngine.Mathf.Clamp01(f);
                    raw[i] = (byte)UnityEngine.Mathf.RoundToInt(lin * 255f);
                    float enc = (lin <= 0.0031308f) ? (lin * 12.92f) : (1.055f * UnityEngine.Mathf.Pow(lin, 5f / 12f) - 0.055f);
                    srgb[i] = (byte)UnityEngine.Mathf.RoundToInt(UnityEngine.Mathf.Clamp01(enc) * 255f);
                }
                _halfToRawByte = raw;
                System.Threading.Volatile.Write(ref _halfToSrgbByte, srgb);
            }
        }

        /// <summary>
        /// Lazy-initialized replacement for <c>BossKit.Core.GpuCopy.ToBytes(ushort[], bool)</c>
        /// (whose static constructor is stripped by Cecil for startup speed, leaving its LUTs null).
        /// </summary>
        public static UnityEngine.Color32[] GpuCopyToBytes(ushort[] halves, bool encode)
        {
            if (halves == null || halves.Length < 4) return Array.Empty<UnityEngine.Color32>();
            EnsureHalfLuts();
            byte[] rgbLut = encode ? _halfToSrgbByte : _halfToRawByte;
            byte[] rawLut = _halfToRawByte;
            int pixelCount = halves.Length / 4;
            var result = new UnityEngine.Color32[pixelCount];
            for (int i = 0, j = 0; i < pixelCount; i++, j += 4)
            {
                result[i] = new UnityEngine.Color32(
                    rgbLut[halves[j]],
                    rgbLut[halves[j + 1]],
                    rgbLut[halves[j + 2]],
                    rawLut[halves[j + 3]]);
            }
            return result;
        }

        /// <summary>
        /// Android IL2CPP-safe replacement for <c>Texture2D.GetPixelData&lt;ushort&gt;(int).ToArray()</c>,
        /// using non-generic <see cref="UnityEngine.Texture2D.GetRawTextureData()"/> with a <see cref="UnityEngine.Texture2D.GetPixels()"/> half-float fallback.
        /// </summary>
        public static ushort[] GetTexturePixelDataUShortArray(UnityEngine.Texture2D tex, int mipLevel)
        {
            if (tex == null) return Array.Empty<ushort>();
            try
            {
                if (mipLevel == 0 && tex.format == UnityEngine.TextureFormat.RGBAHalf)
                {
                    byte[] raw = tex.GetRawTextureData();
                    if (raw != null && raw.Length >= 2)
                    {
                        int count = raw.Length / 2;
                        var result = new ushort[count];
                        Buffer.BlockCopy(raw, 0, result, 0, count * 2);
                        return result;
                    }
                }
            }
            catch { }
            try
            {
                var cols = tex.GetPixels(mipLevel);
                if (cols != null && cols.Length > 0)
                {
                    var result = new ushort[cols.Length * 4];
                    for (int i = 0, j = 0; i < cols.Length; i++, j += 4)
                    {
                        var c = cols[i];
                        result[j] = UnityEngine.Mathf.FloatToHalf(c.r);
                        result[j + 1] = UnityEngine.Mathf.FloatToHalf(c.g);
                        result[j + 2] = UnityEngine.Mathf.FloatToHalf(c.b);
                        result[j + 3] = UnityEngine.Mathf.FloatToHalf(c.a);
                    }
                    return result;
                }
            }
            catch { }
            return Array.Empty<ushort>();
        }
    }

    /// <summary>
    /// Extended <see cref="HarmonyLib.HarmonyPatch"/> attribute storing pre-resolved target type,
    /// method name, <c>MethodType</c> integer, and joined parameter type names for Cecil-rewritten mod patches.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method | AttributeTargets.Struct | AttributeTargets.Delegate, AllowMultiple = true, Inherited = false)]
    public class MobileHarmonyPatchMetaAttribute : HarmonyLib.HarmonyPatch
    {
        public string DeclaringTypeName;
        public string MethodName;
        public int MethodTypeInt;
        public string ArgumentTypeNamesJoined;

        /// <summary>Initializes patch target metadata strings and method-type discriminant.</summary>
        public MobileHarmonyPatchMetaAttribute(string declaringTypeName, string methodName, int methodTypeInt, string argumentTypeNamesJoined)
        {
            DeclaringTypeName = declaringTypeName ?? "";
            MethodName = methodName ?? "";
            MethodTypeInt = methodTypeInt;
            ArgumentTypeNamesJoined = argumentTypeNamesJoined ?? "";
        }
    }
}

// ============================================================================
// BepInEx.Preloader & BepInEx: Plugin metadata attributes, IInputSystem, MobileVirtualInput
// ============================================================================
namespace BepInEx.Preloader.Core.Patching
{
    /// <summary>Source-generated preloader plugin metadata attribute shim.</summary>
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = false)]
    public class PatcherAutoPluginAttribute : Attribute
    {
        public string Id { get; set; }
        /// <summary>Gets or sets the quest identifier name.</summary>
        public string Name { get; set; }
        public string Version { get; set; }
        public PatcherAutoPluginAttribute(string id = "", string name = "", string version = "")
        {
            Id = id; Name = name; Version = version;
        }
    }
}

namespace BepInEx
{
    /// <summary>Dependency severity flags matching <c>BepInEx.BepInDependency.DependencyFlags</c>.</summary>
    [Flags]
    public enum DependencyFlags
    {
        None = 0,
        HardDependency = 1,
        SoftDependency = 2
    }

    /// <summary>Attribute declaring a required or optional BepInEx plugin dependency by GUID and optional minimum version.</summary>
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
    public class BepInDependency : Attribute
    {
        public string DependencyGUID { get; set; }
        public DependencyFlags Flags { get; set; }
        public Version MinimumVersion { get; set; }

        /// <summary>Declares a dependency with explicit hard/soft <paramref name="Flags"/>.</summary>
        public BepInDependency(string DependencyGUID, DependencyFlags Flags = DependencyFlags.HardDependency)
        {
            this.DependencyGUID = DependencyGUID;
            this.Flags = Flags;
        }

        /// <summary>Declares a hard dependency parsing <paramref name="MinimumVersion"/> if valid.</summary>
        public BepInDependency(string DependencyGUID, string MinimumVersion)
        {
            this.DependencyGUID = DependencyGUID;
            this.Flags = DependencyFlags.HardDependency;
            if (!string.IsNullOrEmpty(MinimumVersion) && Version.TryParse(MinimumVersion, out var v))
                this.MinimumVersion = v;
        }
    }

    /// <summary>Attribute restricting a desktop BepInEx plugin to a specific host process executable name.</summary>
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
    public class BepInProcess : Attribute
    {
        public string ProcessName { get; set; }
        public BepInProcess(string ProcessName) { this.ProcessName = ProcessName; }
    }

    /// <summary>Attribute declaring an incompatible BepInEx plugin GUID.</summary>
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
    public class BepInIncompatibility : Attribute
    {
        public string IncompatibilityGUID { get; set; }
        public BepInIncompatibility(string IncompatibilityGUID) { this.IncompatibilityGUID = IncompatibilityGUID; }
    }

    /// <summary>Source-generated BepInEx plugin metadata attribute shim.</summary>
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = false)]
    public class BepInAutoPluginAttribute : Attribute
    {
        public string Id { get; set; }
        /// <summary>Gets or sets the game mode name.</summary>
        public string Name { get; set; }
        public string Version { get; set; }
        public BepInAutoPluginAttribute(string id = "", string name = "", string version = "")
        {
            Id = id; Name = name; Version = version;
        }
    }

    /// <summary>Input abstraction interface mirroring <c>BepInEx.IInputSystem</c>.</summary>
    public interface IInputSystem
    {
        bool GetKey(KeyCode key);
        bool GetKeyDown(KeyCode key);
        bool GetKeyUp(KeyCode key);
        bool GetKey(string name);
        bool GetKeyDown(string name);
        bool GetKeyUp(string name);
        bool GetMouseButton(int button);
        bool GetMouseButtonDown(int button);
        bool GetMouseButtonUp(int button);
        void ResetInputAxes();
        Vector3 mousePosition { get; }
        bool anyKey { get; }
        bool anyKeyDown { get; }
        IEnumerable<KeyCode> SupportedKeyCodes { get; }
    }

    /// <summary>
    /// Central virtual keyboard, touch-to-mouse, hero-action, and Unity InputSystem bridge enabling
    /// PC mods that poll <c>UnityEngine.Input</c>, <c>UnityInput</c>, <c>KeyboardShortcut</c>, or
    /// <c>UnityEngine.InputSystem</c> to respond to on-screen buttons and Mod Console pulses on Android.
    /// </summary>
    public static class MobileVirtualInput
    {
        // Per-frame transition sets and persistent/timed hold state guarded by _sync.
        private static readonly HashSet<KeyCode> _downThisFrame = new HashSet<KeyCode>();
        private static readonly HashSet<KeyCode> _upThisFrame = new HashSet<KeyCode>();
        private static readonly HashSet<KeyCode> _heldKeys = new HashSet<KeyCode>();
        private static readonly HashSet<KeyCode> _manualHeldKeys = new HashSet<KeyCode>();
        private static readonly Dictionary<KeyCode, int> _pulseDownFrames = new Dictionary<KeyCode, int>();
        private static readonly Dictionary<KeyCode, int> _pulseUpFrames = new Dictionary<KeyCode, int>();
        private static readonly Dictionary<KeyCode, float> _pulseHoldUntil = new Dictionary<KeyCode, float>();
        private static readonly List<KeyValuePair<KeyCode, float>> _delayedPulses = new List<KeyValuePair<KeyCode, float>>();
        private static readonly List<KeyCode> _frameScratchKeys = new List<KeyCode>(16);
        private static readonly object _sync = new object();
        private static int _lastFrameUpdated = -1;
        // Reentrancy guard preventing recursive loops when UnityEngine.Input calls redirect into MobileVirtualInput.
        private static bool _inNativeInputQuery;
        /// <summary>Human-readable summary of the most recent virtual key pulse or hold toggle.</summary>
        public static string LastPulsedKeySummary = "";

        /// <summary>Pairs top-row numeric keys (<c>Alpha0..Alpha9</c>) with numpad keys (<c>Keypad0..Keypad9</c>) and vice versa.</summary>
        private static KeyCode GetPairedNumericKey(KeyCode key)
        {
            if (key >= KeyCode.Alpha0 && key <= KeyCode.Alpha9)
                return (KeyCode)((int)KeyCode.Keypad0 + ((int)key - (int)KeyCode.Alpha0));
            if (key >= KeyCode.Keypad0 && key <= KeyCode.Keypad9)
                return (KeyCode)((int)KeyCode.Alpha0 + ((int)key - (int)KeyCode.Keypad0));
            return KeyCode.None;
        }

        /// <summary>
        /// Activates a virtual key pulse (and its numeric pair, if applicable) for 1 down frame plus
        /// <paramref name="holdSeconds"/> hold duration. Caller must hold <see cref="_sync"/>.
        /// </summary>
        private static void ApplySinglePulseLocked(KeyCode key, float now, float holdSeconds)
        {
            if (key == KeyCode.None) return;
            _downThisFrame.Add(key);
            _heldKeys.Add(key);
            // Set to 1 so Input.GetKeyDown(key) is true for EXACTLY ONE full Update()->LateUpdate()->OnGUI() cycle!
            _pulseDownFrames[key] = 1;
            _pulseHoldUntil[key] = now + Mathf.Max(0.08f, holdSeconds);
            _pulseUpFrames.Remove(key);
            _upThisFrame.Remove(key);

            // Mirror pulse onto paired Alpha/Keypad digit so mods checking either key variant respond.
            KeyCode paired = GetPairedNumericKey(key);
            if (paired != KeyCode.None)
            {
                _downThisFrame.Add(paired);
                _heldKeys.Add(paired);
                _pulseDownFrames[paired] = 1;
                _pulseHoldUntil[paired] = now + Mathf.Max(0.08f, holdSeconds);
                _pulseUpFrames.Remove(paired);
                _upThisFrame.Remove(paired);
            }
        }

        /// <summary>Immediately pulses <paramref name="key"/> down for one frame and holds it for <paramref name="holdSeconds"/>.</summary>
        public static void PulseKey(KeyCode key, float holdSeconds = 0.16f)
        {
            if (key == KeyCode.None) return;
            EnsureFrameState();
            // Schedule a SINGLE pulse after the Mod Console closes (at +0.04s) so GetKeyDown fires
            // for exactly 1 frame when the game/mod Update() is active, never toggling twice!
            float now = 0f;
            try { now = Time.realtimeSinceStartup; } catch (System.Exception __apiEx_1) { SilksongMobileAPI.SilksongMobileAPIPlugin.LogApiCatch("BepInExShims", "L156", __apiEx_1); }
            lock (_sync)
            {
                ApplySinglePulseLocked(key, now, holdSeconds);
                LastPulsedKeySummary = $"{key} (pulsed at {DateTime.Now:HH:mm:ss})";
            }
        }

        /// <summary>
        /// Enqueues a single virtual key pulse scheduled after <paramref name="delaySeconds"/> (clamped to 30–80ms)
        /// so menu/console overlays can close before <c>GetKeyDown</c> triggers in gameplay.
        /// </summary>
        public static void PulseKeyWithDelayedRepeat(KeyCode key, float delaySeconds = 0.05f)
        {
            if (key == KeyCode.None) return;
            // Schedule a SINGLE pulse after the Mod Console closes (at +0.04s) so GetKeyDown fires
            // for exactly 1 frame when the game/mod Update() is active, never toggling twice!
            float now = 0f;
            try { now = Time.realtimeSinceStartup; } catch (System.Exception __apiEx_2) { SilksongMobileAPI.SilksongMobileAPIPlugin.LogApiCatch("BepInExShims", "L175", __apiEx_2); }
            lock (_sync)
            {
                _delayedPulses.Add(new KeyValuePair<KeyCode, float>(key, now + Mathf.Clamp(delaySeconds, 0.03f, 0.08f)));
                LastPulsedKeySummary = $"{key} (queued at {DateTime.Now:HH:mm:ss})";
            }
        }

        /// <summary>
        /// Holds all modifier keys of <paramref name="shortcut"/> for 0.35s and pulses <c>shortcut.MainKey</c>
        /// immediately or with a short delay.
        /// </summary>
        public static void PulseShortcut(BepInEx.Configuration.KeyboardShortcut shortcut, bool withDelayedRepeat = false)
        {
            if (shortcut.MainKey == KeyCode.None) return;
            float now = 0f;
            try { now = Time.realtimeSinceStartup; } catch { }
            lock (_sync)
            {
                foreach (var modKey in shortcut.Modifiers)
                {
                    if (modKey != KeyCode.None)
                    {
                        _heldKeys.Add(modKey);
                        _pulseHoldUntil[modKey] = now + 0.35f;
                    }
                }
            }
            if (withDelayedRepeat)
                PulseKeyWithDelayedRepeat(shortcut.MainKey, 0.05f);
            else
                PulseKey(shortcut.MainKey, 0.18f);
            lock (_sync)
            {
                LastPulsedKeySummary = $"{shortcut} (pulsed at {DateTime.Now:HH:mm:ss})";
            }
        }

        /// <summary>Returns whether <paramref name="key"/> is currently latched via <see cref="SetKeyHeld"/>.</summary>
        public static bool IsKeyManuallyHeld(KeyCode key)
        {
            lock (_sync) { return _manualHeldKeys.Contains(key); }
        }

        /// <summary>
        /// Latches or releases a persistent virtual key hold (and its paired numeric key), generating
        /// single-frame <c>GetKeyDown</c> or <c>GetKeyUp</c> edge events on transitions.
        /// </summary>
        public static void SetKeyHeld(KeyCode key, bool held)
        {
            if (key == KeyCode.None) return;
            EnsureFrameState();
            lock (_sync)
            {
                KeyCode paired = GetPairedNumericKey(key);
                if (held)
                {
                    _manualHeldKeys.Add(key);
                    if (_heldKeys.Add(key))
                    {
                        _downThisFrame.Add(key);
            // Set to 1 so Input.GetKeyDown(key) is true for EXACTLY ONE full Update()->LateUpdate()->OnGUI() cycle!
                        _pulseDownFrames[key] = 1;
                    }
                    if (paired != KeyCode.None)
                    {
                        _manualHeldKeys.Add(paired);
                        if (_heldKeys.Add(paired))
                        {
                            _downThisFrame.Add(paired);
                            _pulseDownFrames[paired] = 1;
                        }
                    }
                }
                else
                {
                    _manualHeldKeys.Remove(key);
                    _pulseHoldUntil.Remove(key);
                    if (_heldKeys.Remove(key))
                    {
                        _upThisFrame.Add(key);
                        _pulseUpFrames[key] = 1;
                    }
                    if (paired != KeyCode.None)
                    {
                        _manualHeldKeys.Remove(paired);
                        _pulseHoldUntil.Remove(paired);
                        if (_heldKeys.Remove(paired))
                        {
                            _upThisFrame.Add(paired);
                            _pulseUpFrames[paired] = 1;
                        }
                    }
                }
                LastPulsedKeySummary = $"{key} {(held ? "[HELD]" : "[RELEASED]")} ({DateTime.Now:HH:mm:ss})";
            }
        }

        /// <summary>
        /// Advances per-frame virtual key state once per <see cref="Time.frameCount"/>: clears previous frame edges,
        /// fires mature delayed pulses, expires timed holds, and emits single-frame key-down/key-up transitions.
        /// </summary>
        public static void EnsureFrameState()
        {
            int frame = -1;
            float now = 0f;
            try
            {
                frame = Time.frameCount;
                now = Time.realtimeSinceStartup;
            }
            catch { return; }

            if (frame == _lastFrameUpdated) return;

            lock (_sync)
            {
                _lastFrameUpdated = frame;
                _downThisFrame.Clear();
                _upThisFrame.Clear();

                // Trigger queued delayed pulses whose target timestamp has arrived.
                for (int i = _delayedPulses.Count - 1; i >= 0; i--)
                {
                    var dp = _delayedPulses[i];
                    if (now >= dp.Value)
                    {
                        _delayedPulses.RemoveAt(i);
                        ApplySinglePulseLocked(dp.Key, now, 0.18f);
                    }
                }

                // Step down-frame counters so GetKeyDown remains true for the configured frame count.
                if (_pulseDownFrames.Count > 0)
                {
                    _frameScratchKeys.Clear();
                    foreach (var k in _pulseDownFrames.Keys) _frameScratchKeys.Add(k);
                    for (int i = 0; i < _frameScratchKeys.Count; i++)
                    {
                        var k = _frameScratchKeys[i];
                        int rem = _pulseDownFrames[k];
                        if (rem > 0)
                        {
                            _downThisFrame.Add(k);
                            _heldKeys.Add(k);
                            if (rem - 1 <= 0)
                                _pulseDownFrames.Remove(k);
                            else
                                _pulseDownFrames[k] = rem - 1;
                        }
                        else
                        {
                            _pulseDownFrames.Remove(k);
                        }
                    }
                }

                // Expire timed key holds unless overridden by an active manual hold latch.
                if (_pulseHoldUntil.Count > 0)
                {
                    _frameScratchKeys.Clear();
                    foreach (var k in _pulseHoldUntil.Keys) _frameScratchKeys.Add(k);
                    for (int i = 0; i < _frameScratchKeys.Count; i++)
                    {
                        var k = _frameScratchKeys[i];
                        if (now < _pulseHoldUntil[k])
                        {
                            _heldKeys.Add(k);
                        }
                        else
                        {
                            _pulseHoldUntil.Remove(k);
                            if (!_manualHeldKeys.Contains(k))
                            {
                                _heldKeys.Remove(k);
                                _upThisFrame.Add(k);
                                _pulseUpFrames[k] = 1;
                            }
                        }
                    }
                }

                // Step up-frame counters so GetKeyUp remains true for one full frame cycle.
                if (_pulseUpFrames.Count > 0)
                {
                    _frameScratchKeys.Clear();
                    foreach (var k in _pulseUpFrames.Keys) _frameScratchKeys.Add(k);
                    for (int i = 0; i < _frameScratchKeys.Count; i++)
                    {
                        var k = _frameScratchKeys[i];
                        int rem = _pulseUpFrames[k];
                        if (rem > 0)
                        {
                            _upThisFrame.Add(k);
                            if (rem - 1 <= 0)
                                _pulseUpFrames.Remove(k);
                            else
                                _pulseUpFrames[k] = rem - 1;
                        }
                        else
                        {
                            _pulseUpFrames.Remove(k);
                        }
                    }
                }
            }
        }

        /// <summary>Returns true if <paramref name="key"/> is virtually down or held during the current frame.</summary>
        public static bool HasActiveKey(KeyCode key)
        {
            if (key == KeyCode.None) return false;
            EnsureFrameState();
            lock (_sync)
            {
                return _downThisFrame.Contains(key) || _heldKeys.Contains(key);
            }
        }

        /// <summary>Returns true if <paramref name="key"/> began a virtual press during the current frame.</summary>
        public static bool HasActiveKeyDown(KeyCode key)
        {
            if (key == KeyCode.None) return false;
            EnsureFrameState();
            lock (_sync)
            {
                return _downThisFrame.Contains(key);
            }
        }

        /// <summary>Returns true if <paramref name="key"/> ended a virtual press during the current frame.</summary>
        public static bool HasActiveKeyUp(KeyCode key)
        {
            if (key == KeyCode.None) return false;
            EnsureFrameState();
            lock (_sync)
            {
                return _upThisFrame.Contains(key);
            }
        }

        /// <summary>Parses <paramref name="name"/> and checks <see cref="HasActiveKey"/>.</summary>
        public static bool HasActiveKeyString(string name)
        {
            return TryParseKey(name, out var kc) && HasActiveKey(kc);
        }

        /// <summary>Parses <paramref name="name"/> and checks <see cref="HasActiveKeyDown"/>.</summary>
        public static bool HasActiveKeyDownString(string name)
        {
            return TryParseKey(name, out var kc) && HasActiveKeyDown(kc);
        }

        /// <summary>Parses <paramref name="name"/> and checks <see cref="HasActiveKeyUp"/>.</summary>
        public static bool HasActiveKeyUpString(string name)
        {
            return TryParseKey(name, out var kc) && HasActiveKeyUp(kc);
        }

        /// <summary>Returns true if any virtual key is down or held this frame.</summary>
        public static bool HasAnyKey()
        {
            EnsureFrameState();
            lock (_sync)
            {
                return _downThisFrame.Count > 0 || _heldKeys.Count > 0;
            }
        }

        /// <summary>Returns true if any virtual key transitioned to down this frame.</summary>
        public static bool HasAnyKeyDown()
        {
            EnsureFrameState();
            lock (_sync)
            {
                return _downThisFrame.Count > 0;
            }
        }

        // --- InControl.Key enum -> Unity KeyCode mapping ---
        private static readonly Dictionary<int, KeyCode> _inControlKeyMap = new Dictionary<int, KeyCode>();
        private static Type _inControlKeyType;
        private static bool _inControlKeyTypeLookedUp;

        /// <summary>
        /// Reflectively translates an <c>InControl.Key</c> integer enum value into a Unity <see cref="KeyCode"/>,
        /// caching results in <see cref="_inControlKeyMap"/> without a compile-time dependency on <c>InControl.dll</c>.
        /// </summary>
        public static KeyCode InControlKeyToUnityKeyCode(int inControlKey)
        {
            if (inControlKey <= 0) return KeyCode.None;
            lock (_inControlKeyMap)
            {
                if (_inControlKeyMap.TryGetValue(inControlKey, out var cached))
                    return cached;
            }
            KeyCode mapped = KeyCode.None;
            try
            {
                if (!_inControlKeyTypeLookedUp)
                {
                    _inControlKeyTypeLookedUp = true;
                    foreach (var asm in SilksongMobileAPI.HarmonyBridge.GetCachedLoadedAssemblies())
                    {
                        if (asm == null) continue;
                        var t = asm.GetType("InControl.Key", false);
                        if (t != null) { _inControlKeyType = t; break; }
                    }
                }
                if (_inControlKeyType != null)
                {
                    string name = Enum.GetName(_inControlKeyType, inControlKey);
                    if (!string.IsNullOrEmpty(name))
                    {
                        // Normalize InControl enum names that differ from UnityEngine.KeyCode names.
                        if (name.StartsWith("Key", StringComparison.Ordinal) && name.Length == 4 && char.IsDigit(name[3]))
                            name = "Alpha" + name[3];
                        else if (name == "Control") name = "LeftControl";
                        else if (name == "Shift") name = "LeftShift";
                        else if (name == "Alt") name = "LeftAlt";
                        else if (name == "Command") name = "LeftCommand";
                        if (!Enum.TryParse<KeyCode>(name, true, out mapped))
                            mapped = KeyCode.None;
                    }
                }
            }
            catch (System.Exception __apiEx_3) { SilksongMobileAPI.SilksongMobileAPIPlugin.LogApiCatch("BepInExShims", "L440", __apiEx_3); }
            lock (_inControlKeyMap)
            {
                _inControlKeyMap[inControlKey] = mapped;
            }
            return mapped;
        }

        /// <summary>Returns true if the Unity <see cref="KeyCode"/> corresponding to <paramref name="inControlKey"/> is virtually held or down.</summary>
        public static bool HasActiveInControlKey(int inControlKey)
        {
            KeyCode kc = InControlKeyToUnityKeyCode(inControlKey);
            return kc != KeyCode.None && HasActiveKey(kc);
        }

        // ---- Hero input via reflection ----
        // InControl.dll is not in the build lib folder, so this code must not name any InControl
        // type (or a HeroActions-typed local) at compile time. Members are bound once by name.
        private static bool _heroInputBound;
        private static bool _heroInputBindFailed;
        private static FieldInfo _fiInputActions, _fiUp, _fiDown, _fiLeft, _fiRight, _fiMove, _fiDream;
        private static PropertyInfo _piIsPressed, _piWasPressed, _piWasReleased, _piVector;
        private static int _heroCacheFrame = -1;
        private static readonly Dictionary<int, bool> _heroCache = new Dictionary<int, bool>(32);

        /// <summary>
        /// Reflectively resolves <see cref="InputHandler"/> <c>inputActions</c> fields and InControl action
        /// property metadata once, setting <see cref="_heroInputBindFailed"/> on failure.
        /// </summary>
        private static void BindHeroInput()
        {
            _heroInputBound = true;
            try
            {
                const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                _fiInputActions = typeof(InputHandler).GetField("inputActions", F);
                if (_fiInputActions == null) { _heroInputBindFailed = true; return; }
                Type haType = _fiInputActions.FieldType;
                _fiUp = haType.GetField("Up", F);
                _fiDown = haType.GetField("Down", F);
                _fiLeft = haType.GetField("Left", F);
                _fiRight = haType.GetField("Right", F);
                _fiMove = haType.GetField("MoveVector", F);
                _fiDream = haType.GetField("DreamNail", F);
                if (_fiUp == null || _fiDown == null || _fiLeft == null || _fiRight == null || _fiMove == null || _fiDream == null)
                { _heroInputBindFailed = true; return; }
                Type actType = _fiUp.FieldType;
                _piIsPressed = actType.GetProperty("IsPressed", F);
                _piWasPressed = actType.GetProperty("WasPressed", F);
                _piWasReleased = actType.GetProperty("WasReleased", F);
                _piVector = _fiMove.FieldType.GetProperty("Vector", F);
                if (_piIsPressed == null || _piWasPressed == null || _piWasReleased == null || _piVector == null)
                    _heroInputBindFailed = true;
            }
            catch (Exception e)
            {
                _heroInputBindFailed = true;
                UnityEngine.Debug.LogWarning("[SilksongMobileAPI] Hero input reflection bind failed: " + e.Message);
            }
            if (_heroInputBindFailed)
                UnityEngine.Debug.LogWarning("[SilksongMobileAPI] Hero input mapping disabled (member lookup failed).");
        }

        /// <summary>Reflection fallback reading a boolean property on an InControl action object.</summary>
        private static bool ReadBool(PropertyInfo p, object target)
        {
            object v = p.GetValue(target, null);
            return v is bool && (bool)v;
        }

        /// <summary>Reflection fallback reading X or Y component from <c>HeroActions.MoveVector.Vector</c>.</summary>
        private static float ReadMoveAxis(object heroActions, bool yAxis)
        {
            object mv = _fiMove.GetValue(heroActions);
            if (mv == null) return 0f;
            object v = _piVector.GetValue(mv, null);
            if (v is Vector2)
            {
                Vector2 vec = (Vector2)v;
                return yAxis ? vec.y : vec.x;
            }
            return 0f;
        }

        // mode: 0 = GetKey (IsPressed), 1 = GetKeyDown (WasPressed), 2 = GetKeyUp (WasReleased)
        // Result is cached per (key, mode) for the current frame so repeated polls cost nothing.
        // Uses bound Func<bool> / Func<Vector2> delegates created once per InputHandler instance (zero reflection per frame, zero InControl.dll compile dependency).
        private static InputHandler _cachedHeroIh;
        private static object _cachedHeroIa, _cachedUpAct, _cachedDownAct, _cachedLeftAct, _cachedRightAct, _cachedMoveVecObj;
        private static Func<Vector2> _cachedMoveVecGetter;
        private static Func<bool> _upIsPressed, _upWasPressed, _upWasReleased;
        private static Func<bool> _downIsPressed, _downWasPressed, _downWasReleased;
        private static Func<bool> _leftIsPressed, _leftWasPressed, _leftWasReleased;
        private static Func<bool> _rightIsPressed, _rightWasPressed, _rightWasReleased;

        /// <summary>Creates a closed <see cref="Func{Boolean}"/> delegate bound to <paramref name="target"/> for a property getter.</summary>
        private static Func<bool> BindBoolGetterDelegate(PropertyInfo pi, object target)
        {
            if (pi == null || target == null) return null;
            try
            {
                var gm = pi.GetGetMethod(true);
                if (gm != null)
                    return Delegate.CreateDelegate(typeof(Func<bool>), target, gm, false) as Func<bool>;
            }
            catch { }
            return null;
        }

        /// <summary>
        /// Checks whether directional movement keys (WASD / Arrow keys) are triggered by the hero's mobile
        /// virtual stick or directional <c>HeroActions</c>, caching results per <c>(key, mode)</c> within each frame.
        /// </summary>
        private static bool CheckHeroInputActionKey(KeyCode key, int mode)
        {
            // Fast 1-cycle early exit for all non-movement keys (avoids Time.frameCount & reflection on F1..F12, Space, E, R, etc.)
            if (key != KeyCode.UpArrow && key != KeyCode.DownArrow && key != KeyCode.LeftArrow && key != KeyCode.RightArrow &&
                key != KeyCode.W && key != KeyCode.S && key != KeyCode.A && key != KeyCode.D)
            {
                return false;
            }
            try
            {
                if (_heroInputBindFailed) return false;
                int frame = UnityEngine.Time.frameCount;
                if (frame != _heroCacheFrame)
                {
                    _heroCache.Clear();
                    _heroCacheFrame = frame;
                }
                int cacheKey = ((int)key << 2) | mode;
                if (_heroCache.TryGetValue(cacheKey, out bool cached)) return cached;
                bool result = EvalHeroInputActionKey(key, mode);
                _heroCache[cacheKey] = result;
                return result;
            }
            catch { return false; }
        }

        /// <summary>
        /// Evaluates directional hero input for <paramref name="key"/> and <paramref name="mode"/>, lazily binding
        /// delegates whenever the active <see cref="InputHandler"/> instance changes.
        /// </summary>
        private static bool EvalHeroInputActionKey(KeyCode key, int mode)
        {
            var ih = ManagerSingleton<InputHandler>.Instance;
            if (ih == null) return false;
            if (!_heroInputBound)
            {
                BindHeroInput();
                if (_heroInputBindFailed) return false;
            }
            // Re-bind action delegates when InputHandler changes (e.g. scene/manager reload).
            if (!ReferenceEquals(ih, _cachedHeroIh) || _cachedHeroIa == null)
            {
                _cachedHeroIh = ih;
                _cachedHeroIa = _fiInputActions.GetValue(ih);
                if (_cachedHeroIa != null)
                {
                    _cachedUpAct = _fiUp.GetValue(_cachedHeroIa);
                    _cachedDownAct = _fiDown.GetValue(_cachedHeroIa);
                    _cachedLeftAct = _fiLeft.GetValue(_cachedHeroIa);
                    _cachedRightAct = _fiRight.GetValue(_cachedHeroIa);
                    _cachedMoveVecObj = _fiMove.GetValue(_cachedHeroIa);

                    _upIsPressed = BindBoolGetterDelegate(_piIsPressed, _cachedUpAct);
                    _upWasPressed = BindBoolGetterDelegate(_piWasPressed, _cachedUpAct);
                    _upWasReleased = BindBoolGetterDelegate(_piWasReleased, _cachedUpAct);

                    _downIsPressed = BindBoolGetterDelegate(_piIsPressed, _cachedDownAct);
                    _downWasPressed = BindBoolGetterDelegate(_piWasPressed, _cachedDownAct);
                    _downWasReleased = BindBoolGetterDelegate(_piWasReleased, _cachedDownAct);

                    _leftIsPressed = BindBoolGetterDelegate(_piIsPressed, _cachedLeftAct);
                    _leftWasPressed = BindBoolGetterDelegate(_piWasPressed, _cachedLeftAct);
                    _leftWasReleased = BindBoolGetterDelegate(_piWasReleased, _cachedLeftAct);

                    _rightIsPressed = BindBoolGetterDelegate(_piIsPressed, _cachedRightAct);
                    _rightWasPressed = BindBoolGetterDelegate(_piWasPressed, _cachedRightAct);
                    _rightWasReleased = BindBoolGetterDelegate(_piWasReleased, _cachedRightAct);

                    _cachedMoveVecGetter = null;
                    if (_cachedMoveVecObj != null && _piVector != null)
                    {
                        try
                        {
                            var vgm = _piVector.GetGetMethod(true);
                            if (vgm != null)
                                _cachedMoveVecGetter = Delegate.CreateDelegate(typeof(Func<Vector2>), _cachedMoveVecObj, vgm, false) as Func<Vector2>;
                        }
                        catch { }
                    }
                }
            }
            if (_cachedHeroIa == null) return false;

            // Map virtual joystick tilt (> 0.35 deadzone) to held directional keys when mode == 0.
            Vector2 mv = _cachedMoveVecGetter != null ? _cachedMoveVecGetter() : Vector2.zero;
            if (key == KeyCode.UpArrow || key == KeyCode.W)
            {
                if (mode == 0 && mv.y > 0.35f) return true;
                if (mode == 0 && _upIsPressed != null) return _upIsPressed();
                if (mode == 1 && _upWasPressed != null) return _upWasPressed();
                if (mode == 2 && _upWasReleased != null) return _upWasReleased();
                return ReadBool(mode == 0 ? _piIsPressed : (mode == 1 ? _piWasPressed : _piWasReleased), _cachedUpAct);
            }
            if (key == KeyCode.DownArrow || key == KeyCode.S)
            {
                if (mode == 0 && mv.y < -0.35f) return true;
                if (mode == 0 && _downIsPressed != null) return _downIsPressed();
                if (mode == 1 && _downWasPressed != null) return _downWasPressed();
                if (mode == 2 && _downWasReleased != null) return _downWasReleased();
                return ReadBool(mode == 0 ? _piIsPressed : (mode == 1 ? _piWasPressed : _piWasReleased), _cachedDownAct);
            }
            if (key == KeyCode.LeftArrow || key == KeyCode.A)
            {
                if (mode == 0 && mv.x < -0.35f) return true;
                if (mode == 0 && _leftIsPressed != null) return _leftIsPressed();
                if (mode == 1 && _leftWasPressed != null) return _leftWasPressed();
                if (mode == 2 && _leftWasReleased != null) return _leftWasReleased();
                return ReadBool(mode == 0 ? _piIsPressed : (mode == 1 ? _piWasPressed : _piWasReleased), _cachedLeftAct);
            }
            if (key == KeyCode.RightArrow || key == KeyCode.D)
            {
                if (mode == 0 && mv.x > 0.35f) return true;
                if (mode == 0 && _rightIsPressed != null) return _rightIsPressed();
                if (mode == 1 && _rightWasPressed != null) return _rightWasPressed();
                if (mode == 2 && _rightWasReleased != null) return _rightWasReleased();
                return ReadBool(mode == 0 ? _piIsPressed : (mode == 1 ? _piWasPressed : _piWasReleased), _cachedRightAct);
            }
            return false;
        }

        // ======================================================================
        // Unity.InputSystem (ButtonControl / KeyControl / InputAction) Virtual Touch Bridge
        // ======================================================================
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, StrongBoxKeyCode> _buttonControlKeyCache =
            new System.Runtime.CompilerServices.ConditionalWeakTable<object, StrongBoxKeyCode>();
        private sealed class StrongBoxKeyCode { public KeyCode Key; public Func<bool> OrigIsPressed; public Func<bool> OrigWasPressed; public Func<bool> OrigWasReleased; }

        /// <summary>
        /// Reflectively extracts and caches the parsed <see cref="KeyCode"/> and original state-getter delegates
        /// for a Unity InputSystem <c>ButtonControl</c>/<c>KeyControl</c> object.
        /// </summary>
        private static StrongBoxKeyCode ResolveButtonControlMeta(object ctrl)
        {
            if (ctrl == null) return null;
            if (_buttonControlKeyCache.TryGetValue(ctrl, out var meta)) return meta;
            meta = new StrongBoxKeyCode { Key = KeyCode.None };
            try
            {
                var t = ctrl.GetType();
                const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                var piName = t.GetProperty("name", F);
                string ctrlName = piName?.GetValue(ctrl, null) as string;
                if (!string.IsNullOrEmpty(ctrlName) && TryParseKey(ctrlName, out var parsedCtrlKey))
                {
                    meta.Key = parsedCtrlKey;
                }
                var piIs = t.GetProperty("isPressed", F);
                var piWasP = t.GetProperty("wasPressedThisFrame", F);
                var piWasR = t.GetProperty("wasReleasedThisFrame", F);
                meta.OrigIsPressed = BindBoolGetterDelegate(piIs, ctrl);
                meta.OrigWasPressed = BindBoolGetterDelegate(piWasP, ctrl);
                meta.OrigWasReleased = BindBoolGetterDelegate(piWasR, ctrl);
            }
            catch { }
            _buttonControlKeyCache.Add(ctrl, meta);
            return meta;
        }

        /// <summary>InputSystem <c>ButtonControl.isPressed</c> bridge prioritizing virtual mobile key presses.</summary>
        public static bool ButtonControl_get_isPressed(object ctrl)
        {
            var meta = ResolveButtonControlMeta(ctrl);
            if (meta != null && meta.Key != KeyCode.None && GetKey(meta.Key))
                return true;
            if (meta?.OrigIsPressed != null)
            {
                try { return meta.OrigIsPressed(); } catch { }
            }
            return false;
        }

        /// <summary>InputSystem <c>ButtonControl.wasPressedThisFrame</c> bridge prioritizing virtual mobile key-down pulses.</summary>
        public static bool ButtonControl_get_wasPressedThisFrame(object ctrl)
        {
            var meta = ResolveButtonControlMeta(ctrl);
            if (meta != null && meta.Key != KeyCode.None && GetKeyDown(meta.Key))
                return true;
            if (meta?.OrigWasPressed != null)
            {
                try { return meta.OrigWasPressed(); } catch { }
            }
            return false;
        }

        /// <summary>InputSystem <c>ButtonControl.wasReleasedThisFrame</c> bridge prioritizing virtual mobile key-up pulses.</summary>
        public static bool ButtonControl_get_wasReleasedThisFrame(object ctrl)
        {
            var meta = ResolveButtonControlMeta(ctrl);
            if (meta != null && meta.Key != KeyCode.None && GetKeyUp(meta.Key))
                return true;
            if (meta?.OrigWasReleased != null)
            {
                try { return meta.OrigWasReleased(); } catch { }
            }
            return false;
        }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, StrongBoxInputActionMeta> _inputActionMetaCache =
            new System.Runtime.CompilerServices.ConditionalWeakTable<object, StrongBoxInputActionMeta>();
        private sealed class StrongBoxInputActionMeta
        {
            public List<KeyCode> BoundKeys = new List<KeyCode>();
            public Func<bool> OrigIsPressed;
            public Func<bool> OrigWasPressed;
            public Func<bool> OrigWasReleased;
        }

        /// <summary>
        /// Reflectively binds original polling methods and parses keyboard binding paths (<c>&lt;Keyboard&gt;/...</c>)
        /// for a Unity InputSystem <c>InputAction</c>, caching metadata per action instance.
        /// </summary>
        private static StrongBoxInputActionMeta ResolveInputActionMeta(object action)
        {
            if (action == null) return null;
            if (_inputActionMetaCache.TryGetValue(action, out var meta)) return meta;
            meta = new StrongBoxInputActionMeta();
            try
            {
                var t = action.GetType();
                const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                var miIs = t.GetMethod("IsPressed", F, null, Type.EmptyTypes, null);
                var miWasP = t.GetMethod("WasPressedThisFrame", F, null, Type.EmptyTypes, null);
                var miWasR = t.GetMethod("WasReleasedThisFrame", F, null, Type.EmptyTypes, null);
                if (miIs != null) meta.OrigIsPressed = Delegate.CreateDelegate(typeof(Func<bool>), action, miIs, false) as Func<bool>;
                if (miWasP != null) meta.OrigWasPressed = Delegate.CreateDelegate(typeof(Func<bool>), action, miWasP, false) as Func<bool>;
                if (miWasR != null) meta.OrigWasReleased = Delegate.CreateDelegate(typeof(Func<bool>), action, miWasR, false) as Func<bool>;

                // Extract any "<Keyboard>/..." bindings automatically
                var piBindings = t.GetProperty("bindings", F);
                if (piBindings != null && piBindings.GetValue(action, null) is IEnumerable bindingsEnum)
                {
                    foreach (var b in bindingsEnum)
                    {
                        if (b == null) continue;
                        var bt = b.GetType();
                        string path = (bt.GetProperty("effectivePath", F) ?? bt.GetProperty("path", F))?.GetValue(b, null) as string;
                        if (!string.IsNullOrEmpty(path))
                        {
                            int slash = path.LastIndexOf('/');
                            string keyPart = slash >= 0 ? path.Substring(slash + 1) : path;
                            if (TryParseKey(keyPart, out var kc) && kc != KeyCode.None && !meta.BoundKeys.Contains(kc))
                            {
                                meta.BoundKeys.Add(kc);
                            }
                        }
                    }
                }
            }
            catch { }
            _inputActionMetaCache.Add(action, meta);
            return meta;
        }

        /// <summary>InputSystem <c>InputAction.IsPressed()</c> bridge checking bound virtual mobile keys before native state.</summary>
        public static bool InputAction_IsPressed(object action)
        {
            var meta = ResolveInputActionMeta(action);
            if (meta != null)
            {
                for (int i = 0; i < meta.BoundKeys.Count; i++)
                {
                    if (GetKey(meta.BoundKeys[i])) return true;
                }
                if (meta.OrigIsPressed != null)
                {
                    try { return meta.OrigIsPressed(); } catch { }
                }
            }
            return false;
        }

        /// <summary>InputSystem <c>InputAction.WasPressedThisFrame()</c> bridge checking bound virtual mobile key-downs.</summary>
        public static bool InputAction_WasPressedThisFrame(object action)
        {
            var meta = ResolveInputActionMeta(action);
            if (meta != null)
            {
                for (int i = 0; i < meta.BoundKeys.Count; i++)
                {
                    if (GetKeyDown(meta.BoundKeys[i])) return true;
                }
                if (meta.OrigWasPressed != null)
                {
                    try { return meta.OrigWasPressed(); } catch { }
                }
            }
            return false;
        }

        /// <summary>InputSystem <c>InputAction.WasReleasedThisFrame()</c> bridge checking bound virtual mobile key-ups.</summary>
        public static bool InputAction_WasReleasedThisFrame(object action)
        {
            var meta = ResolveInputActionMeta(action);
            if (meta != null)
            {
                for (int i = 0; i < meta.BoundKeys.Count; i++)
                {
                    if (GetKeyUp(meta.BoundKeys[i])) return true;
                }
                if (meta.OrigWasReleased != null)
                {
                    try { return meta.OrigWasReleased(); } catch { }
                }
            }
            return false;
        }

        /// <summary>Checks virtual key hold, mobile hero directional input, and reentrancy-guarded <see cref="Input.GetKey(KeyCode)"/>.</summary>
        public static bool GetKey(KeyCode key)
        {
            if (HasActiveKey(key)) return true;
            if (CheckHeroInputActionKey(key, 0)) return true;
            // Guard against infinite recursion when UnityEngine.Input calls are redirected here.
            if (_inNativeInputQuery) return false;
            try
            {
                _inNativeInputQuery = true;
                return Input.GetKey(key);
            }
            catch { return false; }
            finally { _inNativeInputQuery = false; }
        }

        /// <summary>Checks virtual key down, mobile hero directional press, and reentrancy-guarded <see cref="Input.GetKeyDown(KeyCode)"/>.</summary>
        public static bool GetKeyDown(KeyCode key)
        {
            if (HasActiveKeyDown(key)) return true;
            if (CheckHeroInputActionKey(key, 1)) return true;
            if (_inNativeInputQuery) return false;
            try
            {
                _inNativeInputQuery = true;
                return Input.GetKeyDown(key);
            }
            catch { return false; }
            finally { _inNativeInputQuery = false; }
        }

        /// <summary>Checks virtual key up, mobile hero directional release, and reentrancy-guarded <see cref="Input.GetKeyUp(KeyCode)"/>.</summary>
        public static bool GetKeyUp(KeyCode key)
        {
            if (HasActiveKeyUp(key)) return true;
            if (CheckHeroInputActionKey(key, 2)) return true;
            if (_inNativeInputQuery) return false;
            try
            {
                _inNativeInputQuery = true;
                return Input.GetKeyUp(key);
            }
            catch { return false; }
            finally { _inNativeInputQuery = false; }
        }

        /// <summary>String-named key hold check delegating to <see cref="HasActiveKeyString"/> and <see cref="Input.GetKey(string)"/>.</summary>
        public static bool GetKeyString(string name)
        {
            if (HasActiveKeyString(name)) return true;
            if (_inNativeInputQuery) return false;
            try
            {
                _inNativeInputQuery = true;
                return Input.GetKey(name);
            }
            catch { return false; }
            finally { _inNativeInputQuery = false; }
        }

        /// <summary>String-named key down check delegating to <see cref="HasActiveKeyDownString"/> and <see cref="Input.GetKeyDown(string)"/>.</summary>
        public static bool GetKeyDownString(string name)
        {
            if (HasActiveKeyDownString(name)) return true;
            if (_inNativeInputQuery) return false;
            try
            {
                _inNativeInputQuery = true;
                return Input.GetKeyDown(name);
            }
            catch { return false; }
            finally { _inNativeInputQuery = false; }
        }

        /// <summary>String-named key up check delegating to <see cref="HasActiveKeyUpString"/> and <see cref="Input.GetKeyUp(string)"/>.</summary>
        public static bool GetKeyUpString(string name)
        {
            if (HasActiveKeyUpString(name)) return true;
            if (_inNativeInputQuery) return false;
            try
            {
                _inNativeInputQuery = true;
                return Input.GetKeyUp(name);
            }
            catch { return false; }
            finally { _inNativeInputQuery = false; }
        }

        /// <summary>Parses a Unity key name (including single digits mapped to <c>Alpha0..Alpha9</c>) into a <see cref="KeyCode"/>.</summary>
        private static bool TryParseKey(string name, out KeyCode kc)
        {
            kc = KeyCode.None;
            if (string.IsNullOrEmpty(name)) return false;
            string trimmed = name.Trim();
            if (Enum.TryParse(trimmed, true, out kc)) return true;
            if (trimmed.Length == 1 && char.IsDigit(trimmed[0]))
                return Enum.TryParse("Alpha" + trimmed, true, out kc);
            return false;
        }

        /// <summary>Emulates left mouse button hold from active screen touches before checking <see cref="Input.GetMouseButton"/>.</summary>
        public static bool GetMouseButton(int button)
        {
            if (button == 0)
            {
                try
                {
                    if (Input.touchCount > 0)
                        return true;
                }
                catch (System.Exception __apiEx_4) { SilksongMobileAPI.SilksongMobileAPIPlugin.LogApiCatch("BepInExShims", "L683", __apiEx_4); }
            }
            try { return Input.GetMouseButton(button); } catch { return false; }
        }

        /// <summary>Emulates left mouse button down from <see cref="TouchPhase.Began"/> before checking <see cref="Input.GetMouseButtonDown"/>.</summary>
        public static bool GetMouseButtonDown(int button)
        {
            if (button == 0)
            {
                try
                {
                    if (Input.touchCount > 0 && Input.GetTouch(0).phase == TouchPhase.Began)
                        return true;
                }
                catch (System.Exception __apiEx_5) { SilksongMobileAPI.SilksongMobileAPIPlugin.LogApiCatch("BepInExShims", "L697", __apiEx_5); }
            }
            try { return Input.GetMouseButtonDown(button); } catch { return false; }
        }

        /// <summary>Emulates left mouse button up from <see cref="TouchPhase.Ended"/>/<see cref="TouchPhase.Canceled"/> before checking <see cref="Input.GetMouseButtonUp"/>.</summary>
        public static bool GetMouseButtonUp(int button)
        {
            if (button == 0)
            {
                try
                {
                    if (Input.touchCount > 0)
                    {
                        var ph = Input.GetTouch(0).phase;
                        if (ph == TouchPhase.Ended || ph == TouchPhase.Canceled)
                            return true;
                    }
                }
                catch (System.Exception __apiEx_6) { SilksongMobileAPI.SilksongMobileAPIPlugin.LogApiCatch("BepInExShims", "L715", __apiEx_6); }
            }
            try { return Input.GetMouseButtonUp(button); } catch { return false; }
        }

        /// <summary>Returns the primary touch position when touching the screen, falling back to <see cref="Input.mousePosition"/>.</summary>
        public static Vector3 get_mousePosition()
        {
            try
            {
                if (Input.touchCount > 0)
                {
                    Vector2 pos = Input.GetTouch(0).position;
                    return new Vector3(pos.x, pos.y, 0f);
                }
            }
            catch (System.Exception __apiEx_7) { SilksongMobileAPI.SilksongMobileAPIPlugin.LogApiCatch("BepInExShims", "L730", __apiEx_7); }
            try { return Input.mousePosition; } catch { return Vector3.zero; }
        }
    }

    /// <summary>
    /// Shims <c>BepInEx.UnityInput</c> implementing <see cref="IInputSystem"/> by forwarding all queries
    /// through <see cref="MobileVirtualInput"/> and native Unity <see cref="Input"/> fallbacks.
    /// </summary>
    public class UnityInput : IInputSystem
    {
        private static UnityInput _current;
        /// <summary>Gets the singleton <see cref="IInputSystem"/> backed by <see cref="UnityInput"/>.</summary>
        public static IInputSystem Current => _current ?? (_current = new UnityInput());

        private static readonly KeyCode[] _allKeys = (KeyCode[])Enum.GetValues(typeof(KeyCode));

        public bool GetKey(KeyCode key) => MobileVirtualInput.GetKey(key);
        public bool GetKeyDown(KeyCode key) => MobileVirtualInput.GetKeyDown(key);
        public bool GetKeyUp(KeyCode key) => MobileVirtualInput.GetKeyUp(key);
        public bool GetKey(string name) => MobileVirtualInput.GetKeyString(name);
        public bool GetKeyDown(string name) => MobileVirtualInput.GetKeyDownString(name);
        public bool GetKeyUp(string name) => MobileVirtualInput.GetKeyUpString(name);
        public bool GetMouseButton(int button) => MobileVirtualInput.GetMouseButton(button);
        public bool GetMouseButtonDown(int button) => MobileVirtualInput.GetMouseButtonDown(button);
        public bool GetMouseButtonUp(int button) => MobileVirtualInput.GetMouseButtonUp(button);
        public void ResetInputAxes() { try { Input.ResetInputAxes(); } catch (System.Exception __apiEx_8) { SilksongMobileAPI.SilksongMobileAPIPlugin.LogApiCatch("BepInExShims", "L751", __apiEx_8); } }
        public Vector3 mousePosition => MobileVirtualInput.get_mousePosition();
        public bool anyKey { get { if (MobileVirtualInput.HasAnyKey()) return true; try { return Input.anyKey; } catch { return false; } } }
        public bool anyKeyDown { get { if (MobileVirtualInput.HasAnyKeyDown()) return true; try { return Input.anyKeyDown; } catch { return false; } } }
        public IEnumerable<KeyCode> SupportedKeyCodes => _allKeys;
    }

    /// <summary>
    /// Shims <c>BepInEx.ThreadingHelper</c> executing marshaling callbacks synchronously inline on the Unity thread.
    /// </summary>
    public sealed class ThreadingHelper
    {
        private static ThreadingHelper _instance;
        /// <summary>Gets the singleton <see cref="ThreadingHelper"/> instance.</summary>
        public static ThreadingHelper Instance => _instance ?? (_instance = new ThreadingHelper());
        /// <summary>Gets the synchronization target object expected by <c>ISynchronizeInvoke</c>-style callers.</summary>
        public static object SynchronizingObject => Instance;

        /// <summary>Executes <paramref name="action"/> inline and logs any thrown exception.</summary>
        public void StartSyncInvoke(Action action)
        {
            try { action?.Invoke(); } catch (System.Exception __apiEx_9) { SilksongMobileAPI.SilksongMobileAPIPlugin.LogApiCatch("BepInExShims", "L766", __apiEx_9); }
        }

        /// <summary>Synchronously evaluates <paramref name="action"/> and invokes its returned callback inline.</summary>
        public void StartAsyncInvoke(Func<Action> action)
        {
            try
            {
                var cb = action?.Invoke();
                cb?.Invoke();
            }
            catch (System.Exception __apiEx_10) { SilksongMobileAPI.SilksongMobileAPIPlugin.LogApiCatch("BepInExShims", "L776", __apiEx_10); }
        }

        /// <summary>Synchronously invokes <paramref name="method"/> via <c>DynamicInvoke</c> and returns a completed <see cref="IAsyncResult"/>.</summary>
        public IAsyncResult BeginInvoke(Delegate method, object[] args)
        {
            object res = null;
            try { res = method?.DynamicInvoke(args); } catch (System.Exception __apiEx_11) { SilksongMobileAPI.SilksongMobileAPIPlugin.LogApiCatch("BepInExShims", "L782", __apiEx_11); }
            return new SimpleAsyncResult(res);
        }

        /// <summary>Extracts the stored invocation return value from <paramref name="result"/>.</summary>
        public object EndInvoke(IAsyncResult result) => (result as SimpleAsyncResult)?.AsyncState;
        /// <summary>Synchronously invokes <paramref name="method"/> via <c>DynamicInvoke</c>, returning null on error.</summary>
        public object Invoke(Delegate method, object[] args) { try { return method?.DynamicInvoke(args); } catch { return null; } }
        /// <summary>Always returns false because callbacks run directly on the calling Unity thread.</summary>
        public bool InvokeRequired => false;

        /// <summary>Completed <see cref="IAsyncResult"/> wrapper carrying synchronous invocation results.</summary>
        private sealed class SimpleAsyncResult : IAsyncResult
        {
            public object AsyncState { get; }
            public System.Threading.WaitHandle AsyncWaitHandle => null;
            public bool CompletedSynchronously => true;
            public bool IsCompleted => true;
            public SimpleAsyncResult(object state) { AsyncState = state; }
        }
    }
}

// ============================================================================
// BepInEx.Configuration.KeyboardShortcut: Key + modifier combo shim
// ============================================================================
namespace BepInEx.Configuration
{
    /// <summary>
    /// Shims <c>BepInEx.Configuration.KeyboardShortcut</c> evaluating main and modifier keys against
    /// <see cref="MobileVirtualInput"/> so touch/mod-console shortcuts activate PC mod bindings.
    /// </summary>
    public struct KeyboardShortcut : IEquatable<KeyboardShortcut>
    {
        /// <summary>Empty shortcut bound to <see cref="KeyCode.None"/>.</summary>
        public static readonly KeyboardShortcut Empty = new KeyboardShortcut(KeyCode.None);
        // Element 0 is MainKey; elements 1..N are deduplicated modifier KeyCodes.
        private readonly KeyCode[] _allKeys;

        /// <summary>Gets the primary key of this shortcut, or <see cref="KeyCode.None"/> when empty.</summary>
        public KeyCode MainKey => (_allKeys != null && _allKeys.Length > 0) ? _allKeys[0] : KeyCode.None;
        /// <summary>Gets the modifier keys required alongside <see cref="MainKey"/>.</summary>
        public IEnumerable<KeyCode> Modifiers => (_allKeys != null && _allKeys.Length > 1) ? _allKeys.Skip(1) : Enumerable.Empty<KeyCode>();

        /// <summary>Initializes a shortcut from <paramref name="mainKey"/> and deduplicated non-None <paramref name="modifiers"/>.</summary>
        public KeyboardShortcut(KeyCode mainKey, params KeyCode[] modifiers)
        {
            if (mainKey == KeyCode.None)
            {
                _allKeys = Array.Empty<KeyCode>();
            }
            else if (modifiers == null || modifiers.Length == 0)
            {
                _allKeys = new KeyCode[] { mainKey };
            }
            else
            {
                var list = new List<KeyCode>(1 + modifiers.Length) { mainKey };
                foreach (var m in modifiers)
                    if (m != KeyCode.None && !list.Contains(m))
                        list.Add(m);
                _allKeys = list.ToArray();
            }
        }

        /// <summary>Returns true if all modifier keys (excluding <see cref="MainKey"/>) are currently active.</summary>
        public bool ModifierKeyTest()
        {
            if (_allKeys != null)
            {
                for (int i = 1; i < _allKeys.Length; i++)
                    if (!MobileVirtualInput.GetKey(_allKeys[i])) return false;
            }
            return true;
        }

        /// <summary>Returns true on the frame <see cref="MainKey"/> is pressed down while all modifiers are held.</summary>
        public bool IsDown()
        {
            var main = MainKey;
            if (main == KeyCode.None) return false;
            if (!MobileVirtualInput.GetKeyDown(main)) return false;
            if (_allKeys != null)
            {
                for (int i = 1; i < _allKeys.Length; i++)
                    if (!MobileVirtualInput.GetKey(_allKeys[i])) return false;
            }
            return true;
        }

        /// <summary>Returns true while <see cref="MainKey"/> and all modifiers are held.</summary>
        public bool IsPressed()
        {
            var main = MainKey;
            if (main == KeyCode.None) return false;
            if (!MobileVirtualInput.GetKey(main)) return false;
            if (_allKeys != null)
            {
                for (int i = 1; i < _allKeys.Length; i++)
                    if (!MobileVirtualInput.GetKey(_allKeys[i])) return false;
            }
            return true;
        }

        /// <summary>Returns true on the frame <see cref="MainKey"/> is released.</summary>
        public bool IsUp()
        {
            var main = MainKey;
            if (main == KeyCode.None) return false;
            return MobileVirtualInput.GetKeyUp(main);
        }

        /// <summary>Parses a <c>" + "</c> or space-separated key combination string (e.g. <c>"LeftControl + F5"</c>).</summary>
        public static KeyboardShortcut Deserialize(string str)
        {
            if (string.IsNullOrWhiteSpace(str) || str.Equals("None", StringComparison.OrdinalIgnoreCase))
                return Empty;
            try
            {
                var parts = str.Split(new[] { '+', ' ' }, StringSplitOptions.RemoveEmptyEntries)
                               .Select(p => Enum.TryParse<KeyCode>(p.Trim(), true, out var kc) ? kc : KeyCode.None)
                               .Where(kc => kc != KeyCode.None)
                               .ToArray();
                if (parts.Length == 0) return Empty;
                return new KeyboardShortcut(parts[0], parts.Skip(1).ToArray());
            }
            catch { return Empty; }
        }

        /// <summary>Formats the shortcut keys joined by <c>" + "</c> (or <c>"None"</c> when empty).</summary>
        public string Serialize()
        {
            if (_allKeys == null || _allKeys.Length == 0) return "None";
            return string.Join(" + ", _allKeys.Select(k => k.ToString()));
        }

        public override string ToString() => Serialize();
        public bool Equals(KeyboardShortcut other) => Serialize() == other.Serialize();
        public override bool Equals(object obj) => obj is KeyboardShortcut ks && Equals(ks);
        public override int GetHashCode() => Serialize().GetHashCode();
        public static bool operator ==(KeyboardShortcut a, KeyboardShortcut b) => a.Equals(b);
        public static bool operator !=(KeyboardShortcut a, KeyboardShortcut b) => !a.Equals(b);
    }
}

// ============================================================================
// BepInEx.Bootstrap.Chainloader & BepInEx.Harmony.HarmonyWrapper shims
// ============================================================================
namespace BepInEx.Bootstrap
{
    /// <summary>
    /// Shims <c>BepInEx.Bootstrap.Chainloader</c> exposing loaded <see cref="PluginInfos"/> via
    /// <see cref="SilksongMobileAPI.HarmonyBridge.PopulateChainloaderPlugins"/> and the shared <see cref="ManagerObject"/>.
    /// </summary>
    public static class Chainloader
    {
        private static Dictionary<string, PluginInfo> _pluginInfos;
        /// <summary>Returns the live dictionary of loaded mod <see cref="PluginInfo"/> entries keyed case-insensitively by GUID.</summary>
        public static Dictionary<string, PluginInfo> PluginInfos
        {
            get
            {
                if (_pluginInfos == null)
                    _pluginInfos = new Dictionary<string, PluginInfo>(StringComparer.OrdinalIgnoreCase);
                SilksongMobileAPI.HarmonyBridge.PopulateChainloaderPlugins(_pluginInfos);
                return _pluginInfos;
            }
        }

        private static GameObject _managerObject;
        /// <summary>Gets the persistent BepInEx manager <see cref="GameObject"/> (reusing <see cref="SilksongMobileAPI.SilksongMobileAPIPlugin.Instance"/> when active).</summary>
        public static GameObject ManagerObject
        {
            get
            {
                if (_managerObject == null)
                    _managerObject = SilksongMobileAPI.SilksongMobileAPIPlugin.Instance != null
                        ? SilksongMobileAPI.SilksongMobileAPIPlugin.Instance.gameObject
                        : new GameObject("BepInEx_Manager");
                return _managerObject;
            }
        }
    }
}

namespace BepInEx.Harmony
{
    /// <summary>Legacy <c>BepInEx.Harmony.HarmonyWrapper</c> shim forwarding <c>PatchAll</c> calls to <see cref="SilksongMobileAPI.HarmonyBridge"/>.</summary>
    public static class HarmonyWrapper
    {
        /// <summary>Patches all Harmony-annotated methods in <paramref name="type"/>.</summary>
        public static HarmonyLib.Harmony PatchAll(Type type) => SilksongMobileAPI.HarmonyBridge.CreateAndPatchAllType(type, null);
        /// <summary>Patches all Harmony-annotated types in <paramref name="assembly"/>.</summary>
        public static HarmonyLib.Harmony PatchAll(Assembly assembly) => SilksongMobileAPI.HarmonyBridge.CreateAndPatchAllAssembly(assembly, null);
    }
}

// ============================================================================
// HarmonyLib: Harmony 2.x IL stubs, attributes, CodeMatcher, PatchProcessor & Traverse shims
// ============================================================================
namespace HarmonyLib
{
    /// <summary>Delegate type representing an instance ref-field accessor returned by Harmony field-ref helpers.</summary>
    public delegate ref F FieldRef<in T, F>(T instance = default);
    /// <summary>Delegate type representing a static ref-field accessor returned by Harmony field-ref helpers.</summary>
    public delegate ref F FieldRef<F>();

    /// <summary>Empty partial shim anchor for Harmony AccessTools extension methods.</summary>
    public static partial class AccessToolsShimExtensions
    {
    }

    /// <summary>Empty partial shim continuation for Harmony AccessTools extension methods.</summary>
    public static partial class AccessToolsShimExtensions
    {
    }

    /// <summary>Value-type branch label token polyfilling <c>System.Reflection.Emit.Label</c> for Harmony IL APIs.</summary>
    public struct Label : IEquatable<Label>
    {
        internal int id;
        public Label(int id) { this.id = id; }
        public bool Equals(Label other) => id == other.id;
        public override bool Equals(object obj) => obj is Label l && Equals(l);
        public override int GetHashCode() => id;
        public static bool operator ==(Label a, Label b) => a.id == b.id;
        public static bool operator !=(Label a, Label b) => a.id != b.id;
    }

    /// <summary>Lightweight CIL opcode descriptor polyfilling <c>System.Reflection.Emit.OpCode</c>.</summary>
    public struct OpCode : IEquatable<OpCode>
    {
        public short Value { get; }
        /// <summary>Gets the plugin display name.</summary>
        public string Name { get; }
        public OpCode(short value, string name = "")
        {
            Value = value;
            Name = name ?? "";
        }
        public bool Equals(OpCode other) => Value == other.Value;
        public override bool Equals(object obj) => obj is OpCode oc && Equals(oc);
        public override int GetHashCode() => Value;
        public override string ToString() => Name ?? Value.ToString();
        public static bool operator ==(OpCode a, OpCode b) => a.Value == b.Value;
        public static bool operator !=(OpCode a, OpCode b) => a.Value != b.Value;
    }

    /// <summary>Common CIL opcode constant table polyfilling <c>System.Reflection.Emit.OpCodes</c> under IL2CPP.</summary>
    public static class OpCodes
    {
        public static readonly OpCode Nop = new OpCode(0x00, "nop");
        public static readonly OpCode Ldarg_0 = new OpCode(0x02, "ldarg.0");
        public static readonly OpCode Ldarg_1 = new OpCode(0x03, "ldarg.1");
        public static readonly OpCode Ldarg_2 = new OpCode(0x04, "ldarg.2");
        public static readonly OpCode Ldarg_3 = new OpCode(0x05, "ldarg.3");
        public static readonly OpCode Ldloc_0 = new OpCode(0x06, "ldloc.0");
        public static readonly OpCode Ldloc_1 = new OpCode(0x07, "ldloc.1");
        public static readonly OpCode Ldloc_2 = new OpCode(0x08, "ldloc.2");
        public static readonly OpCode Ldloc_3 = new OpCode(0x09, "ldloc.3");
        public static readonly OpCode Stloc_0 = new OpCode(0x0A, "stloc.0");
        public static readonly OpCode Stloc_1 = new OpCode(0x0B, "stloc.1");
        public static readonly OpCode Stloc_2 = new OpCode(0x0C, "stloc.2");
        public static readonly OpCode Stloc_3 = new OpCode(0x0D, "stloc.3");
        public static readonly OpCode Ldarg_S = new OpCode(0x0E, "ldarg.s");
        public static readonly OpCode Ldloc_S = new OpCode(0x11, "ldloc.s");
        public static readonly OpCode Stloc_S = new OpCode(0x13, "stloc.s");
        public static readonly OpCode Ldnull = new OpCode(0x14, "ldnull");
        public static readonly OpCode Ldc_I4_M1 = new OpCode(0x15, "ldc.i4.m1");
        public static readonly OpCode Ldc_I4_0 = new OpCode(0x16, "ldc.i4.0");
        public static readonly OpCode Ldc_I4_1 = new OpCode(0x17, "ldc.i4.1");
        public static readonly OpCode Ldc_I4_2 = new OpCode(0x18, "ldc.i4.2");
        public static readonly OpCode Ldc_I4_3 = new OpCode(0x19, "ldc.i4.3");
        public static readonly OpCode Ldc_I4_4 = new OpCode(0x1A, "ldc.i4.4");
        public static readonly OpCode Ldc_I4_5 = new OpCode(0x1B, "ldc.i4.5");
        public static readonly OpCode Ldc_I4_6 = new OpCode(0x1C, "ldc.i4.6");
        public static readonly OpCode Ldc_I4_7 = new OpCode(0x1D, "ldc.i4.7");
        public static readonly OpCode Ldc_I4_8 = new OpCode(0x1E, "ldc.i4.8");
        public static readonly OpCode Ldc_I4_S = new OpCode(0x1F, "ldc.i4.s");
        public static readonly OpCode Ldc_I4 = new OpCode(0x20, "ldc.i4");
        public static readonly OpCode Ldc_R4 = new OpCode(0x22, "ldc.r4");
        public static readonly OpCode Dup = new OpCode(0x25, "dup");
        public static readonly OpCode Pop = new OpCode(0x26, "pop");
        public static readonly OpCode Call = new OpCode(0x28, "call");
        public static readonly OpCode Ret = new OpCode(0x2A, "ret");
        public static readonly OpCode Br_S = new OpCode(0x2B, "br.s");
        public static readonly OpCode Brfalse_S = new OpCode(0x2C, "brfalse.s");
        public static readonly OpCode Brtrue_S = new OpCode(0x2D, "brtrue.s");
        public static readonly OpCode Br = new OpCode(0x38, "br");
        public static readonly OpCode Brfalse = new OpCode(0x39, "brfalse");
        public static readonly OpCode Brtrue = new OpCode(0x3A, "brtrue");
        public static readonly OpCode Callvirt = new OpCode(0x6F, "callvirt");
        public static readonly OpCode Ldstr = new OpCode(0x72, "ldstr");
        public static readonly OpCode Newobj = new OpCode(0x73, "newobj");
        public static readonly OpCode Ldfld = new OpCode(0x7B, "ldfld");
        public static readonly OpCode Ldflda = new OpCode(0x7C, "ldflda");
        public static readonly OpCode Stfld = new OpCode(0x7D, "stfld");
        public static readonly OpCode Ldsfld = new OpCode(0x7E, "ldsfld");
        public static readonly OpCode Ldsflda = new OpCode(0x7F, "ldsflda");
        public static readonly OpCode Stsfld = new OpCode(0x80, "stsfld");
    }

    /// <summary>Metadata stub polyfilling <c>System.Reflection.Emit.LocalBuilder</c>.</summary>
    public class LocalBuilder
    {
        public int LocalIndex { get; }
        public Type LocalType { get; }
        public bool IsPinned { get; }
        public LocalBuilder(int index = 0, Type type = null, bool isPinned = false)
        {
            LocalIndex = index;
            LocalType = type ?? typeof(object);
            IsPinned = isPinned;
        }
    }

    /// <summary>No-op IL emitter stub polyfilling <c>System.Reflection.Emit.ILGenerator</c> for transpiler signatures.</summary>
    public class ILGenerator
    {
        private int _nextLabel;
        private int _nextLocal;
        public Label DefineLabel() => new Label(++_nextLabel);
        public void MarkLabel(Label loc) { }
        public LocalBuilder DeclareLocal(Type localType) => new LocalBuilder(_nextLocal++, localType, false);
        public LocalBuilder DeclareLocal(Type localType, bool pinned) => new LocalBuilder(_nextLocal++, localType, pinned);
        public void Emit(OpCode opcode) { }
        public void Emit(OpCode opcode, byte arg) { }
        public void Emit(OpCode opcode, short arg) { }
        public void Emit(OpCode opcode, int arg) { }
        public void Emit(OpCode opcode, long arg) { }
        public void Emit(OpCode opcode, float arg) { }
        public void Emit(OpCode opcode, double arg) { }
        public void Emit(OpCode opcode, string str) { }
        public void Emit(OpCode opcode, Label label) { }
        public void Emit(OpCode opcode, LocalBuilder local) { }
        public void Emit(OpCode opcode, MethodInfo meth) { }
        public void Emit(OpCode opcode, ConstructorInfo con) { }
        public void Emit(OpCode opcode, FieldInfo field) { }
        public void Emit(OpCode opcode, Type cls) { }
    }

    /// <summary>Harmony target method kind selector enum.</summary>
    public enum MethodType
    {
        Normal = 0,
        Getter = 1,
        Setter = 2,
        Constructor = 3,
        StaticConstructor = 4,
        Enumerator = 5,
        Async = 6
    }

    /// <summary>Harmony target parameter passing modifier enum.</summary>
    public enum ArgumentType
    {
        Normal = 0,
        Ref = 1,
        Out = 2,
        Pointer = 3
    }

    /// <summary>Standard numeric patch priority constants matching <c>HarmonyLib.Priority</c>.</summary>
    public static class Priority
    {
        public const int Last = 0;
        public const int VeryLow = 100;
        public const int Low = 200;
        public const int LowerThanNormal = 300;
        public const int Normal = 400;
        public const int HigherThanNormal = 500;
        public const int High = 600;
        public const int VeryHigh = 700;
        public const int First = 800;
    }

    /// <summary>Attribute marker shim for Harmony transpiler methods.</summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method | AttributeTargets.Delegate, AllowMultiple = false)]
    public class HarmonyTranspiler : Attribute { }

    /// <summary>Attribute marker shim for Harmony finalizer methods.</summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method | AttributeTargets.Delegate, AllowMultiple = false)]
    public class HarmonyFinalizer : Attribute { }

    /// <summary>Attribute marker shim for Harmony IL manipulator methods.</summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method | AttributeTargets.Delegate, AllowMultiple = false)]
    public class HarmonyILManipulator : Attribute { }

    /// <summary>Attribute marker shim for Harmony cleanup methods.</summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method | AttributeTargets.Delegate, AllowMultiple = false)]
    public class HarmonyCleanup : Attribute { }

    /// <summary>Attribute marker shim requesting exception-safe Harmony patch wrapping.</summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method | AttributeTargets.Delegate, AllowMultiple = false)]
    public class HarmonyWrapSafe : Attribute { }

    /// <summary>Harmony patch stage enum.</summary>
    public enum HarmonyPatchType
    {
        All = 0,
        Prefix = 1,
        Postfix = 2,
        Transpiler = 3,
        Finalizer = 4,
        ReversePatch = 5,
        ILManipulator = 6
    }

    /// <summary>Attribute marker shim for Harmony conditional prepare methods.</summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method | AttributeTargets.Delegate, AllowMultiple = false)]
    public class HarmonyPrepare : Attribute { }

    /// <summary>Attribute marker shim for dynamic single target-method resolvers.</summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method | AttributeTargets.Delegate, AllowMultiple = false)]
    public class HarmonyTargetMethod : Attribute { }

    /// <summary>Attribute marker shim for dynamic multi target-method resolvers.</summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method | AttributeTargets.Delegate, AllowMultiple = false)]
    public class HarmonyTargetMethods : Attribute { }

    /// <summary>Attribute shim remapping original method parameter names/indices to patch parameters.</summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method | AttributeTargets.Parameter, AllowMultiple = true)]
    public class HarmonyArgument : Attribute
    {
        public string OriginalName { get; private set; }
        public int Index { get; private set; }
        public string NewName { get; private set; }

        public HarmonyArgument(string originalName) : this(originalName, null) { }
        public HarmonyArgument(int index) : this(index, null) { }
        public HarmonyArgument(string originalName, string newName)
        {
            OriginalName = originalName;
            Index = -1;
            NewName = newName;
        }
        public HarmonyArgument(int index, string name)
        {
            OriginalName = null;
            Index = index;
            NewName = name;
        }
    }

    /// <summary>Attribute shim specifying explicit numeric patch execution priority.</summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
    public class HarmonyPriority : Attribute
    {
        public int info;
        public HarmonyPriority(int priority) { info = priority; }
    }

    /// <summary>Attribute shim declaring patch owner IDs that must run after this patch.</summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
    public class HarmonyBefore : Attribute
    {
        public string[] info;
        public HarmonyBefore(params string[] before) { info = before ?? Array.Empty<string>(); }
    }

    /// <summary>Attribute shim declaring patch owner IDs that must run before this patch.</summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
    public class HarmonyAfter : Attribute
    {
        public string[] info;
        public HarmonyAfter(params string[] after) { info = after ?? Array.Empty<string>(); }
    }

    /// <summary>Harmony reverse-patch snapshot mode enum.</summary>
    public enum HarmonyReversePatchType
    {
        Original = 0,
        Snapshot = 1
    }

    /// <summary>Attribute shim marking reverse-patch stub methods.</summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false)]
    public class HarmonyReversePatch : Attribute
    {
        public HarmonyReversePatchType info;
        public HarmonyReversePatch(HarmonyReversePatchType type = HarmonyReversePatchType.Original) { info = type; }
    }

    /// <summary>IL exception handling block boundary type enum.</summary>
    public enum ExceptionBlockType
    {
        BeginExceptionBlock = 0,
        BeginCatchBlock = 1,
        BeginExceptFilterBlock = 2,
        BeginFaultBlock = 3,
        BeginFinallyBlock = 4,
        EndExceptionBlock = 5
    }

    /// <summary>Exception handling region marker attached to <see cref="CodeInstruction.blocks"/>.</summary>
    public class ExceptionBlock
    {
        public ExceptionBlockType blockType;
        public Type catchType;
        public ExceptionBlock(ExceptionBlockType blockType, Type catchType = null)
        {
            this.blockType = blockType;
            this.catchType = catchType ?? typeof(object);
        }
    }

    /// <summary>Pass-through stub for <c>HarmonyLib.Transpilers</c> helpers returning instruction streams unmodified.</summary>
    public static class Transpilers
    {
        public static IEnumerable<CodeInstruction> MethodReplacer(this IEnumerable<CodeInstruction> instructions, MethodBase from, MethodBase to) => instructions;
        public static IEnumerable<CodeInstruction> Manipulator(this IEnumerable<CodeInstruction> instructions, Func<CodeInstruction, bool> predicate, Action<CodeInstruction> action) => instructions;
        public static IEnumerable<CodeInstruction> DebugLogger(this IEnumerable<CodeInstruction> instructions, string text) => instructions;
        /// <summary>IL2CPP-safe stub for <c>HarmonyLib.Transpilers.EmitDelegate&lt;T&gt;</c> (transpilers do not emit dynamic IL on IL2CPP).</summary>
        public static CodeInstruction EmitDelegate<T>(T action) where T : Delegate => new CodeInstruction(OpCodes.Nop);
    }

    /// <summary>Represents a single CIL instruction, its operand, branch labels, and exception blocks.</summary>
    public class CodeInstruction
    {
        public OpCode opcode;
        public object operand;
        public List<Label> labels = new List<Label>();
        public List<object> blocks = new List<object>();

        public CodeInstruction(OpCode opcode, object operand = null)
        {
            this.opcode = opcode;
            this.operand = operand;
        }

        /// <summary>Copy constructor cloning opcode, operand, label list, and exception block list.</summary>
        public CodeInstruction(CodeInstruction instruction)
        {
            if (instruction != null)
            {
                opcode = instruction.opcode;
                operand = instruction.operand;
                if (instruction.labels != null) labels = new List<Label>(instruction.labels);
                if (instruction.blocks != null) blocks = new List<object>(instruction.blocks);
            }
        }

        public CodeInstruction Clone() => new CodeInstruction(this);
        public CodeInstruction Clone(OpCode newOpcode) { var c = Clone(); c.opcode = newOpcode; return c; }
        public CodeInstruction Clone(object newOperand) { var c = Clone(); c.operand = newOperand; return c; }

        /// <summary>Creates a call instruction targeting <paramref name="type"/>.<paramref name="name"/>.</summary>
        public static CodeInstruction Call(Type type, string name, Type[] parameters = null, Type[] generics = null)
        {
            try
            {
                var method = AccessTools.Method(type, name, parameters, generics);
                if (method != null)
                    return new CodeInstruction(OpCodes.Call, method);
            }
            catch { }
            return new CodeInstruction(OpCodes.Nop);
        }

        /// <summary>Creates a call instruction targeting a <c>"Type:Method"</c> or <c>"Type::Method"</c> descriptor.</summary>
        public static CodeInstruction Call(string typeColonMethodname, Type[] parameters = null, Type[] generics = null)
        {
            try
            {
                if (!string.IsNullOrEmpty(typeColonMethodname))
                {
                    int sep = typeColonMethodname.IndexOf(':');
                    if (sep > 0)
                    {
                        int nameStart = sep + 1;
                        if (nameStart < typeColonMethodname.Length && typeColonMethodname[nameStart] == ':')
                            nameStart++;
                        if (nameStart < typeColonMethodname.Length)
                        {
                            var type = AccessTools.TypeByName(typeColonMethodname.Substring(0, sep));
                            var name = typeColonMethodname.Substring(nameStart);
                            if (type != null)
                                return Call(type, name, parameters, generics);
                        }
                    }
                }
            }
            catch { }
            return new CodeInstruction(OpCodes.Nop);
        }

        /// <summary>Creates a call instruction from a <see cref="LambdaExpression"/> body.</summary>
        public static CodeInstruction Call(LambdaExpression expression)
        {
            try
            {
                Expression body = expression?.Body;
                while (body is UnaryExpression ue &&
                       (ue.NodeType == ExpressionType.Convert || ue.NodeType == ExpressionType.ConvertChecked))
                {
                    body = ue.Operand;
                }
                if (body is MethodCallExpression mce && mce.Method != null)
                    return new CodeInstruction(OpCodes.Call, mce.Method);
            }
            catch { }
            return new CodeInstruction(OpCodes.Nop);
        }

        /// <summary>Creates a call instruction from an <see cref="Expression{TDelegate}"/> action.</summary>
        public static CodeInstruction Call(Expression<Action> expression) => Call((LambdaExpression)expression);

        /// <summary>Creates a call instruction from an instance action expression.</summary>
        public static CodeInstruction Call<T>(Expression<Action<T>> expression) => Call((LambdaExpression)expression);

        /// <summary>Creates a call instruction from an instance function expression.</summary>
        public static CodeInstruction Call<T, TResult>(Expression<Func<T, TResult>> expression) => Call((LambdaExpression)expression);

        /// <summary>Creates a field-load instruction (<c>ldfld</c>/<c>ldsfld</c>/<c>ldflda</c>/<c>ldsflda</c>).</summary>
        public static CodeInstruction LoadField(Type type, string name, bool useAddress = false)
        {
            try
            {
                var field = AccessTools.Field(type, name);
                if (field != null)
                {
                    OpCode op = field.IsStatic
                        ? (useAddress ? OpCodes.Ldsflda : OpCodes.Ldsfld)
                        : (useAddress ? OpCodes.Ldflda : OpCodes.Ldfld);
                    return new CodeInstruction(op, field);
                }
            }
            catch { }
            return new CodeInstruction(OpCodes.Nop);
        }

        /// <summary>Creates a field-store instruction (<c>stfld</c>/<c>stsfld</c>).</summary>
        public static CodeInstruction StoreField(Type type, string name)
        {
            try
            {
                var field = AccessTools.Field(type, name);
                if (field != null)
                    return new CodeInstruction(field.IsStatic ? OpCodes.Stsfld : OpCodes.Stfld, field);
            }
            catch { }
            return new CodeInstruction(OpCodes.Nop);
        }

        public override string ToString() => $"{opcode} {operand}";
    }

    /// <summary>Pattern descriptor shim used by <see cref="CodeMatcher"/>.</summary>
    public class CodeMatch
    {
        public OpCode? opcode;
        public object operand;
        public string name;
        public CodeMatch() { }
        public CodeMatch(OpCode? opcode = null, object operand = null, string name = null)
        {
            this.opcode = opcode;
            this.operand = operand;
            this.name = name;
        }
        public CodeMatch(Func<CodeInstruction, bool> predicate, string name = null)
        {
            this.name = name;
        }
        public CodeMatch(CodeInstruction instruction, string name = null)
        {
            this.name = name;
        }
    }

    /// <summary>
    /// No-op fluent <c>HarmonyLib.CodeMatcher</c> stub (<see cref="IsValid"/> is always false) so
    /// desktop transpiler helper types link cleanly without crashing under IL2CPP.
    /// </summary>
    public class CodeMatcher
    {
        public int Pos => 0;
        public int Remaining => 0;
        public int Length => 0;
        public bool IsValid => false;
        public bool IsInvalid => true;
        private object _dummyOperand;
        public OpCode Opcode { get => default; set { } }
        public ref object Operand => ref _dummyOperand;
        public List<Label> Labels { get => new List<Label>(); set { } }
        public CodeInstruction Instruction => new CodeInstruction(default);

        public CodeMatcher() { }
        public CodeMatcher(IEnumerable<CodeInstruction> instructions, ILGenerator generator = null) { }

        public CodeMatcher Clone() => this;
        public CodeInstruction InstructionAt(int offset) => new CodeInstruction(default);
        public CodeMatcher Start() => this;
        public CodeMatcher End() => this;
        public CodeMatcher Advance(int offset = 1) => this;
        public CodeMatcher MatchStartForward(params CodeMatch[] matches) => this;
        public CodeMatcher MatchEndForward(params CodeMatch[] matches) => this;
        public CodeMatcher MatchStartBackwards(params CodeMatch[] matches) => this;
        public CodeMatcher MatchEndBackwards(params CodeMatch[] matches) => this;
        public CodeMatcher MatchForward(bool useEnd, params CodeMatch[] matches) => this;
        public CodeMatcher MatchBackwards(bool useEnd, params CodeMatch[] matches) => this;
        public CodeMatcher SearchForward(Func<CodeInstruction, bool> predicate) => this;
        public CodeMatcher SearchBackwards(Func<CodeInstruction, bool> predicate) => this;
        public CodeMatcher Insert(params CodeInstruction[] instructions) => this;
        public CodeMatcher Insert(IEnumerable<CodeInstruction> instructions) => this;
        public CodeMatcher InsertAndAdvance(params CodeInstruction[] instructions) => this;
        public CodeMatcher InsertAndAdvance(IEnumerable<CodeInstruction> instructions) => this;
        public CodeMatcher InsertBranch(OpCode opcode, int destination) => this;
        public CodeMatcher InsertBranchAndAdvance(OpCode opcode, int destination) => this;
        public CodeMatcher RemoveInstruction() => this;
        public CodeMatcher RemoveInstructions(int count) => this;
        public CodeMatcher RemoveInstructionsInRange(int start, int end) => this;
        public CodeMatcher RemoveInstructionsWithOffsets(int startOffset, int endOffset) => this;
        public CodeMatcher Set(OpCode opcode, object operand) => this;
        public CodeMatcher SetAndAdvance(OpCode opcode, object operand) => this;
        public CodeMatcher SetOpcodeAndAdvance(OpCode opcode) => this;
        public CodeMatcher SetOperandAndAdvance(object operand) => this;
        public CodeMatcher SetInstruction(CodeInstruction instruction) => this;
        public CodeMatcher SetInstructionAndAdvance(CodeInstruction instruction) => this;
        public CodeMatcher CreateLabel(out Label label) { label = default; return this; }
        public CodeMatcher CreateLabelAt(int position, out Label label) { label = default; return this; }
        public CodeMatcher AddLabels(IEnumerable<Label> labels) => this;
        public CodeMatcher AddLabelsAt(int position, IEnumerable<Label> labels) => this;
        public CodeMatcher ThrowIfInvalid(string explanation) => this;
        public CodeMatcher ThrowIfNotMatch(string explanation, params CodeMatch[] matches) => this;
        public CodeMatcher ThrowIfNotMatchForward(string explanation, params CodeMatch[] matches) => this;
        public CodeMatcher ThrowIfNotMatchBack(string explanation, params CodeMatch[] matches) => this;
        public CodeMatcher ThrowIfFalse(string explanation, Func<CodeMatcher, bool> statecheckfunc) => this;
        public CodeMatcher Repeat(Action<CodeMatcher> DoThis, Action<string> notFoundAction = null) => this;
        public object NamedMatch(string name) => new CodeInstruction(default);
        public IEnumerable<CodeInstruction> InstructionEnumeration() => Array.Empty<CodeInstruction>();
        public List<CodeInstruction> Instructions() => new List<CodeInstruction>();
        public List<CodeInstruction> InstructionsWithOffsets(int startOffset, int endOffset) => new List<CodeInstruction>();
    }

    /// <summary>Inspection and label-transfer extensions for <see cref="CodeInstruction"/>.</summary>
    public static class CodeInstructionExtensions
    {
        /// <summary>Returns true if <paramref name="code"/> is a <c>Call</c> or <c>Callvirt</c> targeting <paramref name="method"/>.</summary>
        public static bool Calls(this CodeInstruction code, MethodInfo method)
        {
            if (code == null || method == null) return false;
            if (code.opcode != OpCodes.Call && code.opcode != OpCodes.Callvirt) return false;
            return Equals(code.operand, method);
        }

        /// <summary>Returns true if <paramref name="code"/>'s operand equals <paramref name="field"/>.</summary>
        public static bool LoadsField(this CodeInstruction code, FieldInfo field, bool byAddress = false)
        {
            if (code == null || field == null) return false;
            return Equals(code.operand, field);
        }

        /// <summary>Returns true if <paramref name="code"/>'s operand equals <paramref name="field"/>.</summary>
        public static bool StoresField(this CodeInstruction code, FieldInfo field)
        {
            if (code == null || field == null) return false;
            return Equals(code.operand, field);
        }

        /// <summary>Returns true if <paramref name="code"/> matches both <paramref name="opcode"/> and <paramref name="operand"/>.</summary>
        public static bool Is(this CodeInstruction code, OpCode opcode, object operand)
        {
            if (code == null) return false;
            return code.opcode == opcode && Equals(code.operand, operand);
        }

        /// <summary>Attaches <paramref name="labels"/> to <paramref name="code"/> and returns <paramref name="code"/> fluently.</summary>
        public static CodeInstruction WithLabels(this CodeInstruction code, params Label[] labels)
        {
            if (code != null && labels != null) code.labels.AddRange(labels);
            return code;
        }

        /// <summary>Attaches <paramref name="labels"/> to <paramref name="code"/> and returns <paramref name="code"/> fluently.</summary>
        public static CodeInstruction WithLabels(this CodeInstruction code, IEnumerable<Label> labels)
        {
            if (code != null && labels != null) code.labels.AddRange(labels);
            return code;
        }

        /// <summary>Moves all branch labels from <paramref name="other"/> onto <paramref name="code"/> and clears <paramref name="other"/>.</summary>
        public static CodeInstruction MoveLabelsFrom(this CodeInstruction code, CodeInstruction other)
        {
            if (code != null && other != null && other.labels != null)
            {
                code.labels.AddRange(other.labels);
                other.labels.Clear();
            }
            return code;
        }
    }

    /// <summary>Metadata record describing a single registered Harmony patch method, owner, and ordering.</summary>
    public class Patch : IComparable
    {
        public readonly int index;
        public readonly string owner;
        public readonly int priority;
        public readonly string[] before;
        public readonly string[] after;
        public readonly bool debug;
        public MethodInfo PatchMethod { get; set; }

        public Patch(MethodInfo patch, int index, string owner, int priority, string[] before, string[] after, bool debug)
        {
            PatchMethod = patch;
            this.index = index;
            this.owner = owner ?? "";
            this.priority = priority;
            this.before = before ?? Array.Empty<string>();
            this.after = after ?? Array.Empty<string>();
            this.debug = debug;
        }

        public MethodInfo GetMethod(MethodBase original) => PatchMethod;
        public int CompareTo(object obj) => 0;
    }

    /// <summary>Snapshot of all Harmony patches applied to a target method, grouped by stage.</summary>
    public class Patches
    {
        public readonly ReadOnlyCollection<Patch> Prefixes;
        public readonly ReadOnlyCollection<Patch> Postfixes;
        public readonly ReadOnlyCollection<Patch> Transpilers;
        public readonly ReadOnlyCollection<Patch> Finalizers;
        public readonly ReadOnlyCollection<Patch> ILManipulators;

        /// <summary>Collects distinct non-empty patch owner identifiers across prefixes, postfixes, transpilers, and finalizers.</summary>
        public ReadOnlyCollection<string> Owners
        {
            get
            {
                var set = new HashSet<string>();
                if (Prefixes != null) foreach (var p in Prefixes) if (!string.IsNullOrEmpty(p.owner)) set.Add(p.owner);
                if (Postfixes != null) foreach (var p in Postfixes) if (!string.IsNullOrEmpty(p.owner)) set.Add(p.owner);
                if (Transpilers != null) foreach (var p in Transpilers) if (!string.IsNullOrEmpty(p.owner)) set.Add(p.owner);
                if (Finalizers != null) foreach (var p in Finalizers) if (!string.IsNullOrEmpty(p.owner)) set.Add(p.owner);
                return set.ToList().AsReadOnly();
            }
        }

        public Patches(Patch[] prefixes, Patch[] postfixes, Patch[] transpilers, Patch[] finalizers, Patch[] ilmanipulators = null)
        {
            Prefixes = new List<Patch>(prefixes ?? Array.Empty<Patch>()).AsReadOnly();
            Postfixes = new List<Patch>(postfixes ?? Array.Empty<Patch>()).AsReadOnly();
            Transpilers = new List<Patch>(transpilers ?? Array.Empty<Patch>()).AsReadOnly();
            Finalizers = new List<Patch>(finalizers ?? Array.Empty<Patch>()).AsReadOnly();
            ILManipulators = new List<Patch>(ilmanipulators ?? Array.Empty<Patch>()).AsReadOnly();
        }
    }

    /// <summary>Processes attribute-annotated patch classes by delegating <see cref="Patch"/> to <see cref="SilksongMobileAPI.HarmonyBridge.PatchAllType"/>.</summary>
    public class PatchClassProcessor
    {
        private readonly Harmony _instance;
        private readonly Type _containerType;
        public string Category { get; set; }

        public PatchClassProcessor(Harmony instance, Type type)
        {
            _instance = instance;
            _containerType = type;
        }

        public PatchClassProcessor(Harmony instance, Type type, bool allowUnannotatedType)
        {
            _instance = instance;
            _containerType = type;
        }

        /// <summary>Applies all Harmony patches defined on the container type via <see cref="SilksongMobileAPI.HarmonyBridge"/>.</summary>
        public List<MethodInfo> Patch()
        {
            if (_containerType != null)
            {
                SilksongMobileAPI.HarmonyBridge.PatchAllType(_instance, _containerType);
            }
            return new List<MethodInfo>();
        }
    }

    /// <summary>Method-level patch processor shim delegating patch-info queries to <see cref="SilksongMobileAPI.HarmonyBridge.GetPatchInfo"/>.</summary>
    public class PatchProcessor
    {
        private readonly Harmony _instance;
        private readonly MethodBase _original;
        private List<HarmonyMethod> _prefixes;
        private List<HarmonyMethod> _postfixes;
        private List<HarmonyMethod> _transpilers;
        private List<HarmonyMethod> _finalizers;
        private List<HarmonyMethod> _ilmanipulators;

        public PatchProcessor(Harmony instance, MethodBase original)
        {
            _instance = instance;
            _original = original;
        }

        public PatchProcessor AddPrefix(MethodInfo fixMethod) { if (fixMethod != null) AddTo(ref _prefixes, new HarmonyMethod { method = fixMethod }); return this; }
        public PatchProcessor AddPrefix(HarmonyMethod fixMethod) { if (fixMethod != null) AddTo(ref _prefixes, fixMethod); return this; }
        public PatchProcessor AddPostfix(MethodInfo fixMethod) { if (fixMethod != null) AddTo(ref _postfixes, new HarmonyMethod { method = fixMethod }); return this; }
        public PatchProcessor AddPostfix(HarmonyMethod fixMethod) { if (fixMethod != null) AddTo(ref _postfixes, fixMethod); return this; }
        public PatchProcessor AddTranspiler(MethodInfo fixMethod) { if (fixMethod != null) AddTo(ref _transpilers, new HarmonyMethod { method = fixMethod }); return this; }
        public PatchProcessor AddTranspiler(HarmonyMethod fixMethod) { if (fixMethod != null) AddTo(ref _transpilers, fixMethod); return this; }
        public PatchProcessor AddFinalizer(MethodInfo fixMethod) { if (fixMethod != null) AddTo(ref _finalizers, new HarmonyMethod { method = fixMethod }); return this; }
        public PatchProcessor AddFinalizer(HarmonyMethod fixMethod) { if (fixMethod != null) AddTo(ref _finalizers, fixMethod); return this; }
        public PatchProcessor AddILManipulator(MethodInfo fixMethod) { if (fixMethod != null) AddTo(ref _ilmanipulators, new HarmonyMethod { method = fixMethod }); return this; }
        public PatchProcessor AddILManipulator(HarmonyMethod fixMethod) { if (fixMethod != null) AddTo(ref _ilmanipulators, fixMethod); return this; }

        /// <summary>Applies all configured patches to the target method and returns the patched <see cref="MethodInfo"/>.</summary>
        public MethodInfo Patch()
        {
            if (_original == null) return null;
            try
            {
                int passes = MaxCount(_prefixes, _postfixes, _transpilers, _finalizers, _ilmanipulators);
                if (passes == 0) return _original as MethodInfo;

                MethodInfo last = null;
                for (int i = 0; i < passes; i++)
                {
                    last = SilksongMobileAPI.HarmonyBridge.PatchWithHarmonyMethods(
                        _instance,
                        _original,
                        GetAt(_prefixes, i),
                        GetAt(_postfixes, i),
                        GetAt(_transpilers, i),
                        GetAt(_finalizers, i),
                        GetAt(_ilmanipulators, i));
                }
                return last ?? (_original as MethodInfo);
            }
            catch (Exception ex)
            {
                SilksongMobileAPI.SilksongMobileAPIPlugin.LogApiCatch("PatchProcessor", "Patch", ex);
                return _original as MethodInfo;
            }
        }

        /// <summary>Unpatches a specific patch method from the target method.</summary>
        public PatchProcessor Unpatch(MethodInfo patch)
        {
            try
            {
                if (_original != null && patch != null)
                    SilksongMobileAPI.HarmonyBridge.UnpatchMethod(_instance, _original, patch);
            }
            catch (Exception ex)
            {
                SilksongMobileAPI.SilksongMobileAPIPlugin.LogApiCatch("PatchProcessor", "Unpatch(MethodInfo)", ex);
            }
            return this;
        }

        /// <summary>Unpatches patches of the specified type/owner (never wipes unrelated methods when scoped to <c>_original</c>).</summary>
        public PatchProcessor Unpatch(HarmonyPatchType type, string harmonyID = "*")
        {
            try
            {
                if (_original != null)
                {
                    SilksongMobileAPI.SilksongMobileAPIPlugin.LogApiCatch(
                        "PatchProcessor",
                        "Unpatch(HarmonyPatchType)",
                        new NotSupportedException("Method-scoped Unpatch(HarmonyPatchType, string) skipped for " + _original.Name));
                    return this;
                }

                if (!string.IsNullOrEmpty(harmonyID) && harmonyID != "*")
                    SilksongMobileAPI.HarmonyBridge.UnpatchId(_instance, harmonyID);
                else if (_instance != null)
                    SilksongMobileAPI.HarmonyBridge.UnpatchSelf(_instance);
            }
            catch (Exception ex)
            {
                SilksongMobileAPI.SilksongMobileAPIPlugin.LogApiCatch("PatchProcessor", "Unpatch(HarmonyPatchType)", ex);
            }
            return this;
        }

        private static void AddTo(ref List<HarmonyMethod> list, HarmonyMethod item)
        {
            if (list == null) list = new List<HarmonyMethod>(1);
            list.Add(item);
        }

        private static HarmonyMethod GetAt(List<HarmonyMethod> list, int index)
        {
            return (list != null && index < list.Count) ? list[index] : null;
        }

        private static int MaxCount(
            List<HarmonyMethod> a, List<HarmonyMethod> b, List<HarmonyMethod> c,
            List<HarmonyMethod> d, List<HarmonyMethod> e)
        {
            int m = a != null ? a.Count : 0;
            if (b != null && b.Count > m) m = b.Count;
            if (c != null && c.Count > m) m = c.Count;
            if (d != null && d.Count > m) m = d.Count;
            if (e != null && e.Count > m) m = e.Count;
            return m;
        }

        /// <summary>Returns an empty instruction list (original IL disassembly is unavailable on IL2CPP).</summary>
        public static List<CodeInstruction> GetOriginalInstructions(MethodBase original, ILGenerator generator = null)
        {
            return new List<CodeInstruction>();
        }

        /// <summary>Returns an empty sequence (raw IL reading is unavailable on IL2CPP).</summary>
        public static IEnumerable<KeyValuePair<OpCode, object>> ReadMethodBody(MethodBase method)
        {
            return Enumerable.Empty<KeyValuePair<OpCode, object>>();
        }

        /// <summary>Returns an empty sequence (raw IL reading is unavailable on IL2CPP).</summary>
        public static IEnumerable<KeyValuePair<OpCode, object>> ReadMethodBody(MethodBase method, ILGenerator generator)
        {
            return Enumerable.Empty<KeyValuePair<OpCode, object>>();
        }

        /// <summary>Queries applied patches for <paramref name="method"/> via <see cref="SilksongMobileAPI.HarmonyBridge.GetPatchInfo"/>.</summary>
        public static Patches GetPatchInfo(MethodBase method) => SilksongMobileAPI.HarmonyBridge.GetPatchInfo(method);
    }

    /// <summary>Typed wrapper around <see cref="Traverse"/> or custom getter/setter delegates.</summary>
    public class Traverse<T>
    {
        private readonly Traverse _traverse;
        private readonly Func<T> _getter;
        private readonly Action<T> _setter;

        public Traverse() { }
        public Traverse(Traverse traverse)
        {
            _traverse = traverse;
        }
        public Traverse(Func<T> getter, Action<T> setter = null)
        {
            _getter = getter;
            _setter = setter;
        }

        /// <summary>Gets or sets the traversed field/property value.</summary>
        public T Value
        {
            get
            {
                if (_getter != null) return _getter();
                if (_traverse != null) return _traverse.GetValue<T>();
                return default;
            }
            set
            {
                if (_setter != null) { _setter(value); return; }
                _traverse?.SetValue(value);
            }
        }
    }

    /// <summary>
    /// Fluent reflection navigator shimming <c>HarmonyLib.Traverse</c> for accessing private fields,
    /// auto-property backing fields, properties, nested types, and methods across inheritance chains.
    /// </summary>
    public class Traverse
    {
        private readonly object _root;
        private readonly Type _type;
        private readonly MemberInfo _member;
        private readonly object[] _params;

        private const BindingFlags AllFlags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.FlattenHierarchy;

        public Traverse(Type type) { _type = type; }
        public Traverse(object root) { _root = root; _type = root?.GetType(); }
        private Traverse(object root, Type type, MemberInfo member, object[] parameters = null)
        {
            _root = root;
            _type = type;
            _member = member;
            _params = parameters;
        }

        public static Traverse Create(Type type) => new Traverse(type);
        public static Traverse Create<T>() => new Traverse(typeof(T));
        public static Traverse Create(object root) => new Traverse(root);
        public static Traverse CreateWithType(string name) => new Traverse(AccessTools.TypeByName(name));

        /// <summary>Navigates to nested type <paramref name="name"/> on current type, falling back to <see cref="AccessTools.TypeByName"/>.</summary>
        public Traverse Type(string name)
        {
            if (_type == null || string.IsNullOrEmpty(name)) return new Traverse((object)null);
            var nested = _type.GetNestedType(name, AllFlags) ?? AccessTools.TypeByName(name);
            return new Traverse(_root, nested, null);
        }

        /// <summary>Selects field <paramref name="name"/> (or its compiler backing field) along the inheritance hierarchy.</summary>
        public Traverse Field(string name)
        {
            if (_type == null || string.IsNullOrEmpty(name)) return new Traverse((object)null);
            var f = FindField(_type, name);
            return new Traverse(_root, _type, f);
        }

        public Traverse<T> Field<T>(string name) => new Traverse<T>(Field(name));

        /// <summary>Selects property <paramref name="name"/> with optional indexer arguments along the inheritance hierarchy.</summary>
        public Traverse Property(string name, object[] index = null)
        {
            if (_type == null || string.IsNullOrEmpty(name)) return new Traverse((object)null);
            var p = FindProperty(_type, name);
            return new Traverse(_root, _type, p, index);
        }

        public Traverse<T> Property<T>(string name, object[] index = null) => new Traverse<T>(Property(name, index));

        /// <summary>Selects method <paramref name="name"/> matching runtime argument types and stores <paramref name="arguments"/>.</summary>
        public Traverse Method(string name, params object[] arguments)
        {
            if (_type == null || string.IsNullOrEmpty(name)) return new Traverse((object)null);
            var m = FindMethod(_type, name, arguments?.Select(a => a?.GetType()).ToArray());
            return new Traverse(_root, _type, m, arguments);
        }

        /// <summary>Selects method <paramref name="name"/> using explicit <paramref name="paramTypes"/> and optional <paramref name="arguments"/>.</summary>
        public Traverse Method(string name, Type[] paramTypes, object[] arguments = null)
        {
            if (_type == null || string.IsNullOrEmpty(name)) return new Traverse((object)null);
            var m = FindMethod(_type, name, paramTypes);
            return new Traverse(_root, _type, m, arguments);
        }

        public bool FieldExists() => _member is FieldInfo;
        public bool PropertyExists() => _member is PropertyInfo;
        public bool MethodExists() => _member is MethodInfo;
        public bool TypeExists() => _type != null;

        /// <summary>Reads the resolved field/property or invokes the resolved method, returning <c>_root</c> if no member was selected.</summary>
        public object GetValue()
        {
            try
            {
                if (_member is FieldInfo fi)
                    return SilksongMobileAPI.HarmonyBridge.FieldGetValueSafe(fi, fi.IsStatic ? null : _root);
                if (_member is PropertyInfo pi)
                    return pi.GetValue(pi.GetGetMethod(true)?.IsStatic == true ? null : _root, _params);
                if (_member is MethodInfo mi)
                    return mi.Invoke(mi.IsStatic ? null : _root, _params);
                return _root;
            }
            catch { return null; }
        }

        /// <summary>Reads the value cast to <typeparamref name="T"/>, attempting <see cref="Convert.ChangeType"/> on mismatch.</summary>
        public T GetValue<T>()
        {
            var val = GetValue();
            if (val is T t) return t;
            try { if (val != null) return (T)Convert.ChangeType(val, typeof(T)); } catch (System.Exception __apiEx_12) { SilksongMobileAPI.SilksongMobileAPIPlugin.LogApiCatch("BepInExShims", "L1600", __apiEx_12); }
            return default;
        }

        /// <summary>Invokes the selected method with explicit <paramref name="arguments"/>, or delegates to <see cref="GetValue()"/>.</summary>
        public object GetValue(params object[] arguments)
        {
            try
            {
                if (_member is MethodInfo mi)
                    return mi.Invoke(mi.IsStatic ? null : _root, arguments);
                return GetValue();
            }
            catch { return null; }
        }

        /// <summary>Invokes the selected method with <paramref name="arguments"/> and returns the result if assignable to <typeparamref name="T"/>.</summary>
        public T GetValue<T>(params object[] arguments)
        {
            var val = GetValue(arguments);
            if (val is T t) return t;
            return default;
        }

        /// <summary>Writes <paramref name="value"/> to the resolved field or property and returns <c>this</c> fluently.</summary>
        public Traverse SetValue(object value)
        {
            try
            {
                if (_member is FieldInfo fi)
                    SilksongMobileAPI.HarmonyBridge.FieldSetValueSafe(fi, fi.IsStatic ? null : _root, value);
                else if (_member is PropertyInfo pi)
                    pi.SetValue(pi.GetSetMethod(true)?.IsStatic == true ? null : _root, value, _params);
            }
            catch (System.Exception __apiEx_13) { SilksongMobileAPI.SilksongMobileAPIPlugin.LogApiCatch("BepInExShims", "L1631", __apiEx_13); }
            return this;
        }

        /// <summary>Returns the declared field, property, return, or traversed type.</summary>
        public Type GetValueType()
        {
            if (_member is FieldInfo fi) return fi.FieldType;
            if (_member is PropertyInfo pi) return pi.PropertyType;
            if (_member is MethodInfo mi) return mi.ReturnType;
            return _type;
        }

        /// <summary>Enumerates unique field names across the type and its base classes (excluding <see cref="object"/>).</summary>
        public List<string> Fields()
        {
            var result = new List<string>();
            var t = _type ?? _root?.GetType();
            if (t == null) return result;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            while (t != null && t != typeof(object))
            {
                try
                {
                    foreach (var f in t.GetFields(AllFlags | BindingFlags.DeclaredOnly))
                    {
                        if (f != null && !string.IsNullOrEmpty(f.Name) && seen.Add(f.Name))
                            result.Add(f.Name);
                    }
                }
                catch { }
                t = t.BaseType;
            }
            return result;
        }

        /// <summary>Enumerates unique property names across the type and its base classes (excluding <see cref="object"/>).</summary>
        public List<string> Properties()
        {
            var result = new List<string>();
            var t = _type ?? _root?.GetType();
            if (t == null) return result;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            while (t != null && t != typeof(object))
            {
                try
                {
                    foreach (var p in t.GetProperties(AllFlags | BindingFlags.DeclaredOnly))
                    {
                        if (p != null && !string.IsNullOrEmpty(p.Name) && seen.Add(p.Name))
                            result.Add(p.Name);
                    }
                }
                catch { }
                t = t.BaseType;
            }
            return result;
        }

        /// <summary>Enumerates unique method names across the type and its base classes (excluding <see cref="object"/>).</summary>
        public List<string> Methods()
        {
            var result = new List<string>();
            var t = _type ?? _root?.GetType();
            if (t == null) return result;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            while (t != null && t != typeof(object))
            {
                try
                {
                    foreach (var m in t.GetMethods(AllFlags | BindingFlags.DeclaredOnly))
                    {
                        if (m != null && !string.IsNullOrEmpty(m.Name) && seen.Add(m.Name))
                            result.Add(m.Name);
                    }
                }
                catch { }
                t = t.BaseType;
            }
            return result;
        }

        /// <summary>Walks base types looking for field <paramref name="name"/> or compiler-generated auto-property backing field.</summary>
        private static FieldInfo FindField(Type t, string name)
        {
            while (t != null && t != typeof(object))
            {
                var f = t.GetField(name, AllFlags) ?? t.GetField($"<{name}>k__BackingField", AllFlags);
                if (f != null) return f;
                t = t.BaseType;
            }
            return null;
        }

        /// <summary>Walks base types looking for property <paramref name="name"/>.</summary>
        private static PropertyInfo FindProperty(Type t, string name)
        {
            while (t != null && t != typeof(object))
            {
                var p = t.GetProperty(name, AllFlags);
                if (p != null) return p;
                t = t.BaseType;
            }
            return null;
        }

        /// <summary>Walks base types looking for method <paramref name="name"/> matching parameter arity when overloaded.</summary>
        private static MethodInfo FindMethod(Type t, string name, Type[] paramTypes)
        {
            while (t != null && t != typeof(object))
            {
                var methods = t.GetMethods(AllFlags).Where(m => m.Name == name).ToArray();
                if (methods.Length == 1) return methods[0];
                if (methods.Length > 1 && paramTypes != null)
                {
                    foreach (var m in methods)
                    {
                        var ps = m.GetParameters();
                        if (ps.Length == paramTypes.Length) return m;
                    }
                    return methods[0];
                }
                t = t.BaseType;
            }
            return null;
        }
    }
}

// ============================================================================
// Silksong.ModMenu.*: Silksong.ModMenu UI, screen, element, model & plugin shims
// ============================================================================
namespace Silksong.ModMenu
{
    /// <summary>Interface implemented by mods that supply a custom <c>Silksong.ModMenu</c> screen.</summary>
    public interface IModMenuCustomMenu
    {
        string ModMenuName();
        Silksong.ModMenu.Screens.AbstractMenuScreen BuildCustomMenu();
    }

    /// <summary>Plugin identity metadata shim for <c>Silksong.ModMenu</c>.</summary>
    public static class ModMenuPlugin
    {
        public const string Id = "io.github.silksong-modding.modmenu";
        public static string Name => "ModMenu";
        public static string Version => "0.8.0";
    }

    /// <summary>No-op registry shim accepting desktop ModMenu screen/element registrations on Android.</summary>
    public static class Registry
    {
        public delegate Silksong.ModMenu.Elements.SelectableElement MenuElementGenerator();
        public static void AddModMenu(string name, MenuElementGenerator generator) { }
        public static void AddModMenu(string name, Delegate generator) { }
    }
}

namespace Silksong.ModMenu.Screens
{
    /// <summary>Controls how a screen restores or forgets the last selected UI control when shown.</summary>
    public enum SelectOnShowBehaviour
    {
        AlwaysForget = 0,
        ForgetBackwards = 1,
        NeverForget = 2
    }

    /// <summary>
    /// Base stub screen for <c>Silksong.ModMenu.Screens</c> providing expected Unity UI fields,
    /// visibility manager, and lifecycle events without instantiating desktop menu prefabs.
    /// </summary>
    public abstract class AbstractMenuScreen
    {
        public GameObject Container;
        public object MenuScreen;
        public UnityEngine.UI.Text TitleText;
        public GameObject ControlsPane;
        public Silksong.ModMenu.Elements.TextButton BackButton;
        public Silksong.ModMenu.Elements.VisibilityManager visibility = new Silksong.ModMenu.Elements.VisibilityManager(true);
        public bool AllowGoBack = true;
        public SelectOnShowBehaviour SelectOnShowBehaviour;
        public event Action OnShow;
        public event Action OnGoBack;
        public event Action OnHide;

        protected AbstractMenuScreen() { }
        protected AbstractMenuScreen(Silksong.ModMenu.Elements.LocalizedText title) { }
        public virtual void UpdateLayout() { }
        public virtual void AddChild(Silksong.ModMenu.Elements.IMenuEntity child) { }
        public virtual IEnumerable<Silksong.ModMenu.Elements.IMenuEntity> AllEntities() => Array.Empty<Silksong.ModMenu.Elements.IMenuEntity>();
        public virtual void SelectOnShow(MenuScreenNavigation.NavigationType navType) { }
        protected virtual UnityEngine.UI.Selectable GetDefaultSelectableInternal() => null;
        public virtual UnityEngine.UI.Selectable GetLastSelectableOrDefault() => null;
    }

    /// <summary>Single-entity menu screen stub wrapping an <see cref="Silksong.ModMenu.Elements.INavigableMenuEntity"/>.</summary>
    public class BasicMenuScreen : AbstractMenuScreen
    {
        public Silksong.ModMenu.Elements.INavigableMenuEntity Content { get; set; }
        public Vector2 Anchor;
        public BasicMenuScreen() { }
        public BasicMenuScreen(Silksong.ModMenu.Elements.LocalizedText title, Silksong.ModMenu.Elements.INavigableMenuEntity content = null) : base(title) { Content = content; }
        public void ClearContent() { }
    }

    /// <summary>Vertical-list menu screen stub owning a <see cref="Silksong.ModMenu.Elements.VerticalGroup"/>.</summary>
    public class SimpleMenuScreen : AbstractMenuScreen
    {
        public Silksong.ModMenu.Elements.VerticalGroup Content { get; } = new Silksong.ModMenu.Elements.VerticalGroup();
        public SimpleMenuScreen() { }
        public SimpleMenuScreen(string title) { }
        public SimpleMenuScreen(Silksong.ModMenu.Elements.LocalizedText title) : base(title) { }
        public void Add(Silksong.ModMenu.Elements.MenuElement element) { }
        public void AddRange(IEnumerable<Silksong.ModMenu.Elements.MenuElement> elements) { }
    }

    /// <summary>Scrollable menu screen stub exposing <see cref="ScrollPane"/> and <see cref="Content"/>.</summary>
    public class ScrollingMenuScreen : AbstractMenuScreen
    {
        public Silksong.ModMenu.Elements.ScrollingPane ScrollPane { get; } = new Silksong.ModMenu.Elements.ScrollingPane(null);
        public Silksong.ModMenu.Elements.VerticalGroup Content { get; } = new Silksong.ModMenu.Elements.VerticalGroup();
        public ScrollingMenuScreen() { }
        public ScrollingMenuScreen(Silksong.ModMenu.Elements.LocalizedText title) : base(title) { }
        public void Add(Silksong.ModMenu.Elements.MenuElement element) { }
        public void AddRange(IEnumerable<Silksong.ModMenu.Elements.MenuElement> elements) { }
    }

    /// <summary>Multi-page menu screen stub with no-op page management helpers.</summary>
    public class PaginatedMenuScreen : AbstractMenuScreen
    {
        public int PageNumber { get; set; }
        public int PageCount { get; set; } = 1;
        public Vector2 Anchor;
        public PaginatedMenuScreen() { }
        public PaginatedMenuScreen(Silksong.ModMenu.Elements.LocalizedText title) : base(title) { }
        public void AddPage(Silksong.ModMenu.Elements.INavigableMenuEntity page) { }
        public void AddPages(IEnumerable<Silksong.ModMenu.Elements.INavigableMenuEntity> pages) { }
        public void InsertPage(int index, Silksong.ModMenu.Elements.INavigableMenuEntity page) { }
        public bool RemovePage(Silksong.ModMenu.Elements.INavigableMenuEntity page) => false;
        public void RemoveAt(int index) { }
    }

    /// <summary>Builder stub constructing empty <see cref="PaginatedMenuScreen"/> instances.</summary>
    public class PaginatedMenuScreenBuilder
    {
        public Vector2 Anchor;
        public float VerticalSpacing = 60f;
        public PaginatedMenuScreenBuilder(string title) { }
        public PaginatedMenuScreenBuilder(Silksong.ModMenu.Elements.LocalizedText title, int itemsPerPage = 8) { }
        public PaginatedMenuScreenBuilder(Silksong.ModMenu.Plugin.LocalizedText title, int itemsPerPage = 8) { }
        public void Add(Silksong.ModMenu.Elements.MenuElement element) { }
        public void AddRange(IEnumerable<Silksong.ModMenu.Elements.MenuElement> elements) { }
        public PaginatedMenuScreen Build() => new PaginatedMenuScreen();
    }

    /// <summary>Navigation history push/replace mode enum shim.</summary>
    public enum HistoryMode { None = 0, Push = 1, Add = 0, Replace = 1 }

    /// <summary>Static menu navigation controller shim tracking <see cref="CurrentModMenuScreen"/>.</summary>
    public static class MenuScreenNavigation
    {
        public enum NavigationType { Forwards = 0, Backwards = 1 }
        public static AbstractMenuScreen CurrentModMenuScreen { get; set; }
        /// <summary>Records <paramref name="screen"/> as the active mod menu screen stub.</summary>
        public static void Show(AbstractMenuScreen screen, HistoryMode mode = default) { CurrentModMenuScreen = screen; }
        public static void GoBack(int count = 1) { }
        public static void GoBackTo(AbstractMenuScreen screen) { }
        public static void GoBackWhile(Func<AbstractMenuScreen, bool> predicate) { }
        public static void CloseAll() { }
    }
}

namespace Silksong.ModMenu.Elements
{
    public enum NavigationDirection { Up = 0, Left = 1, Right = 2, Down = 3 }
    public enum ElementState { DEFAULT = 0, TRUE = 1, FALSE = 2, INVALID = 3 }
    public enum FontSizes { Small = 0, Medium = 1, Large = 2 }

    /// <summary>Font size constant shims for ModMenu text controls.</summary>
    public static class FontSizeConstants
    {
        public const int CHOICE_SMALL = 24;
        public const int CHOICE_MEDIUM = 28;
        public const int CHOICE_LARGE = 32;
        public const int DESCRIPTION_SMALL = 20;
        public const int DESCRIPTION_MEDIUM = 24;
        public const int DESCRIPTION_LARGE = 28;
        public const int LABEL_SMALL = 24;
        public const int LABEL_MEDIUM = 28;
        public const int LABEL_LARGE = 32;
        public const int SLIDER_SMALL = 24;
        public const int SLIDER_MEDIUM = 28;
        public const int SLIDER_LARGE = 32;
        public static int ChoiceSize(FontSizes sz) => 28;
        public static int DescriptionSize(FontSizes sz) => 24;
        public static int LabelSize(FontSizes sz) => 28;
        public static int SliderSize(FontSizes sz) => 28;
    }

    /// <summary>Layout spacing constant shims for ModMenu groups.</summary>
    public static class SpacingConstants
    {
        public static float HSPACE_SMALL => 20f;
        public static float HSPACE_MEDIUM => 40f;
        public static float HSPACE_LARGE => 60f;
        public static float VSPACE_SMALL => 40f;
        public static float VSPACE_MEDIUM => 60f;
        public static float VSPACE_LARGE => 80f;
        public static readonly Vector2 TOP_CENTER_ANCHOR = new Vector2(0f, 300f);
    }

    /// <summary>Color palette constant shims for ModMenu element states.</summary>
    public static class Colors
    {
        public static readonly Color DEFAULT = Color.white;
        public static readonly Color DEFAULT_LOCKED = Color.gray;
        public static readonly Color TRUE = Color.green;
        public static readonly Color TRUE_LOCKED = Color.gray;
        public static readonly Color FALSE = Color.red;
        public static readonly Color FALSE_LOCKED = Color.gray;
        public static readonly Color INVALID = Color.yellow;
        public static readonly Color INVALID_LOCKED = Color.gray;
        public static Color GetDefaultColor(ElementState state, bool locked = false) => Color.white;
        public static Color GetDefaultColor(MenuElement elem) => Color.white;
        public static Color GetDefaultColor(SelectableElement elem) => Color.white;
    }

    /// <summary>Tracks per-element visibility flags and exposes visibility change events.</summary>
    public class VisibilityManager
    {
        public bool VisibleSelf { get; set; } = true;
        public bool VisibleInHierarchy => VisibleSelf;
        public event Action<bool> OnVisibilityChanged;
        public VisibilityManager(bool visible = true) { VisibleSelf = visible; }
        public void SetParent(VisibilityManager parent) { }
        public void ClearParent() { }
    }

    /// <summary>Disposable action wrapper safely invoking <see cref="OnDispose"/> callbacks.</summary>
    public class MenuDisposable : IDisposable
    {
        public event Action OnDispose;
        public void Dispose() { try { OnDispose?.Invoke(); } catch (System.Exception __apiEx_14) { SilksongMobileAPI.SilksongMobileAPIPlugin.LogApiCatch("BepInExShims", "L1869", __apiEx_14); } }
    }

    /// <summary>Base entity interface for ModMenu layout elements and containers.</summary>
    public interface IMenuEntity
    {
        VisibilityManager Visibility { get; }
        IEnumerable<MenuElement> AllElements();
        void UpdateLayout(Vector2 anchor);
        void SetGameObjectParent(GameObject parent);
        void ClearGameObjectParent();
    }

    /// <summary>UI navigation neighbor management contract.</summary>
    public interface INavigable
    {
        void ClearNeighbors();
        void SetNeighbor(NavigationDirection dir, UnityEngine.UI.Selectable sel);
        void ClearNeighbor(NavigationDirection dir);
        bool GetSelectable(NavigationDirection dir, out UnityEngine.UI.Selectable sel);
    }

    /// <summary>Combined menu entity and UI navigation contract.</summary>
    public interface INavigableMenuEntity : IMenuEntity, INavigable
    {
        UnityEngine.UI.Selectable GetDefaultSelectable();
    }

    /// <summary>Extension property-style accessors for <see cref="IMenuEntity"/> visibility and parenting.</summary>
    public static class IMenuEntityExtensions
    {
        public static bool get_Visible(this IMenuEntity entity) => entity?.Visibility?.VisibleInHierarchy ?? true;
        public static bool get_VisibleSelf(this IMenuEntity entity) => entity?.Visibility?.VisibleSelf ?? true;
        public static void set_VisibleSelf(this IMenuEntity entity, bool value) { if (entity?.Visibility != null) entity.Visibility.VisibleSelf = value; }
        public static bool get_VisibleInHierarchy(this IMenuEntity entity) => entity?.Visibility?.VisibleInHierarchy ?? true;
        public static void SetParents(this IMenuEntity child, IMenuEntity parent, GameObject go) { }
        public static void ClearParents(this IMenuEntity child) { }
    }

    /// <summary>
    /// Text/localization wrapper supporting raw strings, <see cref="TeamCherry.Localization.LocalisedString"/>,
    /// and bidirectional conversion with <see cref="Silksong.ModMenu.Plugin.LocalizedText"/>.
    /// </summary>
    public struct LocalizedText
    {
        public string Text { get; set; }
        public TeamCherry.Localization.LocalisedString Canonical { get; set; }
        public bool IsLocalized => false;
        public string Localized => Text ?? "";
        public LocalizedText(string text) { Text = text ?? ""; Canonical = default; }
        public LocalizedText(string sheet, string key) { Text = key ?? ""; Canonical = new TeamCherry.Localization.LocalisedString(sheet ?? "", key ?? ""); }
        public static implicit operator LocalizedText(string text) => new LocalizedText(text);
        public static implicit operator LocalizedText(TeamCherry.Localization.LocalisedString ls) => new LocalizedText(ls.Sheet, ls.Key);
        public static implicit operator Silksong.ModMenu.Plugin.LocalizedText(LocalizedText lt) => new Silksong.ModMenu.Plugin.LocalizedText(lt.Text);
        public static implicit operator LocalizedText(Silksong.ModMenu.Plugin.LocalizedText lt) => new LocalizedText(lt.Text);
        public static LocalizedText Raw(string text) => new LocalizedText(text);
        public static LocalizedText Key(string key) => new LocalizedText(key);
        public static LocalizedText Key(string sheet, string key) => new LocalizedText(sheet, key);
        public static LocalizedText Key(TeamCherry.Localization.LocalisedString ls) => new LocalizedText(ls.Sheet, ls.Key);
        public override string ToString() => Text ?? "";
    }

    /// <summary>Extension accessors reading/writing <see cref="LocalizedText"/> on <see cref="UnityEngine.UI.Text"/>.</summary>
    public static class LocalizedTextExtensions
    {
        public static LocalizedText get_LocalizedText(this UnityEngine.UI.Text text) => new LocalizedText(text != null ? text.text : "");
        public static void set_LocalizedText(this UnityEngine.UI.Text text, LocalizedText value) { if (text != null) text.text = value.Text ?? ""; }
    }

    /// <summary>
    /// Base UI element shim creating a hidden persistent <see cref="GameObject"/> (<c>SilksongModMenu_ShimRoot</c>)
    /// and <see cref="RectTransform"/> so mods inspecting UI hierarchy objects never hit null references.
    /// </summary>
    public class MenuElement : IMenuEntity
    {
        public VisibilityManager Visibility { get; } = new VisibilityManager(true);
        public GameObject Container;
        public RectTransform RectTransform;
        public ElementState State { get; set; }
        public bool ApplyDefaultColors = true;
        public bool Interactable { get; set; } = true;
        public bool Hidden { get; set; }
        public string Name { get; set; }
        public event Action<ElementState> OnStateChanged;
        public event Action<bool> OnVisibilityChanged;

        // Shared inactive parent holding dummy shim GameObjects across scene transitions.
        protected static GameObject _sharedModMenuDummyRoot;
        /// <summary>Lazily creates <see cref="Container"/> and <see cref="RectTransform"/> under an inactive <c>DontDestroyOnLoad</c> root.</summary>
        protected void EnsureContainerAndRect()
        {
            try
            {
                if (Container == null)
                {
                    if (_sharedModMenuDummyRoot == null)
                    {
                        _sharedModMenuDummyRoot = new GameObject("SilksongModMenu_ShimRoot");
                        _sharedModMenuDummyRoot.SetActive(false);
                        UnityEngine.Object.DontDestroyOnLoad(_sharedModMenuDummyRoot);
                    }
                    Container = new GameObject("ModMenuElement", typeof(RectTransform));
                    Container.transform.SetParent(_sharedModMenuDummyRoot.transform, false);
                }
                if (RectTransform == null && Container != null)
                {
                    RectTransform = Container.GetComponent<RectTransform>() ?? Container.AddComponent<RectTransform>();
                }
            }
            catch { }
        }

        public MenuElement() { EnsureContainerAndRect(); }
        public MenuElement(GameObject container) { Container = container; EnsureContainerAndRect(); }
        public virtual IEnumerable<MenuElement> AllElements() => new[] { this };
        public virtual void SetMainColor(Color color) { }
        public virtual void MaybeApplyDefaultColors() { }
        public virtual void UpdateLayout(Vector2 anchor) { }
        public virtual void SetFontSizes(FontSizes sizes) { }
        public virtual void SetGameObjectParent(GameObject parent) { }
        public virtual void ClearGameObjectParent() { }
    }

    /// <summary>Selectable ModMenu element shim wrapping a <see cref="UnityEngine.UI.Selectable"/>.</summary>
    public class SelectableElement : MenuElement, INavigableMenuEntity
    {
        public UnityEngine.UI.Selectable SelectableComponent;
        public bool IsSelected => false;
        public event Action<bool> OnInteractableChanged;
        public SelectableElement() { }
        public SelectableElement(GameObject container, UnityEngine.UI.Selectable sel) : base(container) { SelectableComponent = sel; }
        public void ForceSelect() { }
        public UnityEngine.UI.Selectable GetDefaultSelectable() => SelectableComponent;
        public void ClearNeighbors() { }
        public void ClearNeighbor(NavigationDirection dir) { }
        public void SetNeighbor(NavigationDirection dir, UnityEngine.UI.Selectable sel) { }
        public bool GetSelectable(NavigationDirection dir, out UnityEngine.UI.Selectable sel) { sel = SelectableComponent; return false; }
    }

    /// <summary>Non-generic base class for ModMenu controls bound to an <see cref="Silksong.ModMenu.Models.IBaseValueModel"/>.</summary>
    public class BaseSelectableValueElement : SelectableElement
    {
        public Silksong.ModMenu.Models.IBaseValueModel RawModel { get; set; }
        public BaseSelectableValueElement() { }
        public BaseSelectableValueElement(GameObject container, UnityEngine.UI.Selectable sel) : base(container, sel) { }
    }

    /// <summary>Typed selectable element backed by <see cref="Silksong.ModMenu.Models.IValueModel{T}"/> (or local fallback field).</summary>
    public class SelectableValueElement<T> : BaseSelectableValueElement
    {
        public Silksong.ModMenu.Models.IValueModel<T> Model;
        private T _val;
        /// <summary>Gets or sets the current value, syncing <see cref="Model"/> and raising <see cref="OnValueChanged"/> safely.</summary>
        public virtual T Value
        {
            get => Model != null ? Model.Value : _val;
            set
            {
                _val = value;
                if (Model != null) Model.Value = value;
                try { OnValueChanged?.Invoke(value); } catch (System.Exception __apiEx_15) { SilksongMobileAPI.SilksongMobileAPIPlugin.LogApiCatch("BepInExShims", "L1986", __apiEx_15); }
            }
        }
        public event Action<T> OnValueChanged;
        public SelectableValueElement() { }
        public SelectableValueElement(GameObject container, UnityEngine.UI.Selectable sel, Silksong.ModMenu.Models.IValueModel<T> model) : base(container, sel) { Model = model; }
    }

    /// <summary>Static text label element shim attaching a <see cref="UnityEngine.UI.Text"/> onto <see cref="MenuElement.Container"/>.</summary>
    public class TextLabel : MenuElement
    {
        public UnityEngine.UI.Text Text;
        public TextLabel(LocalizedText text)
        {
            try
            {
                EnsureContainerAndRect();
                if (Container != null && Text == null)
                {
                    Text = Container.GetComponent<UnityEngine.UI.Text>() ?? Container.AddComponent<UnityEngine.UI.Text>();
                    Text.text = text.Text ?? "";
                }
            }
            catch { }
        }
    }

    /// <summary>Clickable button element shim exposing <see cref="OnSubmit"/> and factory helpers for screen navigation.</summary>
    public class TextButton : SelectableElement
    {
        public Action OnSubmit;
        public UnityEngine.UI.MenuButton MenuButton;
        public UnityEngine.UI.Text ButtonText;
        public UnityEngine.UI.Text DescriptionText;
        public TextButton(string label) { }
        public TextButton(LocalizedText label) { }
        public TextButton(LocalizedText label, LocalizedText description) { }
        public TextButton(Silksong.ModMenu.Screens.AbstractMenuScreen targetScreen) { }
        public TextButton(Silksong.ModMenu.Plugin.LocalizedText label) { }
        public TextButton(Silksong.ModMenu.Plugin.LocalizedText label, Silksong.ModMenu.Plugin.LocalizedText description) { }
        public static TextButton CreateGoToButton(LocalizedText label, Func<Silksong.ModMenu.Screens.AbstractMenuScreen> screenGetter) => new TextButton(label.ToString());
        public static TextButton CreateGoToButton(Silksong.ModMenu.Plugin.LocalizedText label, Func<Silksong.ModMenu.Screens.AbstractMenuScreen> screenGetter) => new TextButton(label.ToString());
    }

    /// <summary>Option-selector control shim binding an <see cref="Silksong.ModMenu.Models.IChoiceModel{T}"/>.</summary>
    public class ChoiceElement<T> : SelectableValueElement<T>
    {
        public Silksong.ModMenu.Models.IChoiceModel<T> ChoiceModel;
        public UnityEngine.UI.Text LabelText;
        public UnityEngine.UI.Text DescriptionText;
        public UnityEngine.UI.Text ChoiceText;
        public ChoiceElement(LocalizedText label, Silksong.ModMenu.Models.IChoiceModel<T> model, LocalizedText description) { ChoiceModel = model; Model = model; }
        public ChoiceElement(LocalizedText label, Silksong.ModMenu.Models.IChoiceModel<T> model) { ChoiceModel = model; Model = model; }
        public ChoiceElement(LocalizedText label, List<T> values, LocalizedText description) { }
        public ChoiceElement(LocalizedText label, List<T> values) { }
        public ChoiceElement(LocalizedText label, Silksong.ModMenu.Models.AbstractValueModel<T> model, LocalizedText description = default) { ChoiceModel = model; Model = model; }
        public ChoiceElement(Silksong.ModMenu.Plugin.LocalizedText label, Silksong.ModMenu.Models.IChoiceModel<T> model, Silksong.ModMenu.Plugin.LocalizedText description = default) { ChoiceModel = model; Model = model; }
        public ChoiceElement(Silksong.ModMenu.Plugin.LocalizedText label, Silksong.ModMenu.Models.AbstractValueModel<T> model, Silksong.ModMenu.Plugin.LocalizedText description = default) { ChoiceModel = model; Model = model; }
    }

    /// <summary>Choice element shim supporting per-value dynamic right-hand descriptions.</summary>
    public class DynamicDescriptionChoiceElement<T> : ChoiceElement<T>
    {
        public UnityEngine.UI.Text RightText;
        public DynamicDescriptionChoiceElement(LocalizedText label, Silksong.ModMenu.Models.IChoiceModel<T> model, LocalizedText desc, LocalizedText rightDesc) : base(label, model, desc) { }
        public DynamicDescriptionChoiceElement(LocalizedText label, Silksong.ModMenu.Models.IChoiceModel<T> model, LocalizedText desc, Func<T, LocalizedText> rightDescFn) : base(label, model, desc) { }
    }

    /// <summary>Numeric/discrete slider control shim.</summary>
    public class SliderElement<T> : SelectableValueElement<T>
    {
        public UnityEngine.UI.Slider Slider;
        public Silksong.ModMenu.Models.SliderModel<T> SliderModel;
        public UnityEngine.UI.Text LabelText;
        public UnityEngine.UI.Text ValueText;
        public SliderElement(LocalizedText label, Silksong.ModMenu.Models.SliderModel<T> model) { SliderModel = model; Model = model; }
        public SliderElement(LocalizedText label, Silksong.ModMenu.Models.IChoiceModel<T> model, LocalizedText description = default) { Model = model; }
    }

    /// <summary>Text input field element shim backed by <see cref="Silksong.ModMenu.Models.ITextModel{T}"/>.</summary>
    public class TextInput<T> : SelectableValueElement<T>
    {
        public Silksong.ModMenu.Models.ITextModel<T> TextModel;
        public UnityEngine.UI.Text LabelText;
        public UnityEngine.UI.Text DescriptionText;
        public UnityEngine.UI.InputField InputField;
        public event Action<string> OnTextValueChanged;
        public TextInput(LocalizedText label, Silksong.ModMenu.Models.ITextModel<T> model, LocalizedText description) { TextModel = model; Model = model; }
        public TextInput(LocalizedText label, Silksong.ModMenu.Models.ITextModel<T> model) { TextModel = model; Model = model; }
    }

    /// <summary>Hex RGB/RGBA color picker text input shim.</summary>
    public class ColorInput : TextInput<Color>
    {
        public enum InputFormat { RGB = 0, RGBA = 1 }
        public float swatchSizeMultiplier = 1f;
        public InputFormat Format { get; set; }
        public GameObject Swatch;
        public UnityEngine.UI.Image SwatchFill;
        public UnityEngine.UI.Image SwatchOutline;
        public GameObject InvalidValueIndicator;
        public ColorInput(LocalizedText label) : base(label, null) { }
        public ColorInput(LocalizedText label, LocalizedText description) : base(label, null, description) { }
        public static char HexValidation(string text, int charIndex, char addedChar) => addedChar;
    }

    /// <summary>Single <see cref="KeyCode"/> binding control shim.</summary>
    public class KeyBindElement : SelectableValueElement<KeyCode>
    {
        public UnityEngine.UI.Text LabelText;
        public UnityEngine.UI.Text KeyBindText;
        public UnityEngine.UI.Image KeyBindImage;
        public KeyBindElement(LocalizedText label, Silksong.ModMenu.Models.IValueModel<KeyCode> model) { Model = model; }
        public KeyBindElement(LocalizedText label) : this(label, new Silksong.ModMenu.Models.ValueModel<KeyCode>(KeyCode.None)) { }
    }

    /// <summary>Composite <see cref="KeyboardShortcut"/> binding control shim.</summary>
    public class KeyboardShortcutElement : SelectableValueElement<KeyboardShortcut>
    {
        public UnityEngine.UI.Text LabelText;
        public KeyboardShortcutElement(LocalizedText label, Silksong.ModMenu.Models.IValueModel<KeyboardShortcut> model) { Model = model; }
        public KeyboardShortcutElement(LocalizedText label) : this(label, new Silksong.ModMenu.Models.ValueModel<KeyboardShortcut>(KeyboardShortcut.Empty)) { }
    }

    /// <summary>Base no-op layout group container implementing <see cref="INavigableMenuEntity"/>.</summary>
    public abstract class AbstractGroup : INavigableMenuEntity
    {
        public VisibilityManager Visibility { get; } = new VisibilityManager(true);
        public virtual IEnumerable<IMenuEntity> AllEntities() => Array.Empty<IMenuEntity>();
        public virtual IEnumerable<MenuElement> AllElements() => Array.Empty<MenuElement>();
        public virtual bool Contains(IMenuEntity entity) => false;
        public virtual void AddChild(IMenuEntity entity) { }
        public virtual void Clear() { }
        public virtual IEnumerable<INavigable> GetNavigables(NavigationDirection dir) => Array.Empty<INavigable>();
        public virtual void ClearNeighbor(NavigationDirection dir) { }
        public virtual void ClearNeighbors() { }
        public virtual UnityEngine.UI.Selectable GetDefaultSelectable() => null;
        public virtual bool GetSelectable(NavigationDirection dir, out UnityEngine.UI.Selectable sel) { sel = null; return false; }
        public virtual void SetGameObjectParent(GameObject parent) { }
        public virtual void ClearGameObjectParent() { }
        public virtual void SetNeighbor(NavigationDirection dir, UnityEngine.UI.Selectable sel) { }
        public virtual void UpdateLayout(Vector2 anchor) { }
    }

    /// <summary>Vertical stack container stub.</summary>
    public class VerticalGroup : AbstractGroup
    {
        public float VerticalSpacing = 60f;
        public bool HideInactiveElements = true;
        public void Add(IMenuEntity entity) { }
        public void AddRange(IEnumerable<IMenuEntity> entities) { }
        public void Insert(int index, IMenuEntity entity) { }
        public bool Remove(IMenuEntity entity) => false;
        public void RemoveAt(int index) { }
    }

    /// <summary>Two-dimensional grid layout container stub.</summary>
    public class GridGroup : AbstractGroup
    {
        public int Columns = 2;
        public int Rows => 1;
        public float HorizontalSpacing = 40f;
        public float VerticalSpacing = 40f;
        public bool WrapHorizontal;
        public GridGroup(int columns = 2) { Columns = columns; }
        public bool TryGetCell(IMenuEntity entity, out int row, out int col) { row = 0; col = 0; return false; }
        public bool TryGetEntity(int row, int col, out IMenuEntity entity) { entity = null; return false; }
        public void Add(IMenuEntity entity) { }
        public void AddAt(int row, int col, IMenuEntity entity) { }
        public bool Remove(IMenuEntity entity) => false;
        public bool RemoveAt(int row, int col) => false;
    }

    /// <summary>Absolute-offset free-positioning container stub.</summary>
    public class FreeGroup : AbstractGroup
    {
        public int Count => 0;
        public bool TryGetOffset(IMenuEntity entity, out Vector2 offset) { offset = Vector2.zero; return false; }
        public void Add(IMenuEntity entity, Vector2 offset) { }
        public void Update(IMenuEntity entity, Vector2 offset) { }
        public bool Remove(IMenuEntity entity) => false;
    }

    /// <summary>Scrollable viewport wrapper stub implementing <see cref="INavigableMenuEntity"/>.</summary>
    public class ScrollingPane : INavigableMenuEntity
    {
        public enum ScrollAxes { Vertical = 0, Horizontal = 1, Both = 2 }
        public VisibilityManager Visibility { get; } = new VisibilityManager(true);
        public INavigableMenuEntity Content { get; set; }
        public UnityEngine.UI.ScrollRect scrollRect;
        public GameObject scrollPane;
        public GameObject contentPane;
        public Vector2 ViewportSize { get; set; }
        public ScrollAxes Axes { get; set; }
        public float SmoothScrollTime { get; set; } = 0.1f;
        public ScrollingPane(INavigableMenuEntity content) { Content = content; }
        public void ScrollTo(MenuElement element, bool immediate = false) { }
        public void ScrollTo(int index, bool immediate = false) { }
        public void QueueContentResize() { }
        public void UpdateLayout(Vector2 anchor) { }
        public void SetGameObjectParent(GameObject parent) { }
        public void ClearGameObjectParent() { }
        public UnityEngine.UI.Selectable GetDefaultSelectable() => null;
        public IEnumerable<MenuElement> AllElements() => Array.Empty<MenuElement>();
        public void ClearNeighbors() { }
        public void SetNeighbor(NavigationDirection dir, UnityEngine.UI.Selectable sel) { }
        public void ClearNeighbor(NavigationDirection dir) { }
        public bool GetSelectable(NavigationDirection dir, out UnityEngine.UI.Selectable sel) { sel = null; return false; }
    }
}

namespace Silksong.ModMenu.Models
{
    public delegate string IndexedToString<T>(int index, T val);

    public interface IDisplayable
    {
        string DisplayString();
    }

    public interface IBaseValueModel
    {
        event Action<object> OnRawValueChanged;
        object GetRawValue();
        void SetRawValue(object val);
        object RawValue { get; set; }
    }

    public interface IValueModel<T> : IBaseValueModel
    {
        event Action<T> OnValueChanged;
        T GetValue();
        void SetValue(T val);
        T Value { get; set; }
    }

    public interface IBaseChoiceModel : IBaseValueModel, IDisplayable
    {
        void MoveLeft();
        void MoveRight();
    }

    public interface IChoiceModel<T> : IValueModel<T>, IBaseChoiceModel
    {
    }

    public interface ITextModel<T> : IValueModel<T>, IDisplayable
    {
        bool IsTextValid { get; }
        event Action<string> OnTextValueChanged;
        string GetTextValue();
        void SetTextValue(string text);
        string TextValue { get; set; }
    }

    /// <summary>Attribute overriding a config member's display label in ModMenu.</summary>
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
    public class ModMenuNameAttribute : Attribute
    {
        public string CustomName { get; }
        public ModMenuNameAttribute(string name) { CustomName = name; }
    }

    /// <summary>Attribute excluding a field or property from automatic ModMenu UI generation.</summary>
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
    public class ModMenuIgnoreAttribute : Attribute { }

    /// <summary>Attribute attaching a localization sheet/key description to a ModMenu option.</summary>
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
    public class LocalizedDescriptionAttribute : Attribute
    {
        public string SheetTitle { get; }
        public string Key { get; }
        public LocalizedDescriptionAttribute(string sheetTitle, string key) { SheetTitle = sheetTitle; Key = key; }
    }

    /// <summary>
    /// Base observable data model storing <see cref="_value"/> and implementing choice and text model interfaces
    /// with exception-guarded change events.
    /// </summary>
    public abstract class AbstractValueModel<T> : IChoiceModel<T>, ITextModel<T>
    {
        protected T _value;
        protected AbstractValueModel() { }
        protected AbstractValueModel(T initial) { _value = initial; }
        public event Action<T> OnValueChanged;
        public event Action<object> OnRawValueChanged;
        public event Action<string> OnTextValueChanged;
        /// <summary>Safely notifies both typed and untyped value-changed listeners.</summary>
        protected void InvokeOnValueChanged()
        {
            try { OnValueChanged?.Invoke(_value); } catch (System.Exception __apiEx_16) { SilksongMobileAPI.SilksongMobileAPIPlugin.LogApiCatch("BepInExShims", "L2243", __apiEx_16); }
            try { OnRawValueChanged?.Invoke(_value); } catch (System.Exception __apiEx_17) { SilksongMobileAPI.SilksongMobileAPIPlugin.LogApiCatch("BepInExShims", "L2244", __apiEx_17); }
        }
        public virtual T GetValue() => _value;
        public virtual void SetValue(T val) { _value = val; InvokeOnValueChanged(); }
        public virtual T Value
        {
            get => GetValue();
            set => SetValue(value);
        }
        public object GetRawValue() => _value;
        public void SetRawValue(object val) { if (val is T tv) SetValue(tv); }
        public object RawValue { get => GetRawValue(); set => SetRawValue(value); }
        public virtual string DisplayString() => _value != null ? _value.ToString() : "";
        public virtual void MoveLeft() { }
        public virtual void MoveRight() { }
        public virtual bool IsTextValid => true;
        public virtual string GetTextValue() => DisplayString();
        public virtual void SetTextValue(string text) { try { OnTextValueChanged?.Invoke(text); } catch (System.Exception __apiEx_18) { SilksongMobileAPI.SilksongMobileAPIPlugin.LogApiCatch("BepInExShims", "L2261", __apiEx_18); } }
        public string TextValue { get => GetTextValue(); set => SetTextValue(value); }
    }

    /// <summary>Concrete observable model storing a value of type <typeparamref name="T"/>.</summary>
    public class ValueModel<T> : AbstractValueModel<T>
    {
        public ValueModel() { }
        public ValueModel(T val) : base(val) { }
    }

    /// <summary>Integer bounded choice model shim.</summary>
    public class IntRangeChoiceModel : AbstractValueModel<int>
    {
        public int Minimum { get; set; }
        public int Maximum { get; set; }
        public bool Circular;
        public IndexedToString<int> DisplayFn;
        public Action<int, Silksong.ModMenu.Elements.ChoiceElement<int>> ValueDisplayInterceptor { get; set; }
        public IntRangeChoiceModel(int min, int max, int defaultValue = 0) : base(defaultValue) { Minimum = min; Maximum = max; }
        public void ResetParams(int min, int max, int val) { Minimum = min; Maximum = max; Value = val; }
    }

    /// <summary>Stepped float choice model shim.</summary>
    public class FloatStepChoiceModel : AbstractValueModel<float>
    {
        public FloatStepChoiceModel(float min, float max, int steps) : base(min) { }
    }

    /// <summary>Float range choice model shim.</summary>
    public class FloatRangeChoiceModel : AbstractValueModel<float>
    {
        public FloatRangeChoiceModel(float min, float max, float defaultValue = 0f) : base(defaultValue) { }
    }

    /// <summary>Boolean toggle choice model shim.</summary>
    public class BoolChoiceModel : AbstractValueModel<bool>
    {
        public BoolChoiceModel(bool defaultValue = false) : base(defaultValue) { }
    }

    /// <summary>Discrete list-backed choice model shim.</summary>
    public class ListChoiceModel<T> : AbstractValueModel<T>
    {
        public IReadOnlyList<T> Values { get; private set; }
        public int Count => Values != null ? Values.Count : 0;
        public bool Circular;
        public int Index { get; set; }
        public IndexedToString<T> DisplayFn;
        public ListChoiceModel(List<T> items) : base(items != null && items.Count > 0 ? items[0] : default) { Values = items ?? new List<T>(); }
        public ListChoiceModel(IList<T> items, T defaultVal = default) : base(defaultVal) { Values = items != null ? new List<T>(items) : new List<T>(); }
        public void UpdateValues(List<T> items, int index = 0) { Values = items ?? new List<T>(); Index = index; }
        public void UpdateValues(IList<T> items, int index = 0) { Values = items != null ? new List<T>(items) : new List<T>(); Index = index; }
        public static string DefaultDisplayString(int idx, T val) => val != null ? val.ToString() : "";
    }

    /// <summary>Factory helpers creating <see cref="ListChoiceModel{T}"/> shims for booleans, enums, and value lists.</summary>
    public static class ChoiceModels
    {
        public static ListChoiceModel<bool> ForBool(string falseText, string trueText) => new ListChoiceModel<bool>(new List<bool> { false, true });
        public static ListChoiceModel<bool> ForBool() => new ListChoiceModel<bool>(new List<bool> { false, true });
        public static bool TryForEnum<T>(Type enumType, out ListChoiceModel<T> model) { model = new ListChoiceModel<T>(new List<T>()); return true; }
        public static bool TryForEnum<T>(out ListChoiceModel<T> model) { model = new ListChoiceModel<T>(new List<T>()); return true; }
        public static ListChoiceModel<T> ForEnum<T>() => new ListChoiceModel<T>(new List<T>());
        public static ListChoiceModel<T> ForNamedValues<T>(IEnumerable<ValueTuple<T, string>> items) => new ListChoiceModel<T>(new List<T>());
        public static ListChoiceModel<T> ForLocalizedValues<T>(IEnumerable<ValueTuple<T, Silksong.ModMenu.Elements.LocalizedText>> items) => new ListChoiceModel<T>(new List<T>());
        public static ListChoiceModel<T> ForValues<T>(List<T> items) => new ListChoiceModel<T>(items);
    }

    /// <summary>Base index-mapped slider model shim.</summary>
    public abstract class SliderModel<T> : AbstractValueModel<T>
    {
        public int MinimumIndex;
        public int MaximumIndex;
        public int Index { get; set; }
        public IndexedToString<T> DisplayFn;
        protected SliderModel(int minIdx, int maxIdx) { MinimumIndex = minIdx; MaximumIndex = maxIdx; }
        public virtual T GetValue(int index) => Value;
        public virtual bool GetIndex(T val, out int index) { index = 0; return true; }
        public static string DefaultDisplayString(int idx, T val) => val != null ? val.ToString() : "";
    }

    /// <summary>Integer range slider model shim.</summary>
    public class IntSliderModel : SliderModel<int>
    {
        public IntSliderModel(int min, int max) : base(min, max) { Value = min; }
    }

    /// <summary>Linearly interpolated float slider model shim.</summary>
    public class LinearFloatSliderModel : SliderModel<float>
    {
        public float MinimumValue;
        public float MaximumValue;
        public int Ticks;
        public LinearFloatSliderModel(float min, float max, int ticks = 100) : base(0, ticks) { MinimumValue = min; MaximumValue = max; Ticks = ticks; Value = min; }
        public static string DefaultDisplayString(int idx, float val) => val.ToString("F2");
    }

    /// <summary>List-indexed discrete slider model shim.</summary>
    public class ListSliderModel<T> : SliderModel<T>
    {
        public ListSliderModel(List<T> items) : base(0, items != null ? Math.Max(0, items.Count - 1) : 0) { }
    }

    /// <summary>Factory helpers creating ModMenu slider model shims.</summary>
    public static class SliderModels
    {
        public static LinearFloatSliderModel ForFloats(float min, float max, int ticks = 100) => new LinearFloatSliderModel(min, max, ticks);
        public static IntSliderModel ForInts(int min, int max) => new IntSliderModel(min, max);
        public static ListSliderModel<T> ForNamedValues<T>(IEnumerable<ValueTuple<T, string>> items) => new ListSliderModel<T>(new List<T>());
        public static ListSliderModel<T> ForValues<T>(List<T> items) => new ListSliderModel<T>(items);
    }

    /// <summary>
    /// Bidirectional string-parsed value model validating text input via <see cref="Parse"/>/<see cref="Unparse"/>
    /// delegates and an optional <see cref="ConstraintFn"/> predicate.
    /// </summary>
    public class ParserTextModel<T> : AbstractValueModel<T>
    {
        public delegate bool Parse(string text, out T val);
        public delegate bool Unparse(T value, out string text);
        private readonly Parse _parse;
        private readonly Unparse _unparse;
        private string _lastText = "";
        private bool _isTextValid = true;
        public Func<T, bool> ConstraintFn = (T _) => true;
        public ParserTextModel() { }
        public ParserTextModel(Parse parseFn, Unparse unparseFn, T initial = default) : base(initial)
        {
            _parse = parseFn;
            _unparse = unparseFn;
            if (_unparse != null && _unparse(initial, out string text))
                _lastText = text ?? "";
            else
                _lastText = initial != null ? initial.ToString() : "";
        }
        public override bool IsTextValid => _isTextValid;
        public override string GetTextValue() => _lastText ?? base.GetTextValue();
        /// <summary>Updates typed value and formatted text if <see cref="ConstraintFn"/> accepts <paramref name="val"/>.</summary>
        public override void SetValue(T val)
        {
            if (ConstraintFn != null && !ConstraintFn(val)) return;
            if (_unparse != null && _unparse(val, out string text))
                _lastText = text ?? "";
            else
                _lastText = val != null ? val.ToString() : "";
            _isTextValid = true;
            base.SetValue(val);
        }
        /// <summary>Parses <paramref name="text"/>, updates the typed value when valid/allowed, and emits <c>OnTextValueChanged</c>.</summary>
        public override void SetTextValue(string text)
        {
            _lastText = text ?? "";
            if (_parse != null && _parse(_lastText, out T parsed) && (ConstraintFn == null || ConstraintFn(parsed)))
            {
                _isTextValid = true;
                base.SetValue(parsed);
            }
            else
            {
                _isTextValid = false;
            }
            base.SetTextValue(_lastText);
        }
    }

    /// <summary>Factory stubs creating <see cref="ParserTextModel{T}"/> instances for primitive and hex-color types.</summary>
    public static class TextModels
    {
        public static ParserTextModel<string> ForStrings() => new ParserTextModel<string>();
        public static ParserTextModel<sbyte> ForSignedBytes() => new ParserTextModel<sbyte>();
        public static ParserTextModel<sbyte> ForSignedBytes(sbyte min, sbyte max) => new ParserTextModel<sbyte>();
        public static ParserTextModel<byte> ForBytes() => new ParserTextModel<byte>();
        public static ParserTextModel<byte> ForBytes(byte min, byte max) => new ParserTextModel<byte>();
        public static ParserTextModel<short> ForShorts() => new ParserTextModel<short>();
        public static ParserTextModel<short> ForShorts(short min, short max) => new ParserTextModel<short>();
        public static ParserTextModel<ushort> ForUnsignedShorts() => new ParserTextModel<ushort>();
        public static ParserTextModel<ushort> ForUnsignedShorts(ushort min, ushort max) => new ParserTextModel<ushort>();
        public static ParserTextModel<int> ForIntegers() => new ParserTextModel<int>();
        public static ParserTextModel<int> ForIntegers(int min, int max) => new ParserTextModel<int>();
        public static ParserTextModel<uint> ForUnsignedIntegers() => new ParserTextModel<uint>();
        public static ParserTextModel<uint> ForUnsignedIntegers(uint min, uint max) => new ParserTextModel<uint>();
        public static ParserTextModel<long> ForLongs() => new ParserTextModel<long>();
        public static ParserTextModel<long> ForLongs(long min, long max) => new ParserTextModel<long>();
        public static ParserTextModel<ulong> ForUnsignedLongs() => new ParserTextModel<ulong>();
        public static ParserTextModel<ulong> ForUnsignedLongs(ulong min, ulong max) => new ParserTextModel<ulong>();
        public static ParserTextModel<float> ForFloats() => new ParserTextModel<float>();
        public static ParserTextModel<float> ForFloats(float min, float max) => new ParserTextModel<float>();
        public static ParserTextModel<double> ForDoubles() => new ParserTextModel<double>();
        public static ParserTextModel<double> ForDoubles(double min, double max) => new ParserTextModel<double>();
        public static ParserTextModel<Color> ForHexColors() => new ParserTextModel<Color>();
    }
}

namespace Silksong.ModMenu.Plugin
{
    /// <summary>Base plugin integration interface for <c>Silksong.ModMenu</c>.</summary>
    public interface IModMenuInterface
    {
        string ModMenuName();
    }

    /// <summary>Plugin interface providing a custom <see cref="Silksong.ModMenu.Screens.AbstractMenuScreen"/>.</summary>
    public interface IModMenuCustomMenu : IModMenuInterface
    {
        Silksong.ModMenu.Screens.AbstractMenuScreen BuildCustomMenu();
    }

    /// <summary>Plugin interface providing a single custom <see cref="Silksong.ModMenu.Elements.SelectableElement"/>.</summary>
    public interface IModMenuCustomElement : IModMenuInterface
    {
        Silksong.ModMenu.Elements.SelectableElement BuildCustomElement();
    }

    /// <summary>Plugin interface configuring subgroup nesting thresholds.</summary>
    public interface IModMenuNestedMenu : IModMenuInterface
    {
        int MinSubgroupSize();
    }

    /// <summary>Plugin interface exposing an enable/disable toggle directly in ModMenu.</summary>
    public interface IModMenuToggle : IModMenuInterface
    {
        bool ModMenuGetEnabled();
        void ModMenuSetEnabled(bool enabled);
        Silksong.ModMenu.Elements.LocalizedText ModMenuDescription();
    }

    /// <summary>Plugin-namespace localized text wrapper implicitly convertible to/from <see cref="Silksong.ModMenu.Elements.LocalizedText"/>.</summary>
    public struct LocalizedText
    {
        public string Text;
        public LocalizedText(string text) { Text = text ?? ""; }
        public static implicit operator LocalizedText(string text) => new LocalizedText(text);
        public static implicit operator Silksong.ModMenu.Elements.LocalizedText(LocalizedText lt) => new Silksong.ModMenu.Elements.LocalizedText(lt.Text);
        public static implicit operator LocalizedText(Silksong.ModMenu.Elements.LocalizedText lt) => new LocalizedText(lt.Text);
        public static LocalizedText Raw(string text) => new LocalizedText(text);
        public override string ToString() => Text ?? "";
    }

    /// <summary>Config subgroup hierarchy descriptor stub.</summary>
    public class ConfigEntrySubgroup
    {
        public List<Silksong.ModMenu.Elements.LocalizedText> Subgroups = new List<Silksong.ModMenu.Elements.LocalizedText>();
        public ConfigEntrySubgroup(IEnumerable<Silksong.ModMenu.Elements.LocalizedText> subgroups) { }
        public ConfigEntrySubgroup(Silksong.ModMenu.Elements.LocalizedText first, params Silksong.ModMenu.Elements.LocalizedText[] rest) { }
    }

    /// <summary>
    /// Converts BepInEx <see cref="ConfigEntryBase"/> entries into ModMenu UI elements via registered generators
    /// or dummy fallback controls.
    /// </summary>
    public class ConfigEntryFactory
    {
        public delegate bool MenuElementGenerator(ConfigEntryBase entry, out Silksong.ModMenu.Elements.MenuElement element);
        public List<MenuElementGenerator> Generators = new List<MenuElementGenerator>();
        public bool GenerateSubgroups = true;
        public int MinSubgroupSize = 3;

        public static void AddDefaultGenerator(MenuElementGenerator generator) { }

        /// <summary>Runs registered <see cref="Generators"/> until one produces an element, or returns a fallback <see cref="Silksong.ModMenu.Elements.SelectableElement"/>.</summary>
        public virtual bool GenerateMenuElement(ConfigEntryBase entry, out Silksong.ModMenu.Elements.MenuElement element)
        {
            if (Generators != null)
            {
                foreach (var g in Generators)
                {
                    if (g != null && g(entry, out element))
                        return true;
                }
            }
            element = new Silksong.ModMenu.Elements.SelectableElement();
            return true;
        }

        /// <summary>Creates a fallback <see cref="Silksong.ModMenu.Elements.TextButton"/> for a plugin config menu.</summary>
        public bool GenerateEntryButton(Silksong.ModMenu.Elements.LocalizedText label, BaseUnityPlugin plugin, out Silksong.ModMenu.Elements.SelectableElement button)
        {
            button = new Silksong.ModMenu.Elements.TextButton(label);
            return true;
        }

        /// <summary>Creates a fallback <see cref="Silksong.ModMenu.Screens.PaginatedMenuScreen"/> and entry button for a <see cref="ConfigFile"/>.</summary>
        public bool GenerateEntryButton(Silksong.ModMenu.Elements.LocalizedText label, ConfigFile cfg, out Silksong.ModMenu.Screens.AbstractMenuScreen screen, out Silksong.ModMenu.Elements.SelectableElement button)
        {
            screen = new Silksong.ModMenu.Screens.PaginatedMenuScreen(label);
            button = new Silksong.ModMenu.Elements.TextButton(label);
            return true;
        }

        /// <summary>Creates a dummy <see cref="Silksong.ModMenu.Elements.SelectableElement"/> for a config entry.</summary>
        public static bool TryCreateMenuElement(ConfigEntryBase entry, out Silksong.ModMenu.Elements.SelectableElement element)
        {
            element = new Silksong.ModMenu.Elements.SelectableElement();
            return true;
        }
    }

    /// <summary>Factory helpers producing stub <see cref="ConfigEntryFactory.MenuElementGenerator"/> delegates.</summary>
    public static class MenuElementGenerators
    {
        public static ConfigEntryFactory.MenuElementGenerator CreateRightDescGenerator(bool allowAll = true) =>
            (ConfigEntryBase entry, out Silksong.ModMenu.Elements.MenuElement elem) => { elem = new Silksong.ModMenu.Elements.SelectableElement(); return true; };

        public static ConfigEntryFactory.MenuElementGenerator CreateIntSliderGenerator() =>
            (ConfigEntryBase entry, out Silksong.ModMenu.Elements.MenuElement elem) => { elem = new Silksong.ModMenu.Elements.SelectableElement(); return true; };
    }

    /// <summary>Extension shims extracting labels/descriptions from <see cref="ConfigEntryBase"/> and stubbing synchronization.</summary>
    public static class ConfigEntryFactoryExtensions
    {
        public static Silksong.ModMenu.Elements.LocalizedText LabelName(this ConfigEntryBase entry) => new Silksong.ModMenu.Elements.LocalizedText(entry?.Definition?.Key ?? "");
        public static Silksong.ModMenu.Elements.LocalizedText DescriptionLine(this ConfigEntryBase entry) => new Silksong.ModMenu.Elements.LocalizedText(entry?.Description?.Description ?? "");
        public static void SynchronizeRawWith(this Silksong.ModMenu.Elements.BaseSelectableValueElement elem, ConfigEntryBase entry) { }
        public static void SynchronizeWith<T>(this Silksong.ModMenu.Elements.SelectableValueElement<T> elem, ConfigEntry<T> entry) { }
    }

    /// <summary>BepInEx <see cref="AcceptableValueBase"/> shim marking RGB <see cref="Color"/> config entries.</summary>
    public class RGBColorValues : AcceptableValueBase
    {
        public RGBColorValues() : base(typeof(Color)) { }
        public override object Clamp(object value) => value;
        public override bool IsValid(object value) => true;
        public override string ToDescriptionString() => "# RGB Color";
    }
}

// ============================================================================
// MonoMod.RuntimeDetour & MonoMod.Cil: Detour & CIL stub shims
// ============================================================================
namespace MonoMod.RuntimeDetour
{
    /// <summary>Configuration struct passed to MonoMod <see cref="Hook"/> and <see cref="ILHook"/> constructors.</summary>
    public struct HookConfig
    {
        public bool ManualApply;
        public int Priority;
        public string ID;
    }

    /// <summary>Configuration struct passed to MonoMod <see cref="Detour"/> constructors.</summary>
    public struct DetourConfig
    {
        public bool ManualApply;
        public int Priority;
        public string ID;
    }

    /// <summary>Lifecycle contract implemented by MonoMod runtime detour types.</summary>
    public interface IDetour : IDisposable
    {
        bool IsValid { get; }
        bool IsApplied { get; }
        void Apply();
        void Undo();
        void Free();
        MethodBase GenerateTrampoline(MethodBase signature = null);
        T GenerateTrampoline<T>() where T : Delegate;
    }

    /// <summary>
    /// Shims <c>MonoMod.RuntimeDetour.Hook</c> by forwarding hook targets and delegates into
    /// <see cref="SilksongMobileAPI.HarmonyBridge.RegisterMonoModHook"/> on construction.
    /// </summary>
    public class Hook : IDetour
    {
        public bool IsValid => true;
        public bool IsApplied { get; private set; } = true;
        /// <summary>Registers a static/method detour from <paramref name="from"/> to <paramref name="to"/>.</summary>
        public Hook(MethodBase from, MethodInfo to)
        {
            SilksongMobileAPI.HarmonyBridge.RegisterMonoModHook(from, to, null);
        }
        /// <summary>Registers a delegate detour from <paramref name="from"/> to <paramref name="to"/> (preserving bound target).</summary>
        public Hook(MethodBase from, Delegate to)
        {
            SilksongMobileAPI.HarmonyBridge.RegisterMonoModHook(from, to?.Method, to?.Target);
        }
        /// <summary>Registers an instance-bound method detour with explicit <paramref name="target"/>.</summary>
        public Hook(MethodBase from, MethodInfo to, object target)
        {
            SilksongMobileAPI.HarmonyBridge.RegisterMonoModHook(from, to, target);
        }
        /// <summary>Registers a method detour accepting a <see cref="HookConfig"/> by ref.</summary>
        public Hook(MethodBase from, MethodInfo to, ref HookConfig config)
        {
            SilksongMobileAPI.HarmonyBridge.RegisterMonoModHook(from, to, null);
        }
        /// <summary>Registers a delegate detour accepting a <see cref="HookConfig"/> by ref.</summary>
        public Hook(MethodBase from, Delegate to, ref HookConfig config)
        {
            SilksongMobileAPI.HarmonyBridge.RegisterMonoModHook(from, to?.Method, to?.Target);
        }
        /// <summary>Registers a method detour accepting a <see cref="HookConfig"/> by value.</summary>
        public Hook(MethodBase from, MethodInfo to, HookConfig config)
        {
            SilksongMobileAPI.HarmonyBridge.RegisterMonoModHook(from, to, null);
        }
        /// <summary>Registers a delegate detour accepting a <see cref="HookConfig"/> by value.</summary>
        public Hook(MethodBase from, Delegate to, HookConfig config)
        {
            SilksongMobileAPI.HarmonyBridge.RegisterMonoModHook(from, to?.Method, to?.Target);
        }
        public void Apply() { IsApplied = true; }
        public void Undo() { IsApplied = false; }
        public void Free() { IsApplied = false; }
        public void Dispose() { IsApplied = false; }
        public MethodBase GenerateTrampoline(MethodBase signature = null) => null;
        public T GenerateTrampoline<T>() where T : Delegate => null;
    }

    /// <summary>
    /// Shims <c>MonoMod.RuntimeDetour.ILHook</c> by forwarding IL hook requests into
    /// <see cref="SilksongMobileAPI.HarmonyBridge.RegisterMonoModILHook"/> on construction.
    /// </summary>
    public class ILHook : IDetour
    {
        public bool IsValid => true;
        public bool IsApplied { get; private set; } = true;
        /// <summary>Registers an IL manipulator hook for <paramref name="from"/>.</summary>
        public ILHook(MethodBase from, MonoMod.Cil.ILContext.Manipulator manipulator)
        {
            SilksongMobileAPI.HarmonyBridge.RegisterMonoModILHook(from, manipulator);
        }
        /// <summary>Registers an IL manipulator hook with <see cref="HookConfig"/> by ref.</summary>
        public ILHook(MethodBase from, MonoMod.Cil.ILContext.Manipulator manipulator, ref HookConfig config)
        {
            SilksongMobileAPI.HarmonyBridge.RegisterMonoModILHook(from, manipulator);
        }
        /// <summary>Registers an IL manipulator hook with <see cref="HookConfig"/> by value.</summary>
        public ILHook(MethodBase from, MonoMod.Cil.ILContext.Manipulator manipulator, HookConfig config)
        {
            SilksongMobileAPI.HarmonyBridge.RegisterMonoModILHook(from, manipulator);
        }
        public void Apply() { IsApplied = true; }
        public void Undo() { IsApplied = false; }
        public void Free() { IsApplied = false; }
        public void Dispose() { IsApplied = false; }
        public MethodBase GenerateTrampoline(MethodBase signature = null) => null;
        public T GenerateTrampoline<T>() where T : Delegate => null;
    }

    /// <summary>No-op <c>MonoMod.RuntimeDetour.Detour</c> stub implementing <see cref="IDetour"/>.</summary>
    public class Detour : IDetour
    {
        public bool IsValid => true;
        public bool IsApplied { get; private set; } = true;
        public Detour(MethodBase from, MethodBase to) { }
        public Detour(MethodBase from, Delegate to) { }
        public void Apply() { IsApplied = true; }
        public void Undo() { IsApplied = false; }
        public void Free() { IsApplied = false; }
        public void Dispose() { IsApplied = false; }
        public MethodBase GenerateTrampoline(MethodBase signature = null) => null;
        public T GenerateTrampoline<T>() where T : Delegate => null;
    }
}

namespace MonoMod.Cil
{
    /// <summary>Cursor positioning directive enum mirroring <c>MonoMod.Cil.MoveType</c>.</summary>
    public enum MoveType
    {
        Before = 0,
        AfterLabels = 1,
        After = 2
    }

    /// <summary>Stub branch label target used by <see cref="ILCursor"/> and <see cref="ILPatternMatchingExt"/>.</summary>
    public sealed class ILLabel
    {
        public object Target { get; set; }
    }

    /// <summary>Stub IL editing context holding target <see cref="Method"/> metadata and an empty instruction list.</summary>
    public class ILContext
    {
        public delegate void Manipulator(ILContext il);
        public MethodBase Method { get; set; }
        public IList Instructions { get; } = new ArrayList();
        public ILContext(MethodBase method) { Method = method; }
        /// <summary>No-op manipulator invocation stub (runtime IL rewriting is unsupported under IL2CPP).</summary>
        public void Invoke(Manipulator manip) { }
    }

    /// <summary>Fluent no-op <c>ILCursor</c> stub so mods referencing MonoMod.Cil cursor APIs load cleanly.</summary>
    public class ILCursor
    {
        public ILContext Context { get; }
        public int Index { get; set; }
        public object Next { get; set; }
        public object Prev { get; set; }

        /// <summary>Initializes a stub cursor wrapping <paramref name="context"/> (or a dummy context if null).</summary>
        public ILCursor(ILContext context)
        {
            Context = context ?? new ILContext(null);
        }

        public bool TryGotoNext(params Func<object, bool>[] predicates) => false;
        public bool TryGotoNext(MoveType moveType, params Func<object, bool>[] predicates) => false;
        public bool TryGotoPrev(params Func<object, bool>[] predicates) => false;
        public bool TryGotoPrev(MoveType moveType, params Func<object, bool>[] predicates) => false;
        public ILCursor GotoNext(params Func<object, bool>[] predicates) => this;
        public ILCursor GotoNext(MoveType moveType, params Func<object, bool>[] predicates) => this;
        public int EmitDelegate<T>(T cb) where T : Delegate => 0;
        public ILCursor Emit(object opcode, object operand = null) => this;
        public ILCursor Emit(object opcode) => this;
        public ILCursor Remove() => this;
        public ILCursor RemoveRange(int num) => this;
        public ILLabel MarkLabel() => new ILLabel();
        public ILLabel DefineLabel() => new ILLabel();
    }

    /// <summary>No-op instruction pattern-matching extensions returning false for all IL opcode checks.</summary>
    public static class ILPatternMatchingExt
    {
        public static bool MatchLdarg(this object instr, int index) => false;
        public static bool MatchLdfld(this object instr, out FieldInfo field) { field = null; return false; }
        public static bool MatchLdfld(this object instr, Type type, string name) => false;
        public static bool MatchCallvirt(this object instr, out MethodBase method) { method = null; return false; }
        public static bool MatchCallvirt(this object instr, Type type, string name) => false;
        public static bool MatchCall(this object instr, out MethodBase method) { method = null; return false; }
        public static bool MatchCall(this object instr, Type type, string name) => false;
        public static bool MatchLdcI4(this object instr, int value) => false;
        public static bool MatchLdcI4(this object instr, out int value) { value = 0; return false; }
        public static bool MatchBle(this object instr, out ILLabel label) { label = null; return false; }
        public static bool MatchBgt(this object instr, out ILLabel label) { label = null; return false; }
        public static bool MatchBrtrue(this object instr, out ILLabel label) { label = null; return false; }
        public static bool MatchBrfalse(this object instr, out ILLabel label) { label = null; return false; }
        public static bool MatchLdloc(this object instr, int index) => false;
        public static bool MatchLdloc(this object instr, out int index) { index = 0; return false; }
        public static bool MatchStloc(this object instr, int index) => false;
        public static bool MatchStloc(this object instr, out int index) { index = 0; return false; }
        public static bool MatchLdstr(this object instr, string value) => false;
        public static bool MatchLdstr(this object instr, out string value) { value = null; return false; }
        public static bool MatchBeq(this object instr, out ILLabel label) { label = null; return false; }
        public static bool MatchBneUn(this object instr, out ILLabel label) { label = null; return false; }
        public static bool MatchRet(this object instr) => false;
    }

    /// <summary>
    /// Stub/polyfill for MonoMod's runtime IL reference bag and fast delegate invoker helpers.
    /// </summary>
    public static class RuntimeILReferenceBag
    {
        /// <summary>Returns <c>default(T)</c> for runtime-emitted IL object references.</summary>
        public static T Get<T>(int id) => default(T);

        /// <summary>Delegate signatures and safe typed invokers mirroring MonoMod's <c>FastDelegateInvokers</c>.</summary>
        public static class FastDelegateInvokers
        {
            public delegate TResult Func<in T1, in T2, out TResult>(T1 arg1, T2 arg2);
            public delegate TResult Func<in T1, in T2, in T3, out TResult>(T1 arg1, T2 arg2, T3 arg3);
            public delegate TResult Func<in T1, in T2, in T3, in T4, out TResult>(T1 arg1, T2 arg2, T3 arg3, T4 arg4);
            public delegate void Action<in T1>(T1 arg1);
            public delegate void Action<in T1, in T2>(T1 arg1, T2 arg2);
            public delegate void Action<in T1, in T2, in T3>(T1 arg1, T2 arg2, T3 arg3);

            /// <summary>Invokes a 1-argument <see cref="Func{T1, TResult}"/> if non-null, returning default otherwise.</summary>
            public static TResult InvokeTypeVal1<T1, TResult>(T1 arg1, Func<T1, TResult> invoker)
                => invoker != null ? invoker(arg1) : default(TResult);

            /// <summary>Invokes a 2-argument <see cref="Func{T1, T2, TResult}"/> if non-null, returning default otherwise.</summary>
            public static TResult InvokeTypeVal2<T1, T2, TResult>(T1 arg1, T2 arg2, Func<T1, T2, TResult> invoker)
                => invoker != null ? invoker(arg1, arg2) : default(TResult);

            /// <summary>Invokes a 3-argument <see cref="Func{T1, T2, T3, TResult}"/> if non-null, returning default otherwise.</summary>
            public static TResult InvokeTypeVal3<T1, T2, T3, TResult>(T1 arg1, T2 arg2, T3 arg3, Func<T1, T2, T3, TResult> invoker)
                => invoker != null ? invoker(arg1, arg2, arg3) : default(TResult);

            /// <summary>Stub returning null for dynamic delegate invoker lookups.</summary>
            public static object GetDelegateInvoker<T>() => null;
        }
    }
}

// ============================================================================
// 8. Silksong.PrepatcherPlugin (PrepatcherPlugin.dll) Shims for Needleforge
// ============================================================================
namespace PrepatcherPlugin
{
    /// <summary>Plugin identity shim representing <c>PrepatcherPlugin.PrepatcherPlugin</c>.</summary>
    public class PrepatcherPlugin : BepInEx.BaseUnityPlugin
    {
        public const string Id = "io.github.silksong-modding.prepatcher";
    }

    /// <summary>
    /// Generic <c>PlayerData</c> variable interception events forwarding subscriptions to
    /// <see cref="SilksongMobileAPI.HarmonyBridge.RegisterPrepatcherEvent"/>.
    /// </summary>
    public static class PlayerDataVariableEvents<T>
    {
        /// <summary>Handler signature invoked when reading or writing a <see cref="PlayerData"/> field of type <typeparamref name="T"/>.</summary>
        public delegate T PlayerDataVariableHandler(PlayerData pd, string fieldName, T current);

        /// <summary>Event raised on generic <see cref="PlayerData"/> variable reads; forwarded to <see cref="SilksongMobileAPI.HarmonyBridge"/>.</summary>
        public static event PlayerDataVariableHandler OnGetVariable
        {
            add { SilksongMobileAPI.HarmonyBridge.RegisterPrepatcherEvent(value, "PlayerDataVariableEvents`1::add_OnGetVariable"); }
            remove { SilksongMobileAPI.HarmonyBridge.RegisterPrepatcherEvent(value, "PlayerDataVariableEvents`1::remove_OnGetVariable"); }
        }

        /// <summary>Event raised on generic <see cref="PlayerData"/> variable writes; forwarded to <see cref="SilksongMobileAPI.HarmonyBridge"/>.</summary>
        public static event PlayerDataVariableHandler OnSetVariable
        {
            add { SilksongMobileAPI.HarmonyBridge.RegisterPrepatcherEvent(value, "PlayerDataVariableEvents`1::add_OnSetVariable"); }
            remove { SilksongMobileAPI.HarmonyBridge.RegisterPrepatcherEvent(value, "PlayerDataVariableEvents`1::remove_OnSetVariable"); }
        }
    }

    /// <summary>
    /// Typed <c>PlayerData</c> variable get/set event shims forwarding add/remove subscriptions to
    /// <see cref="SilksongMobileAPI.HarmonyBridge.RegisterPrepatcherEvent"/>.
    /// </summary>
    public static class PlayerDataVariableEvents
    {
        public static event Func<PlayerData, string, bool, bool> OnGetBool
        {
            add { SilksongMobileAPI.HarmonyBridge.RegisterPrepatcherEvent(value, "PlayerDataVariableEvents::add_OnGetBool"); }
            remove { SilksongMobileAPI.HarmonyBridge.RegisterPrepatcherEvent(value, "PlayerDataVariableEvents::remove_OnGetBool"); }
        }

        public static event Func<PlayerData, string, bool, bool> OnSetBool
        {
            add { SilksongMobileAPI.HarmonyBridge.RegisterPrepatcherEvent(value, "PlayerDataVariableEvents::add_OnSetBool"); }
            remove { SilksongMobileAPI.HarmonyBridge.RegisterPrepatcherEvent(value, "PlayerDataVariableEvents::remove_OnSetBool"); }
        }

        public static event Func<PlayerData, string, int, int> OnGetInt
        {
            add { SilksongMobileAPI.HarmonyBridge.RegisterPrepatcherEvent(value, "PlayerDataVariableEvents::add_OnGetInt"); }
            remove { SilksongMobileAPI.HarmonyBridge.RegisterPrepatcherEvent(value, "PlayerDataVariableEvents::remove_OnGetInt"); }
        }

        public static event Func<PlayerData, string, int, int> OnSetInt
        {
            add { SilksongMobileAPI.HarmonyBridge.RegisterPrepatcherEvent(value, "PlayerDataVariableEvents::add_OnSetInt"); }
            remove { SilksongMobileAPI.HarmonyBridge.RegisterPrepatcherEvent(value, "PlayerDataVariableEvents::remove_OnSetInt"); }
        }

        public static event Func<PlayerData, string, float, float> OnGetFloat
        {
            add { SilksongMobileAPI.HarmonyBridge.RegisterPrepatcherEvent(value, "PlayerDataVariableEvents::add_OnGetFloat"); }
            remove { SilksongMobileAPI.HarmonyBridge.RegisterPrepatcherEvent(value, "PlayerDataVariableEvents::remove_OnGetFloat"); }
        }

        public static event Func<PlayerData, string, float, float> OnSetFloat
        {
            add { SilksongMobileAPI.HarmonyBridge.RegisterPrepatcherEvent(value, "PlayerDataVariableEvents::add_OnSetFloat"); }
            remove { SilksongMobileAPI.HarmonyBridge.RegisterPrepatcherEvent(value, "PlayerDataVariableEvents::remove_OnSetFloat"); }
        }

        public static event Func<PlayerData, string, string, string> OnGetString
        {
            add { SilksongMobileAPI.HarmonyBridge.RegisterPrepatcherEvent(value, "PlayerDataVariableEvents::add_OnGetString"); }
            remove { SilksongMobileAPI.HarmonyBridge.RegisterPrepatcherEvent(value, "PlayerDataVariableEvents::remove_OnGetString"); }
        }

        public static event Func<PlayerData, string, string, string> OnSetString
        {
            add { SilksongMobileAPI.HarmonyBridge.RegisterPrepatcherEvent(value, "PlayerDataVariableEvents::add_OnSetString"); }
            remove { SilksongMobileAPI.HarmonyBridge.RegisterPrepatcherEvent(value, "PlayerDataVariableEvents::remove_OnSetString"); }
        }

        public static event Func<PlayerData, string, object, object> OnGetVariable
        {
            add { SilksongMobileAPI.HarmonyBridge.RegisterPrepatcherEvent(value, "PlayerDataVariableEvents::add_OnGetVariable"); }
            remove { SilksongMobileAPI.HarmonyBridge.RegisterPrepatcherEvent(value, "PlayerDataVariableEvents::remove_OnGetVariable"); }
        }

        public static event Func<PlayerData, string, object, object> OnSetVariable
        {
            add { SilksongMobileAPI.HarmonyBridge.RegisterPrepatcherEvent(value, "PlayerDataVariableEvents::add_OnSetVariable"); }
            remove { SilksongMobileAPI.HarmonyBridge.RegisterPrepatcherEvent(value, "PlayerDataVariableEvents::remove_OnSetVariable"); }
        }

        public static event Func<PlayerData, string, Vector3, Vector3> OnGetVector3
        {
            add { SilksongMobileAPI.HarmonyBridge.RegisterPrepatcherEvent(value, "PlayerDataVariableEvents::add_OnGetVector3"); }
            remove { SilksongMobileAPI.HarmonyBridge.RegisterPrepatcherEvent(value, "PlayerDataVariableEvents::remove_OnGetVector3"); }
        }

        public static event Func<PlayerData, string, Vector3, Vector3> OnSetVector3
        {
            add { SilksongMobileAPI.HarmonyBridge.RegisterPrepatcherEvent(value, "PlayerDataVariableEvents::add_OnSetVector3"); }
            remove { SilksongMobileAPI.HarmonyBridge.RegisterPrepatcherEvent(value, "PlayerDataVariableEvents::remove_OnSetVector3"); }
        }
    }

    /// <summary>Integer field arithmetic helpers shimming <c>PrepatcherPlugin.PlayerDataInternal</c>.</summary>
    public static class PlayerDataInternal
    {
        /// <summary>Increments <see cref="PlayerData"/> integer field <paramref name="name"/> by 1.</summary>
        public static void IncrementInt(PlayerData pd, string name)
        {
            if (pd != null && !string.IsNullOrEmpty(name))
                pd.SetInt(name, pd.GetInt(name) + 1);
        }
        /// <summary>Decrements <see cref="PlayerData"/> integer field <paramref name="name"/> by 1.</summary>
        public static void DecrementInt(PlayerData pd, string name)
        {
            if (pd != null && !string.IsNullOrEmpty(name))
                pd.SetInt(name, pd.GetInt(name) - 1);
        }
        /// <summary>Adds <paramref name="amount"/> to <see cref="PlayerData"/> integer field <paramref name="name"/>.</summary>
        public static void IntAdd(PlayerData pd, string name, int amount)
        {
            if (pd != null && !string.IsNullOrEmpty(name))
                pd.SetInt(name, pd.GetInt(name) + amount);
        }
    }

    /// <summary>
    /// Generated-style strongly typed static property accessors for common <see cref="PlayerData"/> fields,
    /// delegating to <see cref="SilksongMobileAPI.HarmonyBridge.GetPlayerDataField{T}"/> and <c>SetPlayerDataField</c>.
    /// </summary>
    public static class PlayerDataAccess
    {
        public static bool blackThreadWorld
        {
            get => SilksongMobileAPI.HarmonyBridge.GetPlayerDataField<bool>(nameof(blackThreadWorld));
            set => SilksongMobileAPI.HarmonyBridge.SetPlayerDataField(value, nameof(blackThreadWorld));
        }
        public static bool atBench
        {
            get => SilksongMobileAPI.HarmonyBridge.GetPlayerDataField<bool>(nameof(atBench));
            set => SilksongMobileAPI.HarmonyBridge.SetPlayerDataField(value, nameof(atBench));
        }
        public static bool FleaGamesCanStart
        {
            get => SilksongMobileAPI.HarmonyBridge.GetPlayerDataField<bool>(nameof(FleaGamesCanStart));
            set => SilksongMobileAPI.HarmonyBridge.SetPlayerDataField(value, nameof(FleaGamesCanStart));
        }
        public static bool FleaGamesStarted
        {
            get => SilksongMobileAPI.HarmonyBridge.GetPlayerDataField<bool>(nameof(FleaGamesStarted));
            set => SilksongMobileAPI.HarmonyBridge.SetPlayerDataField(value, nameof(FleaGamesStarted));
        }
        public static string respawnMarkerName
        {
            get => SilksongMobileAPI.HarmonyBridge.GetPlayerDataField<string>(nameof(respawnMarkerName));
            set => SilksongMobileAPI.HarmonyBridge.SetPlayerDataField(value, nameof(respawnMarkerName));
        }
        public static GlobalEnums.PermadeathModes permadeathMode
        {
            get => SilksongMobileAPI.HarmonyBridge.GetPlayerDataField<GlobalEnums.PermadeathModes>(nameof(permadeathMode));
            set => SilksongMobileAPI.HarmonyBridge.SetPlayerDataField(value, nameof(permadeathMode));
        }
        public static bool silkFarmBattle1_complete
        {
            get => SilksongMobileAPI.HarmonyBridge.GetPlayerDataField<bool>(nameof(silkFarmBattle1_complete));
            set => SilksongMobileAPI.HarmonyBridge.SetPlayerDataField(value, nameof(silkFarmBattle1_complete));
        }
        public static bool silkFarmAbyssCoresCleared
        {
            get => SilksongMobileAPI.HarmonyBridge.GetPlayerDataField<bool>(nameof(silkFarmAbyssCoresCleared));
            set => SilksongMobileAPI.HarmonyBridge.SetPlayerDataField(value, nameof(silkFarmAbyssCoresCleared));
        }
        public static string respawnScene
        {
            get => SilksongMobileAPI.HarmonyBridge.GetPlayerDataField<string>(nameof(respawnScene));
            set => SilksongMobileAPI.HarmonyBridge.SetPlayerDataField(value, nameof(respawnScene));
        }
        public static int respawnType
        {
            get => SilksongMobileAPI.HarmonyBridge.GetPlayerDataField<int>(nameof(respawnType));
            set => SilksongMobileAPI.HarmonyBridge.SetPlayerDataField(value, nameof(respawnType));
        }
        public static GlobalEnums.MapZone mapZone
        {
            get => SilksongMobileAPI.HarmonyBridge.GetPlayerDataField<GlobalEnums.MapZone>(nameof(mapZone));
            set => SilksongMobileAPI.HarmonyBridge.SetPlayerDataField(value, nameof(mapZone));
        }
        public static bool defeatedLaceTower
        {
            get => SilksongMobileAPI.HarmonyBridge.GetPlayerDataField<bool>(nameof(defeatedLaceTower));
            set => SilksongMobileAPI.HarmonyBridge.SetPlayerDataField(value, nameof(defeatedLaceTower));
        }
        public static bool defeatedPhantom
        {
            get => SilksongMobileAPI.HarmonyBridge.GetPlayerDataField<bool>(nameof(defeatedPhantom));
            set => SilksongMobileAPI.HarmonyBridge.SetPlayerDataField(value, nameof(defeatedPhantom));
        }
        public static bool hasNeedolinMemoryPowerup
        {
            get => SilksongMobileAPI.HarmonyBridge.GetPlayerDataField<bool>(nameof(hasNeedolinMemoryPowerup));
            set => SilksongMobileAPI.HarmonyBridge.SetPlayerDataField(value, nameof(hasNeedolinMemoryPowerup));
        }
        public static bool defeatedLace1
        {
            get => SilksongMobileAPI.HarmonyBridge.GetPlayerDataField<bool>(nameof(defeatedLace1));
            set => SilksongMobileAPI.HarmonyBridge.SetPlayerDataField(value, nameof(defeatedLace1));
        }
        public static bool defeatedCoralKing
        {
            get => SilksongMobileAPI.HarmonyBridge.GetPlayerDataField<bool>(nameof(defeatedCoralKing));
            set => SilksongMobileAPI.HarmonyBridge.SetPlayerDataField(value, nameof(defeatedCoralKing));
        }
        public static bool encounteredLace1
        {
            get => SilksongMobileAPI.HarmonyBridge.GetPlayerDataField<bool>(nameof(encounteredLace1));
            set => SilksongMobileAPI.HarmonyBridge.SetPlayerDataField(value, nameof(encounteredLace1));
        }
    }
}

// ============================================================================
// UnityEngine: Missing or stripped UnityEngine component & operation shims
// ============================================================================
namespace UnityEngine
{
    /// <summary>Placeholder <see cref="AsyncOperation"/> subclass shim for Unity AssetBundle unload operations.</summary>
    public class AssetBundleUnloadOperation : AsyncOperation
    {
    }

    /// <summary>
    /// Stub <see cref="MonoBehaviour"/> component shim for <c>UnityEngine.SpriteMask</c> when stripped from the mobile player.
    /// Must inherit <see cref="MonoBehaviour"/> (not native <see cref="Renderer"/>) so <c>GameObject.AddComponent&lt;SpriteMask&gt;()</c>
    /// succeeds on IL2CPP instead of returning null and causing NREs in mods such as Mentor Vespa.
    /// </summary>
    public sealed class SpriteMask : MonoBehaviour
    {
        public Sprite sprite { get; set; }
        public float alphaCutoff { get; set; } = 0.5f;
        public bool isCustomRangeActive { get; set; }
        public int frontSortingLayerID { get; set; }
        public int frontSortingOrder { get; set; }
        public int backSortingLayerID { get; set; }
        public int backSortingOrder { get; set; }
    }
}

// ============================================================================
// Silksong.UnityHelper.*: Unity GameObject/Scene, Sprite, tk2d, and WAV utilities
// ============================================================================
namespace Silksong.UnityHelper.Extensions
{
    /// <summary>
    /// Shims <c>Silksong.UnityHelper.Extensions.UnityExtensions</c> for component management,
    /// hierarchy/scene lookups, and coroutine-delayed callbacks.
    /// </summary>
    public static class UnityExtensions
    {
        /// <summary>Gets component <typeparamref name="T"/> on <paramref name="obj"/>, adding it if absent.</summary>
        public static T GetOrAddComponent<T>(this GameObject obj) where T : Component
        {
            if (obj == null) return null;
            var comp = obj.GetComponent<T>();
            return comp != null ? comp : obj.AddComponent<T>();
        }

        /// <summary>Destroys component <typeparamref name="T"/> on <paramref name="obj"/> if present and returns whether it existed.</summary>
        public static bool RemoveComponent<T>(this GameObject obj) where T : Component
        {
            if (obj == null) return false;
            var comp = obj.GetComponent<T>();
            if (comp == null) return false;
            UnityEngine.Object.Destroy(comp);
            return true;
        }

        /// <summary>
        /// Searches for a descendant GameObject at slash-separated <paramref name="path"/>, trying
        /// <see cref="Transform.Find"/> first and falling back to segment-by-segment case-insensitive matching.
        /// </summary>
        public static GameObject FindChild(this GameObject parent, string path)
        {
            if (parent == null || string.IsNullOrEmpty(path)) return null;
            var tr = parent.transform.Find(path);
            if (tr != null) return tr.gameObject;
            string[] parts = path.Split('/');
            Transform cur = parent.transform;
            for (int i = 0; i < parts.Length && cur != null; i++)
            {
                string p = parts[i];
                if (string.IsNullOrEmpty(p)) continue;
                Transform next = cur.Find(p);
                // Fall back to case-insensitive direct child scan when exact Transform.Find misses.
                if (next == null)
                {
                    for (int c = 0; c < cur.childCount; c++)
                    {
                        var ch = cur.GetChild(c);
                        if (ch != null && string.Equals(ch.name, p, StringComparison.OrdinalIgnoreCase))
                        {
                            next = ch;
                            break;
                        }
                    }
                }
                cur = next;
            }
            return cur != null ? cur.gameObject : null;
        }

        /// <summary>
        /// Locates a GameObject by root or slash-separated hierarchy <paramref name="path"/> within <paramref name="scene"/>.
        /// </summary>
        public static GameObject FindGameObject(this UnityEngine.SceneManagement.Scene scene, string path)
        {
            if (!scene.IsValid() || string.IsNullOrEmpty(path)) return null;
            var roots = scene.GetRootGameObjects();
            if (roots == null) return null;
            string[] parts = path.Split('/');
            string rootName = parts[0];
            for (int i = 0; i < roots.Length; i++)
            {
                var r = roots[i];
                if (r == null) continue;
                if (string.Equals(r.name, rootName, StringComparison.Ordinal) ||
                    string.Equals(r.name, rootName, StringComparison.OrdinalIgnoreCase))
                {
                    if (parts.Length == 1) return r;
                    string subPath = string.Join("/", parts, 1, parts.Length - 1);
                    var found = FindChild(r, subPath);
                    if (found != null) return found;
                }
            }
            return null;
        }

        /// <summary>Schedules <paramref name="action"/> to run after <paramref name="seconds"/> on <paramref name="mb"/>'s coroutine runner.</summary>
        public static void InvokeAfterSeconds(this MonoBehaviour mb, Action action, float seconds)
        {
            if (mb == null || action == null) return;
            mb.StartCoroutine(CoInvokeAfterSeconds(action, seconds));
        }

        /// <summary>Schedules <paramref name="action"/> to run on the next frame via coroutine on <paramref name="mb"/>.</summary>
        public static void InvokeNextFrame(this MonoBehaviour mb, Action action)
        {
            if (mb == null || action == null) return;
            mb.StartCoroutine(CoInvokeNextFrame(action));
        }

        /// <summary>Coroutine waiting <paramref name="seconds"/> (or one frame if &lt;= 0) before safely invoking <paramref name="action"/>.</summary>
        private static IEnumerator CoInvokeAfterSeconds(Action action, float seconds)
        {
            if (seconds > 0f) yield return new WaitForSeconds(seconds);
            else yield return null;
            try { action?.Invoke(); } catch (System.Exception __apiEx_19) { SilksongMobileAPI.SilksongMobileAPIPlugin.LogApiCatch("BepInExShims", "L3039", __apiEx_19); }
        }

        /// <summary>Coroutine yielding one frame before safely invoking <paramref name="action"/>.</summary>
        private static IEnumerator CoInvokeNextFrame(Action action)
        {
            yield return null;
            try { action?.Invoke(); } catch (System.Exception __apiEx_20) { SilksongMobileAPI.SilksongMobileAPIPlugin.LogApiCatch("BepInExShims", "L3045", __apiEx_20); }
        }
    }
}

namespace Silksong.UnityHelper.Util
{
    /// <summary>
    /// Shims <c>Silksong.UnityHelper.Util.SpriteUtil</c> for loading PNG/JPG textures and sprites from files,
    /// embedded assembly resources, or raw byte buffers, plus alpha-premultiplication and GPU-to-CPU readability conversion.
    /// </summary>
    public static class SpriteUtil
    {
        /// <summary>Reads an image file from disk into a <see cref="Sprite"/>, returning null on missing file or decode failure.</summary>
        public static Sprite LoadSpriteFromFile(string path, float ppu = 64f, Vector2? pivot = null, bool pointFilter = false)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
                byte[] bytes = File.ReadAllBytes(path);
                return CreateSpriteFromBytes(bytes, Path.GetFileNameWithoutExtension(path), ppu, pivot, pointFilter);
            }
            catch { return null; }
        }

        /// <summary>
        /// Finds embedded manifest resource <paramref name="resourceName"/> in <paramref name="asm"/>
        /// (exact or suffix case-insensitive match) and decodes it into a <see cref="Sprite"/>.
        /// </summary>
        public static Sprite LoadEmbeddedSprite(Assembly asm, string resourceName, float ppu = 64f, Vector2? pivot = null, bool pointFilter = false)
        {
            try
            {
                if (asm == null || string.IsNullOrEmpty(resourceName)) return null;
                string match = asm.GetManifestResourceNames().FirstOrDefault(n =>
                    string.Equals(n, resourceName, StringComparison.OrdinalIgnoreCase) ||
                    n.EndsWith("." + resourceName, StringComparison.OrdinalIgnoreCase) ||
                    n.EndsWith(resourceName, StringComparison.OrdinalIgnoreCase));
                if (string.IsNullOrEmpty(match)) return null;
                using (var s = asm.GetManifestResourceStream(match))
                {
                    if (s == null) return null;
                    using (var ms = new MemoryStream())
                    {
                        s.CopyTo(ms);
                        return CreateSpriteFromBytes(ms.ToArray(), resourceName, ppu, pivot, pointFilter);
                    }
                }
            }
            catch { return null; }
        }

        /// <summary>Overload loading an embedded sprite with centered pivot and bilinear filtering.</summary>
        public static Sprite LoadEmbeddedSprite(Assembly asm, string resourceName, float ppu)
            => LoadEmbeddedSprite(asm, resourceName, ppu, null, false);

        /// <summary>Overload loading a file sprite with centered pivot and bilinear filtering.</summary>
        public static Sprite LoadSpriteFromFile(string fileName, float pixelsPerUnit)
            => LoadSpriteFromFile(fileName, pixelsPerUnit, null, false);

        /// <summary>Decodes raw image bytes into a <see cref="Sprite"/> using optional pivot and readability flags.</summary>
        public static Sprite LoadSpriteFromArray(byte[] buffer, float pixelsPerUnit = 64f, Vector2? pivot = null, bool makeUnreadable = false)
        {
            var tex = LoadTextureFromArray(buffer, makeUnreadable);
            if (tex == null) return null;
            Vector2 piv = pivot ?? (Vector2.one * 0.5f);
            return Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), piv, pixelsPerUnit > 0f ? pixelsPerUnit : 64f);
        }

        /// <summary>Overload decoding raw image bytes into a centered readable <see cref="Sprite"/>.</summary>
        public static Sprite LoadSpriteFromArray(byte[] buffer, float pixelsPerUnit)
            => LoadSpriteFromArray(buffer, pixelsPerUnit, null, false);

        /// <summary>Decodes raw image bytes into an RGBA32 <see cref="Texture2D"/> via <see cref="ImageConversion.LoadImage"/>.</summary>
        public static Texture2D LoadTextureFromArray(byte[] buffer, bool makeUnreadable = false)
        {
            if (buffer == null || buffer.Length == 0) return null;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            ImageConversion.LoadImage(tex, buffer, makeUnreadable);
            return tex;
        }

        /// <summary>Loads an image file into a named <see cref="Texture2D"/> if <paramref name="fileName"/> exists.</summary>
        public static Texture2D LoadTextureFromFile(string fileName, bool makeUnreadable = false)
        {
            if (string.IsNullOrWhiteSpace(fileName) || !File.Exists(fileName)) return null;
            var tex = LoadTextureFromArray(File.ReadAllBytes(fileName), makeUnreadable);
            if (tex != null) tex.name = Path.GetFileNameWithoutExtension(fileName);
            return tex;
        }

        /// <summary>Loads an embedded manifest resource texture from <paramref name="asm"/> by exact or suffix match.</summary>
        public static Texture2D LoadEmbeddedTexture(Assembly asm, string path, bool makeUnreadable = false)
        {
            if (asm == null || string.IsNullOrEmpty(path)) return null;
            string match = asm.GetManifestResourceNames().FirstOrDefault(n =>
                string.Equals(n, path, StringComparison.OrdinalIgnoreCase) ||
                n.EndsWith("." + path, StringComparison.OrdinalIgnoreCase) ||
                n.EndsWith(path, StringComparison.OrdinalIgnoreCase));
            if (string.IsNullOrEmpty(match)) return null;
            using (var s = asm.GetManifestResourceStream(match))
            {
                if (s == null) return null;
                using (var ms = new MemoryStream())
                {
                    s.CopyTo(ms);
                    var tex = LoadTextureFromArray(ms.ToArray(), makeUnreadable);
                    if (tex != null) tex.name = path;
                    return tex;
                }
            }
        }

        /// <summary>Multiplies RGB channels by alpha in-place on <paramref name="source"/> and uploads changes.</summary>
        public static Texture2D PremultiplyAlpha(this Texture2D source)
        {
            if (source == null) return null;
            var pixels = source.GetPixels32();
            for (int i = 0; i < pixels.Length; i++)
            {
                Color c = pixels[i];
                pixels[i] = new Color(c.r * c.a, c.g * c.a, c.b * c.a, c.a);
            }
            source.SetPixels32(pixels);
            source.Apply();
            return source;
        }

        /// <summary>Premultiplies alpha in-place on <paramref name="source"/>'s underlying texture.</summary>
        public static Sprite PremultiplyAlpha(this Sprite source)
        {
            if (source != null && source.texture != null) source.texture.PremultiplyAlpha();
            return source;
        }

        /// <summary>
        /// Returns <paramref name="tex"/> directly if CPU-readable, or blits it through a temporary
        /// linear <see cref="RenderTexture"/> and calls <see cref="Texture2D.ReadPixels"/> to obtain a readable copy.
        /// </summary>
        public static Texture2D GetReadableTexture(Texture2D tex)
        {
            if (tex == null || tex.isReadable) return tex;
            RenderTexture tmp = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.Default, RenderTextureReadWrite.Linear);
            Graphics.Blit(tex, tmp);
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = tmp;
            var readable = new Texture2D(tex.width, tex.height, TextureFormat.RGBA32, tex.mipmapCount > 1);
            readable.ReadPixels(new Rect(0f, 0f, tmp.width, tmp.height), 0, 0);
            readable.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(tmp);
            return readable;
        }

        /// <summary>Helper decoding <paramref name="bytes"/> to a <see cref="Texture2D"/> and wrapping it in a named <see cref="Sprite"/>.</summary>
        private static Sprite CreateSpriteFromBytes(byte[] bytes, string name, float ppu, Vector2? pivot, bool pointFilter)
        {
            if (bytes == null || bytes.Length == 0) return null;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!ImageConversion.LoadImage(tex, bytes)) return null;
            tex.name = name ?? "ModSprite";
            if (pointFilter) tex.filterMode = FilterMode.Point;
            Vector2 piv = pivot ?? new Vector2(0.5f, 0.5f);
            var spr = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), piv, ppu > 0f ? ppu : 64f);
            spr.name = tex.name;
            return spr;
        }
    }

    /// <summary>
    /// Shims <c>Silksong.UnityHelper.Util.Tk2dUtil</c> to pack mod textures/sprites into runtime
    /// <see cref="tk2dSpriteCollectionData"/> atlases and build <see cref="tk2dSpriteAnimationClip"/> sequences.
    /// </summary>
    public static class Tk2dUtil
    {
        /// <summary>Packs <paramref name="frames"/> textures into a tk2d sprite collection and builds a matching animation clip.</summary>
        public static tk2dSpriteAnimationClip CreateTk2dAnimationClip(
            string name,
            int fps,
            IEnumerable<Texture2D> frames,
            tk2dSpriteAnimationClip.WrapMode wrapMode = tk2dSpriteAnimationClip.WrapMode.Loop,
            int loopStart = 0,
            float pixelsPerUnit = 64f)
        {
            var list = frames != null ? frames.Where(x => x != null).ToArray() : Array.Empty<Texture2D>();
            if (list.Length == 0)
            {
                return new tk2dSpriteAnimationClip
                {
                    name = name ?? "CustomClip",
                    fps = fps > 0 ? fps : 12f,
                    wrapMode = wrapMode,
                    loopStart = loopStart,
                    frames = Array.Empty<tk2dSpriteAnimationFrame>()
                };
            }
            var names = list.Select((x, idx) => string.IsNullOrEmpty(x.name) ? ("frame_" + idx) : x.name).ToArray();
            var collection = CreateTk2dSpriteCollection(list, names, null, pixelsPerUnit);
            return new tk2dSpriteAnimationClip
            {
                name = name ?? "CustomClip",
                fps = fps > 0 ? fps : 12f,
                wrapMode = wrapMode,
                loopStart = loopStart,
                frames = collection != null ? collection.CreateFrames(names) : Array.Empty<tk2dSpriteAnimationFrame>()
            };
        }

        /// <summary>Packs <paramref name="frames"/> sprites into a tk2d sprite collection and builds a matching animation clip.</summary>
        public static tk2dSpriteAnimationClip CreateTk2dAnimationClip(
            string name,
            int fps,
            IEnumerable<Sprite> frames,
            tk2dSpriteAnimationClip.WrapMode wrapMode = tk2dSpriteAnimationClip.WrapMode.Loop,
            int loopStart = 0,
            float pixelsPerUnit = 64f)
        {
            var list = frames != null ? frames.Where(x => x != null).ToArray() : Array.Empty<Sprite>();
            if (list.Length == 0)
            {
                return new tk2dSpriteAnimationClip
                {
                    name = name ?? "CustomClip",
                    fps = fps > 0 ? fps : 12f,
                    wrapMode = wrapMode,
                    loopStart = loopStart,
                    frames = Array.Empty<tk2dSpriteAnimationFrame>()
                };
            }
            var names = list.Select((x, idx) => string.IsNullOrEmpty(x.name) ? ("frame_" + idx) : x.name).ToArray();
            var collection = CreateTk2dSpriteCollection(list, names, null, pixelsPerUnit);
            return new tk2dSpriteAnimationClip
            {
                name = name ?? "CustomClip",
                fps = fps > 0 ? fps : 12f,
                wrapMode = wrapMode,
                loopStart = loopStart,
                frames = collection != null ? collection.CreateFrames(names) : Array.Empty<tk2dSpriteAnimationFrame>()
            };
        }

        /// <summary>
        /// Deduplicates names, ensures readable textures, packs them into a 2048px atlas, converts normalized UVs
        /// to tk2d top-left pixel rects, and registers a <c>DontDestroyOnLoad</c> <see cref="tk2dSpriteCollectionData"/>.
        /// </summary>
        public static tk2dSpriteCollectionData CreateTk2dSpriteCollection(
            IEnumerable<Texture2D> sprites,
            IEnumerable<string> spriteNames = null,
            IEnumerable<Vector2> spriteCenters = null,
            float pixelsPerUnit = 64f)
        {
            var texList = sprites != null ? sprites.Where(x => x != null).ToArray() : Array.Empty<Texture2D>();
            if (texList.Length == 0) return null;

            string[] names = spriteNames != null
                ? spriteNames.ToArray()
                : texList.Select((x, idx) => string.IsNullOrEmpty(x.name) ? ("sprite_" + idx) : x.name).ToArray();
            // Deduplicate names safely so PackTextures + CreateFromTexture never throws
            var usedNames = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < names.Length; i++)
            {
                string baseName = string.IsNullOrEmpty(names[i]) ? ("sprite_" + i) : names[i];
                string candidate = baseName;
                int dup = 1;
                while (!usedNames.Add(candidate)) candidate = baseName + "_" + (dup++);
                names[i] = candidate;
            }

            Vector2[] centers = spriteCenters != null
                ? spriteCenters.ToArray()
                : texList.Select(x => new Vector2(x.width * 0.5f, x.height * 0.5f)).ToArray();

            Texture2D[] readable = texList.Select(SpriteUtil.GetReadableTexture).ToArray();
            var atlas = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            Rect[] rects = atlas.PackTextures(readable, 2, 2048, false);
            atlas.Apply(false, true);
            // Convert Unity bottom-left normalized UVs from PackTextures into tk2d top-left pixel coordinates.
            for (int i = 0; i < rects.Length; i++)
            {
                Rect r = rects[i];
                r.x *= atlas.width;
                r.y *= atlas.height;
                r.width *= atlas.width;
                r.height *= atlas.height;
                r.y = atlas.height - r.yMax;
                rects[i] = r;
            }
            tk2dSpriteCollectionData coll = tk2dSpriteCollectionData.CreateFromTexture(
                atlas,
                tk2dSpriteCollectionSize.PixelsPerMeter(pixelsPerUnit > 0f ? pixelsPerUnit : 64f),
                names,
                rects,
                centers);
            if (coll != null) UnityEngine.Object.DontDestroyOnLoad(coll);
            return coll;
        }

        /// <summary>Creates a <see cref="tk2dSpriteCollectionData"/> from <see cref="Sprite"/> textures and pivots.</summary>
        public static tk2dSpriteCollectionData CreateTk2dSpriteCollection(
            IEnumerable<Sprite> sprites,
            IEnumerable<string> spriteNames = null,
            IEnumerable<Vector2> spriteCenters = null,
            float pixelsPerUnit = 64f)
        {
            var spList = sprites != null ? sprites.Where(x => x != null && x.texture != null).ToArray() : Array.Empty<Sprite>();
            if (spList.Length == 0) return null;
            return CreateTk2dSpriteCollection(
                spList.Select(x => x.texture),
                spriteNames ?? spList.Select((x, idx) => string.IsNullOrEmpty(x.name) ? ("sprite_" + idx) : x.name),
                spriteCenters ?? spList.Select(x => x.pivot),
                pixelsPerUnit);
        }

        /// <summary>Creates a <see cref="tk2dSpriteAnimationFrame"/> referencing <paramref name="spriteName"/> inside <paramref name="collection"/>.</summary>
        public static tk2dSpriteAnimationFrame CreateFrame(this tk2dSpriteCollectionData collection, string spriteName, bool triggerEvent = false)
        {
            return new tk2dSpriteAnimationFrame
            {
                spriteCollection = collection,
                spriteId = collection != null ? collection.GetSpriteIdByName(spriteName) : 0,
                triggerEvent = triggerEvent
            };
        }

        /// <summary>Builds an array of <see cref="tk2dSpriteAnimationFrame"/> objects for each sprite name.</summary>
        public static tk2dSpriteAnimationFrame[] CreateFrames(this tk2dSpriteCollectionData collection, params string[] spriteNames)
        {
            if (spriteNames == null || spriteNames.Length == 0) return Array.Empty<tk2dSpriteAnimationFrame>();
            return spriteNames.Select(x => collection.CreateFrame(x)).ToArray();
        }

        /// <summary>Builds an array of <see cref="tk2dSpriteAnimationFrame"/> objects from an enumerable of sprite names.</summary>
        public static tk2dSpriteAnimationFrame[] CreateFrames(this tk2dSpriteCollectionData collection, IEnumerable<string> spriteNames)
        {
            if (spriteNames == null) return Array.Empty<tk2dSpriteAnimationFrame>();
            return spriteNames.Select(x => collection.CreateFrame(x)).ToArray();
        }
    }

    /// <summary>
    /// Shims <c>Silksong.UnityHelper.Util.WavUtil</c> to parse embedded WAV manifest resources via <see cref="SilksongMobileAPI.AssetHelperBridge"/>.
    /// </summary>
    public static class WavUtil
    {
        /// <summary>
        /// Loads embedded resource <paramref name="resourceName"/> from <paramref name="asm"/> and parses WAV PCM audio,
        /// falling back to a silent 4410-sample placeholder <see cref="AudioClip"/> if missing or invalid.
        /// </summary>
        public static AudioClip AudioClipFromEmbeddedResource(string clipName, Assembly asm, string resourceName)
        {
            try
            {
                if (asm == null || string.IsNullOrEmpty(resourceName))
                    return AudioClip.Create(clipName ?? "ModAudio", 4410, 1, 44100, false);
                string match = asm.GetManifestResourceNames().FirstOrDefault(n =>
                    string.Equals(n, resourceName, StringComparison.OrdinalIgnoreCase) ||
                    n.EndsWith("." + resourceName, StringComparison.OrdinalIgnoreCase) ||
                    n.EndsWith(resourceName, StringComparison.OrdinalIgnoreCase));
                if (!string.IsNullOrEmpty(match))
                {
                    using (var s = asm.GetManifestResourceStream(match))
                    {
                        if (s != null)
                        {
                            using (var ms = new MemoryStream())
                            {
                                s.CopyTo(ms);
                                var clip = SilksongMobileAPI.AssetHelperBridge.TryParseWavBytesToAudioClip(ms.ToArray(), clipName ?? resourceName);
                                if (clip != null) return clip;
                            }
                        }
                    }
                }
            }
            catch (System.Exception __apiEx_21) { SilksongMobileAPI.SilksongMobileAPIPlugin.LogApiCatch("BepInExShims", "L3155", __apiEx_21); }
            return AudioClip.Create(clipName ?? "ModAudio", 4410, 1, 44100, false);
        }
    }
}

// ============================================================================
// 9. Unity 6000.0.50+ UnityEngine.Networking.DownloadedTextureParams Shim (Unity 6000 compatibility)
// ============================================================================
namespace UnityEngine.Networking
{
    /// <summary>Polyfill struct matching Unity 6000.0.50+ <c>DownloadedTextureParams</c> for mods built on newer Unity minor releases.</summary>
    public struct DownloadedTextureParams
    {
        public bool readable;
        public bool mipmapChain;
        public bool linearColorSpace;
        public bool compress;

        /// <summary>Default texture download flags (mipmap chain enabled; non-readable, sRGB, uncompressed).</summary>
        public static DownloadedTextureParams Default => new DownloadedTextureParams
        {
            readable = false,
            mipmapChain = true,
            linearColorSpace = false,
            compress = false
        };
    }
}

// ============================================================================
// 10. MonoMod.Utils.Extensions & Steamworks.NET Mobile Compatibility Shims (for SSMP 0.3.1)
// ============================================================================
namespace MonoMod.Utils
{
    /// <summary>
    /// Shims <c>MonoMod.Utils.Extensions</c> (async/iterator state-machine resolution and collection range extensions).
    /// </summary>
    public static class Extensions
    {
        /// <summary>
        /// Reflectively reads a <c>StateMachineType</c> attribute property (e.g. <c>AsyncStateMachineAttribute</c>)
        /// to return the compiler-generated <c>MoveNext</c> method, falling back to <paramref name="method"/>.
        /// </summary>
        public static MethodInfo GetStateMachineTarget(this MethodInfo method)
        {
            if (method == null) return null;
            try
            {
                var attrs = method.GetCustomAttributes(true);
                if (attrs != null)
                {
                    for (int i = 0; i < attrs.Length; i++)
                    {
                        var a = attrs[i];
                        if (a == null) continue;
                        var stProp = a.GetType().GetProperty("StateMachineType", BindingFlags.Instance | BindingFlags.Public);
                        if (stProp != null && stProp.GetValue(a, null) is Type smType)
                        {
                            var moveNext = smType.GetMethod("MoveNext", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                            if (moveNext != null) return moveNext;
                        }
                    }
                }
            }
            catch (System.Exception __apiEx_22) { SilksongMobileAPI.SilksongMobileAPIPlugin.LogApiCatch("BepInExShims", "L3211", __apiEx_22); }
            return method;
        }

        /// <summary>Appends all items from <paramref name="other"/> into <paramref name="list"/>.</summary>
        public static void AddRange<T>(this ICollection<T> list, IEnumerable<T> other)
        {
            if (list == null || other == null) return;
            if (list is List<T> concreteList)
            {
                concreteList.AddRange(other);
                return;
            }
            foreach (var item in other)
            {
                list.Add(item);
            }
        }

        /// <summary>Copies all entries from <paramref name="other"/> into <paramref name="dict"/> (overwriting duplicate keys).</summary>
        public static void AddRange(this System.Collections.IDictionary dict, System.Collections.IDictionary other)
        {
            if (dict == null || other == null) return;
            foreach (System.Collections.DictionaryEntry entry in other)
            {
                dict[entry.Key] = entry.Value;
            }
        }

        /// <summary>Copies all key/value pairs from <paramref name="other"/> into <paramref name="dict"/>.</summary>
        public static void AddRange<TKey, TValue>(this IDictionary<TKey, TValue> dict, IDictionary<TKey, TValue> other)
        {
            if (dict == null || other == null) return;
            foreach (var kv in other)
            {
                dict[kv.Key] = kv.Value;
            }
        }

        /// <summary>Copies all key/value pairs from <paramref name="other"/> into <paramref name="dict"/>.</summary>
        public static void AddRange<TKey, TValue>(this Dictionary<TKey, TValue> dict, Dictionary<TKey, TValue> other)
        {
            if (dict == null || other == null) return;
            foreach (var kv in other)
            {
                dict[kv.Key] = kv.Value;
            }
        }

        /// <summary>Copies all key/value pairs from enumerable <paramref name="other"/> into <paramref name="dict"/>.</summary>
        public static void AddRange<TKey, TValue>(this IDictionary<TKey, TValue> dict, IEnumerable<KeyValuePair<TKey, TValue>> other)
        {
            if (dict == null || other == null) return;
            foreach (var kv in other)
            {
                dict[kv.Key] = kv.Value;
            }
        }

        /// <summary>Inserts elements of <paramref name="other"/> into <paramref name="list"/> starting at <paramref name="index"/>.</summary>
        public static void InsertRange<T>(this IList<T> list, int index, IEnumerable<T> other)
        {
            if (list == null || other == null) return;
            if (list is List<T> concreteList)
            {
                concreteList.InsertRange(index, other);
                return;
            }
            foreach (var item in other)
            {
                list.Insert(index++, item);
            }
        }
    }
}

// ============================================================================
// System.Index / System.Range & CustomFont.FontAssetBuilder shims
// ============================================================================
namespace System
{
    /// <summary>C# 8+ <see cref="Index"/> polyfill supporting start-relative and end-relative (<c>^n</c>) indexing.</summary>
    public readonly struct Index : IEquatable<Index>
    {
        // Non-negative values encode start offsets; bitwise-complement negative values encode from-end offsets.
        private readonly int _value;
        /// <summary>Initializes an <see cref="Index"/> from the start or end (<paramref name="fromEnd"/>).</summary>
        public Index(int value, bool fromEnd = false)
        {
            _value = fromEnd ? ~value : value;
        }
        /// <summary>Index pointing to element 0.</summary>
        public static Index Start => new Index(0);
        /// <summary>Index pointing past the last element (<c>^0</c>).</summary>
        public static Index End => new Index(~0);
        /// <summary>Creates a start-relative index.</summary>
        public static Index FromStart(int value) => new Index(value, false);
        /// <summary>Creates an end-relative index.</summary>
        public static Index FromEnd(int value) => new Index(value, true);
        /// <summary>Gets the non-negative numeric index magnitude.</summary>
        public int Value => _value < 0 ? ~_value : _value;
        /// <summary>Gets whether this index counts backwards from the end.</summary>
        public bool IsFromEnd => _value < 0;
        /// <summary>Resolves the concrete zero-based offset for a collection of <paramref name="length"/>.</summary>
        public int GetOffset(int length)
        {
            int offset = _value;
            if (IsFromEnd) offset += length + 1;
            return offset;
        }
        public override bool Equals(object value) => value is Index idx && _value == idx._value;
        public bool Equals(Index other) => _value == other._value;
        public override int GetHashCode() => _value;
        public static implicit operator Index(int value) => FromStart(value);
        public override string ToString() => IsFromEnd ? "^" + Value.ToString() : ((uint)Value).ToString();
    }

    /// <summary>C# 8+ <see cref="Range"/> polyfill representing a slice defined by <see cref="Start"/> and <see cref="End"/> indices.</summary>
    public readonly struct Range : IEquatable<Range>
    {
        public Index Start { get; }
        public Index End { get; }
        public Range(Index start, Index end)
        {
            Start = start;
            End = end;
        }
        public static Range StartAt(Index start) => new Range(start, Index.End);
        public static Range EndAt(Index end) => new Range(Index.Start, end);
        public static Range All => new Range(Index.Start, Index.End);
        public override bool Equals(object value) => value is Range r && r.Start.Equals(Start) && r.End.Equals(End);
        public bool Equals(Range other) => other.Start.Equals(Start) && other.End.Equals(End);
        public override int GetHashCode() => Start.GetHashCode() * 31 + End.GetHashCode();
        public override string ToString() => Start.ToString() + ".." + End.ToString();
        /// <summary>Computes start offset and length for a sequence of <paramref name="length"/>, returning <c>(0, 0)</c> if out of bounds.</summary>
        public ValueTuple<int, int> GetOffsetAndLength(int length)
        {
            int start = Start.GetOffset(length);
            int end = End.GetOffset(length);
            if ((uint)end > (uint)length || (uint)start > (uint)end)
                return new ValueTuple<int, int>(0, 0);
            return new ValueTuple<int, int>(start, end - start);
        }
    }
}

namespace CustomFont
{
    /// <summary>
    /// Shims <c>CustomFont.FontAssetBuilder</c> by cloning an existing loaded <see cref="TMProOld.TMP_FontAsset"/>
    /// instead of generating runtime dynamic SDF font atlases.
    /// </summary>
    public static class FontAssetBuilder
    {
        private static TMProOld.TMP_FontAsset _cachedFallbackFontAsset;

        /// <summary>Finds and caches the first loaded <see cref="TMProOld.TMP_FontAsset"/> and returns a cloned instance tagged with <paramref name="customFont"/>'s name.</summary>
        private static TMProOld.TMP_FontAsset ResolveFallbackTmpFontAsset(UnityEngine.Font customFont)
        {
            try
            {
                if (_cachedFallbackFontAsset == null)
                {
                    var all = UnityEngine.Resources.FindObjectsOfTypeAll<TMProOld.TMP_FontAsset>();
                    if (all != null && all.Length > 0)
                        _cachedFallbackFontAsset = all[0];
                }
                if (_cachedFallbackFontAsset != null)
                {
                    var clone = UnityEngine.Object.Instantiate(_cachedFallbackFontAsset);
                    if (customFont != null)
                        clone.name = _cachedFallbackFontAsset.name + "_" + customFont.name;
                    return clone;
                }
            }
            catch (System.Exception ex)
            {
                SilksongMobileAPI.SilksongMobileAPIPlugin.LogApiCatch("FontAssetBuilder", "ResolveFallbackTmpFontAsset", ex);
            }
            return _cachedFallbackFontAsset;
        }

        /// <summary>Attempts to construct a Unity <see cref="UnityEngine.Font"/> from <paramref name="path"/> and returns a cloned fallback <see cref="TMProOld.TMP_FontAsset"/>.</summary>
        public static TMProOld.TMP_FontAsset Build(UnityEngine.Font baseFont, string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && System.IO.File.Exists(path))
                {
                    var loadedFont = new UnityEngine.Font(path);
                    return ResolveFallbackTmpFontAsset(loadedFont ?? baseFont);
                }
            }
            catch (System.Exception ex)
            {
                SilksongMobileAPI.SilksongMobileAPIPlugin.LogApiCatch("FontAssetBuilder", "Build.Path", ex);
            }
            return ResolveFallbackTmpFontAsset(baseFont);
        }

        /// <summary>Returns a cloned fallback <see cref="TMProOld.TMP_FontAsset"/> (raw TTF byte loading is bypassed on mobile).</summary>
        public static TMProOld.TMP_FontAsset Build(UnityEngine.Font baseFont, byte[] bytes)
        {
            return ResolveFallbackTmpFontAsset(baseFont);
        }
    }
}

// ============================================================================
// Steamworks: Offline Steamworks.NET API stubs for Android
// ============================================================================
namespace Steamworks
{
    /// <summary>Value-type Steam user/lobby identifier shim wrapping a 64-bit SteamID.</summary>
    [Serializable]
    public struct CSteamID : IEquatable<CSteamID>, IComparable<CSteamID>
    {
        /// <summary>Sentinel empty/invalid SteamID (0).</summary>
        public static readonly CSteamID Nil = new CSteamID(0UL);
        /// <summary>Raw 64-bit SteamID value.</summary>
        public ulong m_SteamID;

        /// <summary>Initializes a <see cref="CSteamID"/> from its raw 64-bit representation.</summary>
        public CSteamID(ulong ulSteamID)
        {
            m_SteamID = ulSteamID;
        }

        /// <summary>Returns true when <see cref="m_SteamID"/> is non-zero.</summary>
        public bool IsValid() => m_SteamID != 0UL;
        /// <summary>Formats the raw 64-bit SteamID as a decimal string.</summary>
        public override string ToString() => m_SteamID.ToString();
        /// <summary>Checks equality against another boxed <see cref="CSteamID"/>.</summary>
        public override bool Equals(object other) => other is CSteamID id && m_SteamID == id.m_SteamID;
        /// <summary>Returns the hash code of <see cref="m_SteamID"/>.</summary>
        public override int GetHashCode() => m_SteamID.GetHashCode();
        /// <summary>Checks equality against another <see cref="CSteamID"/>.</summary>
        public bool Equals(CSteamID other) => m_SteamID == other.m_SteamID;
        /// <summary>Compares two SteamIDs numerically.</summary>
        public int CompareTo(CSteamID other) => m_SteamID.CompareTo(other.m_SteamID);
        /// <summary>Equality operator comparing raw SteamIDs.</summary>
        public static bool operator ==(CSteamID x, CSteamID y) => x.m_SteamID == y.m_SteamID;
        /// <summary>Inequality operator comparing raw SteamIDs.</summary>
        public static bool operator !=(CSteamID x, CSteamID y) => x.m_SteamID != y.m_SteamID;
        /// <summary>Explicitly converts a raw 64-bit integer to <see cref="CSteamID"/>.</summary>
        public static explicit operator CSteamID(ulong value) => new CSteamID(value);
        /// <summary>Explicitly converts a <see cref="CSteamID"/> to its raw 64-bit integer.</summary>
        public static explicit operator ulong(CSteamID that) => that.m_SteamID;
    }

    /// <summary>Handle shim representing an asynchronous Steamworks API call.</summary>
    public struct SteamAPICall_t : IEquatable<SteamAPICall_t>, IComparable<SteamAPICall_t>
    {
        /// <summary>Sentinel invalid call handle (0).</summary>
        public static readonly SteamAPICall_t Invalid = new SteamAPICall_t(0UL);
        /// <summary>Raw 64-bit Steam API call handle.</summary>
        public ulong m_SteamAPICall;
        /// <summary>Initializes a <see cref="SteamAPICall_t"/> from its raw handle value.</summary>
        public SteamAPICall_t(ulong value) { m_SteamAPICall = value; }
        /// <summary>Checks equality against another <see cref="SteamAPICall_t"/>.</summary>
        public bool Equals(SteamAPICall_t other) => m_SteamAPICall == other.m_SteamAPICall;
        /// <summary>Compares two API call handles numerically.</summary>
        public int CompareTo(SteamAPICall_t other) => m_SteamAPICall.CompareTo(other.m_SteamAPICall);
    }

    /// <summary>Steamworks generic result code enum shim.</summary>
    public enum EResult
    {
        k_EResultNone = 0,
        k_EResultOK = 1,
        k_EResultFail = 2
    }

    /// <summary>Steam matchmaking lobby visibility enum shim.</summary>
    public enum ELobbyType
    {
        k_ELobbyTypePrivate = 0,
        k_ELobbyTypeFriendsOnly = 1,
        k_ELobbyTypePublic = 2,
        k_ELobbyTypeInvisible = 3
    }

    /// <summary>Steam P2P packet transmission reliability mode enum shim.</summary>
    public enum EP2PSend
    {
        k_EP2PSendUnreliable = 0,
        k_EP2PSendUnreliableNoDelay = 1,
        k_EP2PSendReliable = 2,
        k_EP2PSendReliableWithBuffering = 3
    }

    /// <summary>Steam P2P session error enum shim.</summary>
    public enum EP2PSessionError
    {
        k_EP2PSessionErrorNone = 0,
        k_EP2PSessionErrorNotRunningApp = 1,
        k_EP2PSessionErrorNoRightsToApp = 2,
        k_EP2PSessionErrorDestinationNotLoggedIn = 3,
        k_EP2PSessionErrorTimeout = 4,
        k_EP2PSessionErrorMax = 5
    }

    /// <summary>Steam Input glyph size enum shim.</summary>
    public enum ESteamInputGlyphSize
    {
        k_ESteamInputGlyphSize_Small = 0,
        k_ESteamInputGlyphSize_Medium = 1,
        k_ESteamInputGlyphSize_Large = 2,
        k_ESteamInputGlyphSize_Count = 3
    }

    /// <summary>Steam Input controller hardware classification enum shim.</summary>
    public enum ESteamInputType
    {
        k_ESteamInputType_Unknown = 0,
        k_ESteamInputType_SteamController = 1,
        k_ESteamInputType_XBox360Controller = 2,
        k_ESteamInputType_XBoxOneController = 3,
        k_ESteamInputType_GenericGamepad = 4,
        k_ESteamInputType_PS4Controller = 5,
        k_ESteamInputType_AppleMFiController = 6,
        k_ESteamInputType_AndroidController = 7,
        k_ESteamInputType_SwitchJoyConPair = 8,
        k_ESteamInputType_SwitchJoyConSingle = 9,
        k_ESteamInputType_SwitchProController = 10,
        k_ESteamInputType_MobileTouch = 11,
        k_ESteamInputType_PS3Controller = 12,
        k_ESteamInputType_PS5Controller = 13,
        k_ESteamInputType_SteamDeckController = 14
    }

    /// <summary>Steam Input action origin enum shim.</summary>
    public enum EInputActionOrigin
    {
        k_EInputActionOrigin_None = 0
    }

    /// <summary>Steam Input controller handle shim.</summary>
    public struct InputHandle_t
    {
        public ulong m_InputHandle;
        public InputHandle_t(ulong v) { m_InputHandle = v; }
    }

    /// <summary>Steam Input action set handle shim.</summary>
    public struct InputActionSetHandle_t
    {
        public ulong m_InputActionSetHandle;
        public InputActionSetHandle_t(ulong v) { m_InputActionSetHandle = v; }
    }

    /// <summary>Steam Input digital action handle shim.</summary>
    public struct InputDigitalActionHandle_t
    {
        public ulong m_InputDigitalActionHandle;
        public InputDigitalActionHandle_t(ulong v) { m_InputDigitalActionHandle = v; }
    }

    /// <summary>Steam Input digital action state payload shim.</summary>
    public struct InputDigitalActionData_t
    {
        public byte bState;
        public byte bActive;
    }

    /// <summary>Steam Input configuration loaded callback struct shim.</summary>
    public struct SteamInputConfigurationLoaded_t
    {
        public uint m_unAppID;
        public InputHandle_t m_ulDeviceHandle;
        public ulong m_ulMappingCreator;
        public uint m_unMajorRevision;
        public uint m_unMinorRevision;
        public bool m_bUsesSteamInputAPI;
        public bool m_bUsesGamepadAPI;
    }

    /// <summary>Offline no-op stub for <c>Steamworks.SteamInput</c> returning inactive/empty controller data.</summary>
    public static class SteamInput
    {
        /// <summary>Reports Steam Input as unavailable on Android (false).</summary>
        public static bool Init(bool bExplicitlyCallRunFrame = false) => false;
        /// <summary>No-op frame poll stub.</summary>
        public static void RunFrame(bool bReservedValue = true) { }
        /// <summary>Returns 0 connected Steam Input controllers.</summary>
        public static int GetConnectedControllers(InputHandle_t[] handlesOut) => 0;
        /// <summary>Returns a default zero action-set handle.</summary>
        public static InputActionSetHandle_t GetActionSetHandle(string pszActionSetName) => default;
        /// <summary>No-op action-set activation stub.</summary>
        public static void ActivateActionSet(InputHandle_t inputHandle, InputActionSetHandle_t actionSetHandle) { }
        /// <summary>Returns a default zero digital action handle.</summary>
        public static InputDigitalActionHandle_t GetDigitalActionHandle(string pszActionName) => default;
        /// <summary>Returns default inactive digital action state.</summary>
        public static InputDigitalActionData_t GetDigitalActionData(InputHandle_t inputHandle, InputDigitalActionHandle_t digitalActionHandle) => default;
        /// <summary>Returns 0 digital action origins.</summary>
        public static int GetDigitalActionOrigins(InputHandle_t inputHandle, InputActionSetHandle_t actionSetHandle, InputDigitalActionHandle_t digitalActionHandle, EInputActionOrigin[] originsOut) => 0;
        /// <summary>Returns empty glyph path string.</summary>
        public static string GetGlyphPNGForActionOrigin(EInputActionOrigin eOrigin, ESteamInputGlyphSize eSize, uint unFlags) => "";
        /// <summary>Returns empty origin label string.</summary>
        public static string GetStringForActionOrigin(EInputActionOrigin eOrigin) => "";
        /// <summary>Returns <see cref="ESteamInputType.k_ESteamInputType_Unknown"/>.</summary>
        public static ESteamInputType GetInputTypeForHandle(InputHandle_t inputHandle) => ESteamInputType.k_ESteamInputType_Unknown;
    }

    /// <summary>Steam lobby creation callback payload shim.</summary>
    public struct LobbyCreated_t
    {
        public EResult m_eResult;
        public ulong m_ulSteamIDLobby;
    }

    /// <summary>Steam lobby entry callback payload shim.</summary>
    public struct LobbyEnter_t
    {
        public ulong m_ulSteamIDLobby;
        public uint m_rgfChatPermissions;
        public bool m_bLocked;
        public uint m_EChatRoomEnterResponse;
    }

    /// <summary>Steam lobby search result payload shim.</summary>
    public struct LobbyMatchList_t
    {
        public uint m_nLobbiesMatching;
    }

    /// <summary>Steam lobby invite-join request payload shim.</summary>
    public struct GameLobbyJoinRequested_t
    {
        public CSteamID m_steamIDLobby;
        public CSteamID m_steamIDFriend;
    }

    /// <summary>Steam rich presence join request payload shim.</summary>
    public struct GameRichPresenceJoinRequested_t
    {
        public CSteamID m_steamIDFriend;
        public string m_rgchConnect;
    }

    /// <summary>Steam P2P session request callback payload shim.</summary>
    public struct P2PSessionRequest_t
    {
        public CSteamID m_steamIDRemote;
    }

    /// <summary>Steam P2P connection failure callback payload shim.</summary>
    public struct P2PSessionConnectFail_t
    {
        public CSteamID m_steamIDRemote;
        public byte m_eP2PSessionError;
    }

    /// <summary>No-op Steamworks <c>Callback&lt;T&gt;</c> subscription stub.</summary>
    public sealed class Callback<T> : IDisposable
    {
        /// <summary>Callback handler signature for event <typeparamref name="T"/>.</summary>
        public delegate void DispatchDelegate(T param);
        /// <summary>Creates a dummy <see cref="Callback{T}"/> without registering native callbacks.</summary>
        public static Callback<T> Create(DispatchDelegate func) => new Callback<T>();
        /// <summary>No-op disposal stub.</summary>
        public void Dispose() { }
        /// <summary>No-op unregistration stub.</summary>
        public void Unregister() { }
    }

    /// <summary>No-op Steamworks <c>CallResult&lt;T&gt;</c> async result handle stub.</summary>
    public sealed class CallResult<T> : IDisposable
    {
        /// <summary>Async completion handler signature for result <typeparamref name="T"/>.</summary>
        public delegate void APIDispatchDelegate(T param, bool bIOFailure);
        /// <summary>Creates a dummy <see cref="CallResult{T}"/> instance.</summary>
        public static CallResult<T> Create(APIDispatchDelegate func = null) => new CallResult<T>();
        /// <summary>No-op call-handle binding stub.</summary>
        public void Set(SteamAPICall_t hAPICall, APIDispatchDelegate func = null) { }
        /// <summary>Always returns false because no Steam IPC calls run on Android.</summary>
        public bool IsActive() => false;
        /// <summary>No-op cancel stub.</summary>
        public void Cancel() { }
        /// <summary>No-op disposal stub.</summary>
        public void Dispose() { }
    }

    /// <summary>Steamworks native struct-packing check stub returning false.</summary>
    public static class Packsize
    {
        public static bool Test() => false;
    }

    /// <summary>Offline Steamworks <c>SteamAPI</c> lifecycle stub reporting Steam as inactive.</summary>
    public static class SteamAPI
    {
        public static bool Init() => false;
        public static void Shutdown() { }
        public static void RunCallbacks() { }
        public static bool IsSteamRunning() => false;
    }

    /// <summary>Offline <c>SteamUser</c> stub returning <see cref="CSteamID.Nil"/>.</summary>
    public static class SteamUser
    {
        public static CSteamID GetSteamID() => CSteamID.Nil;
    }

    /// <summary>Offline <c>SteamFriends</c> stub providing placeholder persona names and no-op rich presence.</summary>
    public static class SteamFriends
    {
        public static string GetPersonaName() => "MobilePlayer";
        public static string GetFriendPersonaName(CSteamID steamIDFriend) => "Player";
        public static bool SetRichPresence(string pchKey, string pchValue) => false;
        public static void ClearRichPresence() { }
        public static void ActivateGameOverlayInviteDialog(CSteamID steamIDLobby) { }
    }

    /// <summary>Offline <c>SteamMatchmaking</c> stub returning invalid call handles and empty lobby metadata.</summary>
    public static class SteamMatchmaking
    {
        public static SteamAPICall_t CreateLobby(ELobbyType eLobbyType, int cMaxMembers) => SteamAPICall_t.Invalid;
        public static SteamAPICall_t JoinLobby(CSteamID steamIDLobby) => SteamAPICall_t.Invalid;
        public static void LeaveLobby(CSteamID steamIDLobby) { }
        public static CSteamID GetLobbyOwner(CSteamID steamIDLobby) => CSteamID.Nil;
        public static int GetNumLobbyMembers(CSteamID steamIDLobby) => 0;
        public static CSteamID GetLobbyMemberByIndex(CSteamID steamIDLobby, int iMember) => CSteamID.Nil;
        public static bool SetLobbyData(CSteamID steamIDLobby, string pchKey, string pchValue) => false;
        public static string GetLobbyData(CSteamID steamIDLobby, string pchKey) => "";
    }

    /// <summary>Offline <c>SteamNetworking</c> P2P stub returning false / zero packet sizes.</summary>
    public static class SteamNetworking
    {
        public static bool SendP2PPacket(CSteamID steamIDRemote, byte[] pubData, uint cubData, EP2PSend eP2PSendType, int nChannel = 0) => false;
        public static bool IsP2PPacketAvailable(out uint pcubMsgSize, int nChannel = 0) { pcubMsgSize = 0; return false; }
        public static bool ReadP2PPacket(byte[] pubDest, uint cubDest, out uint pcubMsgSize, out CSteamID psteamIDRemote, int nChannel = 0)
        {
            pcubMsgSize = 0;
            psteamIDRemote = CSteamID.Nil;
            return false;
        }
        public static bool AcceptP2PSessionWithUser(CSteamID steamIDRemote) => false;
        public static bool CloseP2PSessionWithUser(CSteamID steamIDRemote) => false;
    }
}

// ============================================================================
// AssetHelperLib.BundleTools: Scene-to-AssetBundle metadata lookup shims
// ============================================================================
namespace AssetHelperLib.BundleTools
{
    /// <summary>Metadata model describing a GameObject inside an AssetBundle scene.</summary>
    public class GameObjectInfo
    {
        public string Name { get; set; } = string.Empty;
        public string Path { get; set; } = string.Empty;
        public string SceneName { get; set; } = string.Empty;
    }

    /// <summary>Metadata model associating a scene name with its AssetBundle name and GameObjects.</summary>
    public class SceneBundleInfo
    {
        public string SceneName { get; set; } = string.Empty;
        public string BundleName { get; set; } = string.Empty;
        public System.Collections.Generic.List<GameObjectInfo> GameObjects { get; set; } = new System.Collections.Generic.List<GameObjectInfo>();
    }

    /// <summary>Case-insensitive lookup table mapping scene names to <see cref="SceneBundleInfo"/> entries.</summary>
    public class GameObjectLookup
    {
        public System.Collections.Generic.Dictionary<string, SceneBundleInfo> Scenes { get; set; } =
            new System.Collections.Generic.Dictionary<string, SceneBundleInfo>(System.StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Shims <c>AssetHelperLib.BundleTools.BundleUtils</c> by reflecting <c>Silksong.AssetHelper</c>'s
    /// internal <c>BundleMetadata._sceneBundleNameToSceneName</c> dictionary when loaded.
    /// </summary>
    public static class BundleUtils
    {
        private static GameObjectLookup _cachedLookup;

        /// <summary>
        /// Builds and caches a <see cref="GameObjectLookup"/> from <c>Silksong.AssetHelper.Internal.BundleMetadata</c>
        /// across loaded assemblies, returning an empty table if AssetHelper is absent.
        /// </summary>
        public static GameObjectLookup LoadGameObjectLookup()
        {
            if (_cachedLookup != null) return _cachedLookup;
            _cachedLookup = new GameObjectLookup();
            try
            {
                foreach (var asm in global::SilksongMobileAPI.HarmonyBridge.GetCachedLoadedAssemblies())
                {
                    if (asm == null) continue;
                    var bmType = asm.GetType("Silksong.AssetHelper.Internal.BundleMetadata", false);
                    if (bmType != null)
                    {
                        var f = bmType.GetField("_sceneBundleNameToSceneName", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
                        if (f?.GetValue(null) is System.Collections.IDictionary dict)
                        {
                            foreach (System.Collections.DictionaryEntry de in dict)
                            {
                                string bundleName = de.Key as string ?? "";
                                string sceneName = de.Value as string ?? "";
                                if (!string.IsNullOrEmpty(sceneName) && !_cachedLookup.Scenes.ContainsKey(sceneName))
                                {
                                    _cachedLookup.Scenes[sceneName] = new SceneBundleInfo
                                    {
                                        SceneName = sceneName,
                                        BundleName = bundleName
                                    };
                                }
                            }
                        }
                        break;
                    }
                }
            }
            catch (System.Exception __apiEx_23) { SilksongMobileAPI.SilksongMobileAPIPlugin.LogApiCatch("BepInExShims", "L3521", __apiEx_23); }
            return _cachedLookup;
        }
    }
}

// ============================================================================
// System.Security* & BepInEx.Logging stubs
// ============================================================================
namespace System.Security
{
    /// <summary>Legacy CAS attribute shim allowing modules/assemblies with unverifiable IL metadata to resolve.</summary>
    [AttributeUsage(AttributeTargets.Module | AttributeTargets.Assembly, AllowMultiple = true, Inherited = false)]
    public sealed class UnverifiableCodeAttribute : Attribute
    {
        public UnverifiableCodeAttribute() { }
    }
}

namespace System.Security.Permissions
{
    /// <summary>Legacy Code Access Security action enum shim.</summary>
    public enum SecurityAction
    {
        Demand = 2,
        Assert = 3,
        Deny = 4,
        PermitOnly = 5,
        LinkDemand = 6,
        InheritanceDemand = 7,
        RequestMinimum = 8,
        RequestOptional = 9,
        RequestRefuse = 10
    }

    /// <summary>Legacy CAS security permission attribute shim (commonly emitted with <c>SkipVerification = true</c>).</summary>
    [AttributeUsage(AttributeTargets.Assembly | AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Constructor | AttributeTargets.Method, AllowMultiple = true, Inherited = false)]
    public sealed class SecurityPermissionAttribute : Attribute
    {
        public SecurityAction Action { get; set; }
        public bool SkipVerification { get; set; }
        public SecurityPermissionAttribute(SecurityAction action) { Action = action; }
    }
}

namespace BepInEx.Logging
{
    /// <summary>No-op <see cref="IDisposable"/> shim for BepInEx's <c>UnityLogListener</c>.</summary>
    public class UnityLogListener : IDisposable
    {
        /// <summary>No-op disposal stub.</summary>
        public void Dispose() { }
    }
}

// ============================================================================
// SilksongMobileAPI.IO & EnumerationOptionsCompat: .NET Core Directory polyfills
// ============================================================================
namespace SilksongMobileAPI.IO
{
    /// <summary>Wildcard matching algorithm polyfill enum mirroring <c>System.IO.MatchType</c>.</summary>
    public enum MatchType
    {
        Simple = 0,
        Win32 = 1
    }

    /// <summary>Case-sensitivity option polyfill enum mirroring <c>System.IO.MatchCasing</c>.</summary>
    public enum MatchCasing
    {
        PlatformDefault = 0,
        CaseSensitive = 1,
        CaseInsensitive = 2
    }

    /// <summary>Polyfill options class mirroring .NET Core's <c>System.IO.EnumerationOptions</c> for Cecil-redirected calls.</summary>
    public class EnumerationOptions
    {
        public bool RecurseSubdirectories { get; set; }
        public bool IgnoreInaccessible { get; set; } = true;
        public int BufferSize { get; set; }
        public System.IO.FileAttributes AttributesToSkip { get; set; } = System.IO.FileAttributes.Hidden | System.IO.FileAttributes.System;
        public MatchType MatchType { get; set; }
        public MatchCasing MatchCasing { get; set; }
        public int MaxRecursionDepth { get; set; } = int.MaxValue;
        public bool ReturnSpecialDirectories { get; set; }

        public EnumerationOptions() { }
    }
}

namespace SilksongMobileAPI
{
    /// <summary>
    /// Cecil-redirect target providing <c>Directory.GetFiles</c>/<c>GetDirectories</c>/<c>GetFileSystemEntries</c>
    /// overloads accepting <see cref="SilksongMobileAPI.IO.EnumerationOptions"/> on .NET Standard 2.0/Unity.
    /// </summary>
    public static class EnumerationOptionsCompat
    {
        /// <summary>
        /// Evaluates glob wildcards (<c>*</c> and <c>?</c>) against <paramref name="fileName"/> using fast literal/extension
        /// checks first and regex fallback for complex patterns.
        /// </summary>
        private static bool WildcardMatches(string fileName, string pattern, bool ignoreCase)
        {
            if (string.IsNullOrEmpty(pattern) || pattern == "*" || pattern == "*.*")
                return true;
            if (string.IsNullOrEmpty(fileName))
                return false;

            StringComparison cmp = ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (pattern.IndexOf('*') < 0 && pattern.IndexOf('?') < 0)
                return string.Equals(fileName, pattern, cmp);

            // Fast path for simple "*.ext" suffix filters without converting to Regex.
            if (pattern.StartsWith("*.", StringComparison.Ordinal) && pattern.IndexOf('*', 2) < 0 && pattern.IndexOf('?') < 0)
            {
                string ext = pattern.Substring(1);
                return fileName.EndsWith(ext, cmp);
            }

            string regexPattern = "^" + System.Text.RegularExpressions.Regex.Escape(pattern)
                .Replace("\\*", ".*")
                .Replace("\\?", ".") + "$";
            var opts = ignoreCase
                ? System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant
                : System.Text.RegularExpressions.RegexOptions.CultureInvariant;
            return System.Text.RegularExpressions.Regex.IsMatch(fileName, regexPattern, opts);
        }

        /// <summary>Lists matching file paths in <paramref name="path"/> honoring recursion and case-sensitivity from <paramref name="options"/>.</summary>
        public static string[] Directory_GetFiles(string path, string searchPattern, SilksongMobileAPI.IO.EnumerationOptions options)
        {
            if (string.IsNullOrEmpty(path) || !System.IO.Directory.Exists(path))
                return Array.Empty<string>();
            try
            {
                bool recurse = options != null && options.RecurseSubdirectories;
                bool ignoreCase = options == null || options.MatchCasing != SilksongMobileAPI.IO.MatchCasing.CaseSensitive;
                var searchOpt = recurse ? System.IO.SearchOption.AllDirectories : System.IO.SearchOption.TopDirectoryOnly;
                if (!ignoreCase)
                    return System.IO.Directory.GetFiles(path, string.IsNullOrEmpty(searchPattern) ? "*" : searchPattern, searchOpt);

                // Android/Linux filesystems are case-sensitive natively, so filter "*" manually for case-insensitive matching.
                var all = System.IO.Directory.GetFiles(path, "*", searchOpt);
                if (string.IsNullOrEmpty(searchPattern) || searchPattern == "*" || searchPattern == "*.*")
                    return all;

                var list = new System.Collections.Generic.List<string>(all.Length);
                for (int i = 0; i < all.Length; i++)
                {
                    string fn = System.IO.Path.GetFileName(all[i]);
                    if (WildcardMatches(fn, searchPattern, true))
                        list.Add(all[i]);
                }
                return list.ToArray();
            }
            catch
            {
                return Array.Empty<string>();
            }
        }

        /// <summary>Enumerable wrapper delegating to <see cref="Directory_GetFiles"/>.</summary>
        public static System.Collections.Generic.IEnumerable<string> Directory_EnumerateFiles(string path, string searchPattern, SilksongMobileAPI.IO.EnumerationOptions options)
        {
            return Directory_GetFiles(path, searchPattern, options);
        }

        /// <summary>Lists matching subdirectory paths in <paramref name="path"/> honoring recursion and case-sensitivity from <paramref name="options"/>.</summary>
        public static string[] Directory_GetDirectories(string path, string searchPattern, SilksongMobileAPI.IO.EnumerationOptions options)
        {
            if (string.IsNullOrEmpty(path) || !System.IO.Directory.Exists(path))
                return Array.Empty<string>();
            try
            {
                bool recurse = options != null && options.RecurseSubdirectories;
                bool ignoreCase = options == null || options.MatchCasing != SilksongMobileAPI.IO.MatchCasing.CaseSensitive;
                var searchOpt = recurse ? System.IO.SearchOption.AllDirectories : System.IO.SearchOption.TopDirectoryOnly;
                if (!ignoreCase)
                    return System.IO.Directory.GetDirectories(path, string.IsNullOrEmpty(searchPattern) ? "*" : searchPattern, searchOpt);

                var all = System.IO.Directory.GetDirectories(path, "*", searchOpt);
                if (string.IsNullOrEmpty(searchPattern) || searchPattern == "*")
                    return all;

                var list = new System.Collections.Generic.List<string>(all.Length);
                for (int i = 0; i < all.Length; i++)
                {
                    string dn = System.IO.Path.GetFileName(all[i]);
                    if (WildcardMatches(dn, searchPattern, true))
                        list.Add(all[i]);
                }
                return list.ToArray();
            }
            catch
            {
                return Array.Empty<string>();
            }
        }

        /// <summary>Enumerable wrapper delegating to <see cref="Directory_GetDirectories"/>.</summary>
        public static System.Collections.Generic.IEnumerable<string> Directory_EnumerateDirectories(string path, string searchPattern, SilksongMobileAPI.IO.EnumerationOptions options)
        {
            return Directory_GetDirectories(path, searchPattern, options);
        }

        /// <summary>Combines <see cref="Directory_GetDirectories"/> and <see cref="Directory_GetFiles"/> results into one array.</summary>
        public static string[] Directory_GetFileSystemEntries(string path, string searchPattern, SilksongMobileAPI.IO.EnumerationOptions options)
        {
            var files = Directory_GetFiles(path, searchPattern, options);
            var dirs = Directory_GetDirectories(path, searchPattern, options);
            var combined = new string[files.Length + dirs.Length];
            Array.Copy(dirs, 0, combined, 0, dirs.Length);
            Array.Copy(files, 0, combined, dirs.Length, files.Length);
            return combined;
        }

        /// <summary>Enumerable wrapper delegating to <see cref="Directory_GetFileSystemEntries"/>.</summary>
        public static System.Collections.Generic.IEnumerable<string> Directory_EnumerateFileSystemEntries(string path, string searchPattern, SilksongMobileAPI.IO.EnumerationOptions options)
        {
            return Directory_GetFileSystemEntries(path, searchPattern, options);
        }
    }
}

// ============================================================================
// MonoDetour.*: MonoDetour hook framework shims bridged to RuntimeHybridCLRAdapterBuilder
// ============================================================================
namespace MonoDetour.DetourTypes
{
    /// <summary>Control-flow directive enum used by MonoDetour prefix hooks.</summary>
    public enum ReturnFlow
    {
        None = 0,
        SkipOriginal = 1,
        HardReturn = 2
    }
}

namespace MonoDetour.Cil
{
    /// <summary>Placeholder IL manipulation context passed to MonoDetour CIL manipulator delegates.</summary>
    public class ILManipulationInfo
    {
        /// <summary>Delegate signature for MonoDetour IL manipulators.</summary>
        public delegate void Manipulator(ILManipulationInfo info);
    }
}

namespace MonoDetour.DetourTypes
{
    /// <summary>Marker/holder interface implemented by MonoDetour detour applier types.</summary>
    public interface IMonoDetourHookApplier
    {
        MonoDetour.MonoDetourHook Hook { get; set; }
    }

    /// <summary>Applier tag indicating a prefix detour executed before the target method.</summary>
    public class PrefixDetour : IMonoDetourHookApplier
    {
        public MonoDetour.MonoDetourHook Hook { get; set; }
    }

    /// <summary>Applier tag indicating a postfix detour executed after the target method.</summary>
    public class PostfixDetour : IMonoDetourHookApplier
    {
        public MonoDetour.MonoDetourHook Hook { get; set; }
    }

    /// <summary>Applier tag indicating an IL hook detour (no-op on HybridCLR).</summary>
    public class ILHookDetour : IMonoDetourHookApplier
    {
        public MonoDetour.MonoDetourHook Hook { get; set; }
    }
}

namespace MonoDetour.Logging
{
    /// <summary>Interface shim for MonoDetour log filter sources.</summary>
    public interface IMonoDetourLogSource
    {
        int LogFilter { get; set; }
    }

    /// <summary>Static logger shim forwarding MonoDetour log entries to IRIS's diagnostic log.</summary>
    public static class MonoDetourLogger
    {
        public static int GlobalFilter { get; set; }
        public static int OverrideFilter { get; set; }
        public static bool LogToConsole { get; set; }
        /// <summary>Logs non-empty <paramref name="message"/> via <see cref="SilksongMobileAPI.SilksongMobileAPIPlugin.LogDiagnosticInfo"/>.</summary>
        public static void Log(int channel, string message)
        {
            if (!string.IsNullOrEmpty(message))
                SilksongMobileAPI.SilksongMobileAPIPlugin.LogDiagnosticInfo($"[MonoDetour] {message}");
        }
    }
}

namespace MonoDetour
{
    /// <summary>Marker interface for MonoDetour HookGen target wrapper types.</summary>
    public interface IMonoDetourTargets { }

    /// <summary>Lifecycle contract for an individual MonoDetour hook.</summary>
    public interface IMonoDetourHook : IDisposable
    {
        void Apply();
        void Undo();
    }

    /// <summary>Read-only metadata view of a <see cref="MonoDetourHook"/>.</summary>
    public interface IReadOnlyMonoDetourHook
    {
        MethodBase Target { get; }
        MethodInfo Manipulator { get; }
        Delegate ManipulatorDelegate { get; }
        MonoDetourManager Owner { get; }
        MonoDetourConfig Config { get; }
        bool IsValid { get; }
        bool IsApplied { get; }
    }

    /// <summary>Marks parameterless static methods discovered and invoked by <see cref="MonoDetourManager.InvokeHookInitializers(Assembly, bool)"/>.</summary>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
    public sealed class MonoDetourHookInitializeAttribute : Attribute
    {
        public MonoDetourHookInitializeAttribute() { }
    }

    /// <summary>Ordering and priority configuration for <see cref="MonoDetourHook"/> registration.</summary>
    public class MonoDetourConfig
    {
        public int Priority { get; private set; }
        public IEnumerable<string> Before { get; private set; }
        public IEnumerable<string> After { get; private set; }
        public string OverrideId { get; private set; }

        /// <summary>Creates a hook ordering configuration.</summary>
        public MonoDetourConfig(int priority = 0, IEnumerable<string> before = null, IEnumerable<string> after = null, string overrideId = null)
        {
            Priority = priority;
            Before = before ?? Array.Empty<string>();
            After = after ?? Array.Empty<string>();
            OverrideId = overrideId;
        }

        public MonoDetourConfig WithPriority(int priority) { Priority = priority; return this; }
        public MonoDetourConfig WithBefore(IEnumerable<string> before) { Before = before; return this; }
        public MonoDetourConfig WithBefore(params string[] before) { Before = before; return this; }
        public MonoDetourConfig WithAfter(IEnumerable<string> after) { After = after; return this; }
        public MonoDetourConfig WithAfter(params string[] after) { After = after; return this; }
        public MonoDetourConfig AddBefore(IEnumerable<string> before) => this;
        public MonoDetourConfig AddBefore(params string[] before) => this;
        public MonoDetourConfig AddAfter(IEnumerable<string> after) => this;
        public MonoDetourConfig AddAfter(params string[] after) => this;
    }

    /// <summary>
    /// Represents a single MonoDetour hook and routes Prefix/Postfix detours through
    /// <see cref="SilksongMobileAPI.RuntimeHybridCLRAdapterBuilder"/> on Android.
    /// </summary>
    public class MonoDetourHook : IMonoDetourHook, IReadOnlyMonoDetourHook
    {
        public MethodBase Target { get; }
        public MethodInfo Manipulator { get; }
        public Delegate ManipulatorDelegate { get; }
        public Type ApplierType { get; }
        public MonoDetourManager Owner { get; }
        public MonoDetourConfig Config { get; }
        public bool IsValid => Target != null && Manipulator != null;
        public bool IsApplied { get; private set; }

        /// <summary>Initializes the hook metadata and immediately calls <see cref="Apply"/> when <paramref name="applyByDefault"/> is true.</summary>
        public MonoDetourHook(
            MethodBase target,
            MethodInfo manipulator,
            Delegate manipulatorDelegate,
            Type applierType,
            MonoDetourManager owner = null,
            MonoDetourConfig config = null,
            bool applyByDefault = true)
        {
            Target = target;
            Manipulator = manipulator ?? manipulatorDelegate?.Method;
            ManipulatorDelegate = manipulatorDelegate;
            ApplierType = applierType;
            Owner = owner;
            Config = config;
            if (applyByDefault) Apply();
        }

        /// <summary>
        /// Registers Prefix or Postfix detours with <see cref="SilksongMobileAPI.RuntimeHybridCLRAdapterBuilder.RegisterOrUpdateHookChain"/>
        /// based on <see cref="ApplierType"/> name.
        /// </summary>
        public void Apply()
        {
            if (IsApplied || Target == null || Manipulator == null) return;
            IsApplied = true;
            try
            {
                string modName = Owner?.Id ?? Manipulator.DeclaringType?.Assembly?.GetName()?.Name ?? "MonoDetourMod";
                string applierName = ApplierType?.Name ?? "";
                int prio = Config != null ? Config.Priority : HarmonyLib.Priority.Normal;
                if (applierName.IndexOf("Postfix", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    SilksongMobileAPI.RuntimeHybridCLRAdapterBuilder.RegisterOrUpdateHookChain(modName, Target, null, Manipulator, null, prio);
                }
                else if (applierName.IndexOf("Prefix", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    SilksongMobileAPI.RuntimeHybridCLRAdapterBuilder.RegisterOrUpdateHookChain(modName, Target, Manipulator, null, null, prio);
                }
            }
            catch (Exception ex)
            {
                SilksongMobileAPI.SilksongMobileAPIPlugin.LogApiCatch("MonoDetourHook", "Apply", ex);
            }
        }

        /// <summary>Unregisters the hook from <see cref="SilksongMobileAPI.RuntimeHybridCLRAdapterBuilder.RemovePatchFromChain"/>.</summary>
        public void Undo()
        {
            if (!IsApplied) return;
            IsApplied = false;
            try
            {
                if (Target != null && Manipulator != null)
                    SilksongMobileAPI.RuntimeHybridCLRAdapterBuilder.RemovePatchFromChain(Target, Manipulator, null);
            }
            catch { }
        }

        /// <summary>Calls <see cref="Undo"/> to detach the hook.</summary>
        public void Dispose() => Undo();
    }

    /// <summary>
    /// Owns and manages collections of <see cref="MonoDetourHook"/> instances and invokes <c>[MonoDetourHookInitialize]</c> entrypoints.
    /// </summary>
    public class MonoDetourManager : IDisposable
    {
        public string Id { get; }
        public int LogFilter { get; set; }
        private readonly List<MonoDetourHook> _hooks = new List<MonoDetourHook>();
        public IReadOnlyList<MonoDetourHook> Hooks => _hooks;
        public event Action<MonoDetourHook> OnHookThrew;

        /// <summary>Creates a manager identified by <paramref name="id"/> (defaulting to <c>"com.silksong.monodetour.bridge"</c>).</summary>
        public MonoDetourManager(string id = "com.silksong.monodetour.bridge")
        {
            Id = string.IsNullOrEmpty(id) ? "com.silksong.monodetour.bridge" : id;
        }

        /// <summary>Scans every loadable type in <paramref name="assembly"/> and executes <c>[MonoDetourHookInitialize]</c> methods.</summary>
        public static void InvokeHookInitializers(Assembly assembly, bool reportUnloadableTypes = true)
        {
            if (assembly == null) return;
            try
            {
                Type[] types;
                try { types = assembly.GetTypes(); }
                catch (ReflectionTypeLoadException rtle) { types = rtle.Types; }
                if (types == null) return;
                foreach (var t in types)
                {
                    if (t != null) InvokeHookInitializers(t, reportUnloadableTypes);
                }
            }
            catch (Exception ex)
            {
                SilksongMobileAPI.SilksongMobileAPIPlugin.LogApiCatch("MonoDetourManager", "InvokeHookInitializers(Assembly)", ex);
            }
        }

        /// <summary>
        /// Inspects declared static parameterless methods on <paramref name="type"/> via <see cref="CustomAttributeData"/>
        /// and invokes any decorated with <see cref="MonoDetourHookInitializeAttribute"/>.
        /// </summary>
        public static void InvokeHookInitializers(Type type, bool reportUnloadableTypes = true)
        {
            if (type == null) return;
            try
            {
                const BindingFlags F = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
                foreach (var m in type.GetMethods(F))
                {
                    if (m.GetParameters().Length != 0) continue;
                    bool hasInitAttr = false;
                    try
                    {
                        // Inspect CustomAttributeData by name to avoid instantiating missing attribute types under HybridCLR.
                        foreach (var ca in CustomAttributeData.GetCustomAttributes(m))
                        {
                            string caName = ca.AttributeType?.Name ?? "";
                            if (caName == "MonoDetourHookInitializeAttribute" || caName == "MonoDetourHookInitialize")
                            {
                                hasInitAttr = true;
                                break;
                            }
                        }
                    }
                    catch { }
                    if (hasInitAttr)
                    {
                        try { m.Invoke(null, null); }
                        catch (Exception ex) { SilksongMobileAPI.SilksongMobileAPIPlugin.LogModException(type.Assembly.GetName().Name, $"MonoDetourHookInitialize({type.FullName}.{m.Name})", ex); }
                    }
                }
            }
            catch (Exception ex)
            {
                SilksongMobileAPI.SilksongMobileAPIPlugin.LogApiCatch("MonoDetourManager", "InvokeHookInitializers(Type)", ex);
            }
        }

        /// <summary>Creates, registers, and optionally applies a typed <see cref="MonoDetourHook"/> using applier <typeparamref name="TApplier"/>.</summary>
        public MonoDetourHook Hook<TApplier>(MethodBase target, Delegate manipulator, MonoDetourConfig config = null, bool applyByDefault = true)
        {
            var hook = new MonoDetourHook(target, manipulator?.Method, manipulator, typeof(TApplier), this, config, applyByDefault);
            _hooks.Add(hook);
            return hook;
        }

        /// <summary>Generic overload specifying both applier type <typeparamref name="TApplier"/> and delegate type <typeparamref name="TDelegate"/>.</summary>
        public MonoDetourHook Hook<TApplier, TDelegate>(MethodBase target, TDelegate manipulator, MonoDetourConfig config = null, bool applyByDefault = true) where TDelegate : Delegate
        {
            var hook = new MonoDetourHook(target, manipulator?.Method, manipulator, typeof(TApplier), this, config, applyByDefault);
            _hooks.Add(hook);
            return hook;
        }

        /// <summary>Creates and registers a <see cref="MonoDetour.DetourTypes.PrefixDetour"/> hook by default.</summary>
        public MonoDetourHook Hook(MethodBase target, Delegate manipulator, MonoDetourConfig config = null, bool applyByDefault = true)
        {
            var hook = new MonoDetourHook(target, manipulator?.Method, manipulator, typeof(MonoDetour.DetourTypes.PrefixDetour), this, config, applyByDefault);
            _hooks.Add(hook);
            return hook;
        }

        /// <summary>Returns an unapplied <see cref="MonoDetour.DetourTypes.ILHookDetour"/> stub (runtime IL hooks are disabled on Android).</summary>
        public MonoDetourHook ILHook(MethodBase target, Delegate manipulator, MonoDetourConfig config = null, bool applyByDefault = true)
        {
            return new MonoDetourHook(target, manipulator?.Method, manipulator, typeof(MonoDetour.DetourTypes.ILHookDetour), this, config, false);
        }

        /// <summary>Applies all hooks tracked by this manager.</summary>
        public void HookAll()
        {
            ApplyHooks();
        }

        /// <summary>Calls <see cref="MonoDetourHook.Apply"/> on every hook in <see cref="_hooks"/>.</summary>
        public void ApplyHooks()
        {
            for (int i = 0; i < _hooks.Count; i++) _hooks[i]?.Apply();
        }

        /// <summary>Calls <see cref="MonoDetourHook.Undo"/> on every hook in <see cref="_hooks"/>.</summary>
        public void UndoHooks()
        {
            for (int i = 0; i < _hooks.Count; i++) _hooks[i]?.Undo();
        }

        /// <summary>Undoes and clears all hooks owned by this manager.</summary>
        public void DisposeHooks()
        {
            UndoHooks();
            _hooks.Clear();
        }

        /// <summary>Disposes all managed hooks.</summary>
        public void Dispose() => DisposeHooks();
    }
}

namespace MonoDetour.HookGen
{
    /// <summary>Source-generator attribute shim marking classes/structs that request HookGen wrappers for <see cref="TargetType"/>.</summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = true, Inherited = false)]
    public sealed class MonoDetourTargetsAttribute : Attribute
    {
        public Type TargetType { get; }
        public bool IncludeNestedTypes { get; set; }
        public string[] Members { get; set; }
        public string[] MemberNamePrefixes { get; set; }
        public string[] MemberNameSuffixes { get; set; }
        public bool GenerateControlFlowVariants { get; set; }

        public MonoDetourTargetsAttribute(Type targetType = null)
        {
            TargetType = targetType;
        }
    }

    /// <summary>Provides the shared default <see cref="MonoDetour.MonoDetourManager"/> instance for HookGen consumers.</summary>
    public static class DefaultMonoDetourManager
    {
        public static MonoDetour.MonoDetourManager Instance { get; } = new MonoDetour.MonoDetourManager("DefaultMonoDetourManager");
        public static MonoDetour.MonoDetourManager New() => Instance;
    }
}

// ============================================================================
// Silksong.FsmUtil.Actions & Silksong.FsmUtil: PlayMaker FSM patching helpers
// ============================================================================
namespace Silksong.FsmUtil.Actions
{
    /// <summary>
    /// PlayMaker <see cref="HutongGames.PlayMaker.FsmStateAction"/> executing a parameterized <see cref="Action{T}"/> on enter;
    /// skips auto-Finish when <see cref="Arg"/> is <c>base.Finish</c> so the delegate controls completion.
    /// </summary>
    public class DelegateAction<T> : HutongGames.PlayMaker.FsmStateAction
    {
        /// <summary>Delegate invoked when the state enters.</summary>
        public Action<T> Method;
        /// <summary>Argument passed to <see cref="Method"/> (often the action itself or its <c>Finish</c> callback).</summary>
        public T Arg;

        /// <summary>Clears the delegate reference and resets base state.</summary>
        public override void Reset()
        {
            Method = null;
            base.Reset();
        }

        /// <summary>Invokes <see cref="Method"/> if non-null and auto-finishes unless <see cref="Arg"/> is <c>base.Finish</c>.</summary>
        public override void OnEnter()
        {
            if (Method != null && Arg != null)
            {
                Method(Arg);
            }
            // When Arg is the Finish delegate itself, the callback is responsible for calling Finish().
            if (!(Arg is Action a) || a != new Action(base.Finish))
            {
                base.Finish();
            }
        }
    }

    /// <summary>
    /// PlayMaker <see cref="HutongGames.PlayMaker.FsmStateAction"/> executing a zero-arg <see cref="Action"/> on enter and optionally every frame.
    /// </summary>
    public class LambdaAction : HutongGames.PlayMaker.FsmStateAction
    {
        /// <summary>Callback invoked on state entry (and each frame if <see cref="EveryFrame"/> is true).</summary>
        public Action Method;
        /// <summary>Whether <see cref="Method"/> continues executing on <see cref="OnUpdate"/> instead of finishing immediately.</summary>
        public bool EveryFrame;

        /// <summary>Resets <see cref="Method"/> and <see cref="EveryFrame"/>.</summary>
        public override void Reset()
        {
            Method = null;
            EveryFrame = false;
            base.Reset();
        }

        /// <summary>Invokes <see cref="Method"/> and calls <c>Finish()</c> unless <see cref="EveryFrame"/> is set.</summary>
        public override void OnEnter()
        {
            Method?.Invoke();
            if (!EveryFrame)
            {
                base.Finish();
            }
        }

        /// <summary>Re-invokes <see cref="Method"/> each frame when <see cref="EveryFrame"/> is true.</summary>
        public override void OnUpdate()
        {
            if (EveryFrame)
            {
                Method?.Invoke();
            }
        }
    }

    /// <summary>
    /// One-shot <see cref="HutongGames.PlayMaker.FsmStateAction"/> wrapper executing an immutable <see cref="Action"/> on enter.
    /// </summary>
    public class InvokeMethod : HutongGames.PlayMaker.FsmStateAction
    {
        private readonly Action _action;

        /// <summary>Initializes the action with the delegate to run on state entry.</summary>
        public InvokeMethod(Action action)
        {
            _action = action;
        }

        /// <summary>Executes the wrapped delegate and finishes immediately.</summary>
        public override void OnEnter()
        {
            _action?.Invoke();
            base.Finish();
        }
    }

    /// <summary>
    /// PlayMaker <see cref="HutongGames.PlayMaker.FsmStateAction"/> running an <see cref="System.Collections.IEnumerator"/> coroutine on the owning <see cref="PlayMakerFSM"/>.
    /// </summary>
    public class InvokeCoroutine : HutongGames.PlayMaker.FsmStateAction
    {
        private readonly Func<System.Collections.IEnumerator> _coroutine;
        private readonly bool _wait;

        /// <summary>Initializes the action with a coroutine factory and whether to wait for completion before finishing.</summary>
        public InvokeCoroutine(Func<System.Collections.IEnumerator> coroutine, bool wait)
        {
            _coroutine = coroutine;
            _wait = wait;
        }

        /// <summary>Yields the inner coroutine and marks the FSM action finished upon completion.</summary>
        private System.Collections.IEnumerator InvokeRoutine()
        {
            if (_coroutine != null)
            {
                yield return _coroutine();
            }
            base.Finish();
        }

        /// <summary>Starts the coroutine on <c>Fsm.Owner</c>, waiting for completion if <c>_wait</c> is true or finishing immediately otherwise.</summary>
        public override void OnEnter()
        {
            if (_coroutine == null || base.Fsm?.Owner == null)
            {
                base.Finish();
                return;
            }
            if (_wait)
            {
                base.Fsm.Owner.StartCoroutine(InvokeRoutine());
                return;
            }
            base.Fsm.Owner.StartCoroutine(_coroutine());
            base.Finish();
        }
    }

    /// <summary>
    /// PlayMaker <see cref="HutongGames.PlayMaker.FsmStateAction"/> writing <see cref="Text"/> via <see cref="Silksong.FsmUtil.InternalLogger"/> on state enter.
    /// </summary>
    public class SimpleLogAction : HutongGames.PlayMaker.FsmStateAction
    {
        /// <summary>Message text logged when entering the state.</summary>
        public HutongGames.PlayMaker.FsmString Text;

        /// <summary>Resets <see cref="Text"/> to an empty string.</summary>
        public override void Reset()
        {
            Text = string.Empty;
            base.Reset();
        }

        /// <summary>Logs <see cref="Text"/> (if non-null) and finishes immediately.</summary>
        public override void OnEnter()
        {
            if (Text?.Value != null)
            {
                Log("FSM Log: \"" + Text.Value + "\"");
            }
            base.Finish();
        }

        /// <summary>Forwards formatted log output to <see cref="Silksong.FsmUtil.InternalLogger"/>.</summary>
        private new static void Log(string msg)
        {
            Silksong.FsmUtil.InternalLogger.Log("[Core]:[FsmUtil]:[LogAction] - " + msg);
        }
    }

    /// <summary>
    /// Extended <see cref="SimpleLogAction"/> annotating logs with full Transform hierarchy path, FSM name, and state name.
    /// </summary>
    public class LogAction : SimpleLogAction
    {
        /// <summary>Logs <see cref="SimpleLogAction.Text"/> with full GameObject/FSM/State context and finishes.</summary>
        public override void OnEnter()
        {
            if (Text?.Value != null)
            {
                Log(Text.Value ?? "");
            }
            base.Finish();
        }

        /// <summary>Walks parent transforms to format <c>[path]:[fsm]:[state] - msg</c> safely.</summary>
        private new void Log(string msg)
        {
            try
            {
                string path = base.Fsm?.GameObjectName ?? "";
                var tr = base.Fsm?.GameObject != null ? base.Fsm.GameObject.transform.parent : null;
                while (tr != null)
                {
                    path = tr.gameObject.name + "/" + path;
                    tr = tr.parent;
                }
                Silksong.FsmUtil.InternalLogger.Log(string.Concat("[", path, "]:[", base.Fsm?.Name ?? "", "]:[", base.State?.Name ?? "", "] - ", msg));
            }
            catch (System.Exception __apiEx_24) { SilksongMobileAPI.SilksongMobileAPIPlugin.LogApiCatch("BepInExShims", "L3929", __apiEx_24); }
        }
    }
}

namespace Silksong.FsmUtil
{
    using HutongGames.PlayMaker;
    using Silksong.FsmUtil.Actions;
    using UnityEngine;

    /// <summary>
    /// Internal logging dispatcher for <c>Silksong.FsmUtil</c> routing messages to an optional <see cref="BepInEx.Logging.ManualLogSource"/>.
    /// </summary>
    public static class InternalLogger
    {
        internal static BepInEx.Logging.ManualLogSource Logger;

        internal static void LogFine(string msg) => Logger?.LogDebug(msg);
        internal static void LogDebug(string msg) => Logger?.LogInfo(msg);
        internal static void Log(string msg) => Logger?.LogMessage(msg);
        internal static void LogWarn(string msg) => Logger?.LogWarning(msg);
        internal static void LogError(string msg) => Logger?.LogError(msg);
        internal static void LogFatal(string msg) => Logger?.LogFatal(msg);
    }

    /// <summary>Plugin identity shim representing <c>Silksong.FsmUtil.Plugin</c>.</summary>
    public class Plugin
    {
        public const string Id = "org.silksong-modding.fsmutil";
        public static string Name => "Silksong.FsmUtil";
        public static string Version => "0.3.17";
    }

    /// <summary>Alternate plugin metadata shim representing <c>Silksong.FsmUtil.FsmUtilPlugin</c>.</summary>
    public class FsmUtilPlugin
    {
        public const string Id = "org.silksong-modding.fsmutil";
        public const string Name = "Silksong.FsmUtil";
        public const string Version = "0.3.17";
        internal static BepInEx.Logging.ManualLogSource Log;
    }

    /// <summary>
    /// Shims <c>Silksong.FsmUtil.FsmUtil</c> for inspecting, cloning, mutating, and instrumenting PlayMaker FSMs,
    /// routing state locking and action array updates through <see cref="SilksongMobileAPI.PlayMakerHybridCLRBridge"/> for IL2CPP/HybridCLR safety.
    /// </summary>
    public static class FsmUtil
    {
        /// <summary>Indicates whether the PlayMaker state-lock bridge patch is active.</summary>
        public static bool _patchInstalled = true;

        /// <summary>Installs the PlayMaker HybridCLR state-lock bridge via <see cref="SilksongMobileAPI.PlayMakerHybridCLRBridge.Install"/>.</summary>
        public static void InstallStateLockPatch()
        {
            _patchInstalled = true;
            SilksongMobileAPI.PlayMakerHybridCLRBridge.Install();
        }

        /// <summary>Queries whether <paramref name="state"/> should block PlayMaker's native <c>LoadActions</c> reload.</summary>
        public static bool ShouldBlockLoadActions(FsmState state)
        {
            return state != null && !SilksongMobileAPI.PlayMakerHybridCLRBridge.FsmState_LoadActions_Prefix(state);
        }

        /// <summary>Ensures a <see cref="PlayMakerFSM"/> is preprocessed and loaded via <see cref="SilksongMobileAPI.PlayMakerHybridCLRBridge"/>.</summary>
        public static void EnsureFsmLoaded(PlayMakerFSM fsm)
        {
            if (fsm == null) return;
            SilksongMobileAPI.PlayMakerHybridCLRBridge.EnsurePlayMakerFsmPreprocessedAndLoaded(fsm);
        }

        /// <summary>Ensures an <see cref="Fsm"/> is preprocessed once via <see cref="SilksongMobileAPI.PlayMakerHybridCLRBridge"/>.</summary>
        public static void EnsureFsmLoaded(Fsm fsm)
        {
            if (fsm == null) return;
            SilksongMobileAPI.PlayMakerHybridCLRBridge.EnsureFsmPreprocessedOnce(fsm);
        }

        /// <summary>Loads and locks a single <see cref="FsmState"/> so subsequent action edits persist.</summary>
        public static void EnsureStateLoaded(FsmState state)
        {
            if (state == null) return;
            SilksongMobileAPI.PlayMakerHybridCLRBridge.EnsureSingleStateLoadedAndLocked(state);
        }

        /// <summary>Marks <paramref name="state"/> locked against automatic PlayMaker action overwrites.</summary>
        public static void LockState(FsmState state)
        {
            if (state == null) return;
            SilksongMobileAPI.PlayMakerHybridCLRBridge.LockStateSafe(state);
        }

        /// <summary>Safely clones <paramref name="src"/> for <paramref name="targetState"/> via <see cref="SilksongMobileAPI.PlayMakerHybridCLRBridge.CloneActionInstanceSafe"/>.</summary>
        public static FsmStateAction CloneActionInstance(FsmStateAction src, FsmState targetState = null)
        {
            return SilksongMobileAPI.PlayMakerHybridCLRBridge.CloneActionInstanceSafe(src, targetState);
        }

        /// <summary>Finds the <see cref="PlayMakerFSM"/> component on <paramref name="go"/> matching <paramref name="fsmName"/>.</summary>
        public static PlayMakerFSM GetFsm(GameObject go, string fsmName)
        {
            if (go == null) return null;
            var fsms = go.GetComponents<PlayMakerFSM>();
            if (fsms == null) return null;
            for (int i = 0; i < fsms.Length; i++)
            {
                if (fsms[i] != null && fsms[i].FsmName == fsmName)
                    return fsms[i];
            }
            return null;
        }

        /// <summary>Finds the <see cref="PlayMakerFSM"/> named <paramref name="fsmName"/> on <paramref name="component"/>'s GameObject.</summary>
        public static PlayMakerFSM GetFsm(Component component, string fsmName)
        {
            return component != null ? GetFsm(component.gameObject, fsmName) : null;
        }

        /// <summary>Locates <paramref name="fsmName"/> on <paramref name="go"/> and ensures it is preprocessed/loaded.</summary>
        public static PlayMakerFSM GetFsmPreprocessed(GameObject go, string fsmName)
        {
            var pfsm = GetFsm(go, fsmName);
            if (pfsm != null)
            {
                EnsureFsmLoaded(pfsm);
            }
            return pfsm;
        }

        /// <summary>Locates <paramref name="fsmName"/> on <paramref name="component"/>'s GameObject and ensures it is preprocessed/loaded.</summary>
        public static PlayMakerFSM GetFsmPreprocessed(Component component, string fsmName)
        {
            return component != null ? GetFsmPreprocessed(component.gameObject, fsmName) : null;
        }

        /// <summary>Returns the first item in <paramref name="origArray"/> matching <paramref name="isItemCheck"/>, or default.</summary>
        public static T GetItemFromArray<T>(T[] origArray, Func<T, bool> isItemCheck)
        {
            if (origArray == null || isItemCheck == null) return default;
            for (int i = 0; i < origArray.Length; i++)
            {
                if (isItemCheck(origArray[i]))
                    return origArray[i];
            }
            return default;
        }

        /// <summary>Returns all items in <paramref name="origArray"/> matching <paramref name="isItemCheck"/>, reusing <paramref name="origArray"/> when all match.</summary>
        public static T[] GetItemsFromArray<T>(T[] origArray, Func<T, bool> isItemCheck)
        {
            if (origArray == null || isItemCheck == null) return Array.Empty<T>();
            int count = 0;
            for (int i = 0; i < origArray.Length; i++)
            {
                if (isItemCheck(origArray[i])) count++;
            }
            if (count == origArray.Length) return origArray;
            if (count == 0) return Array.Empty<T>();
            var res = new T[count];
            int idx = 0;
            for (int i = 0; i < origArray.Length; i++)
            {
                if (isItemCheck(origArray[i]))
                    res[idx++] = origArray[i];
            }
            return res;
        }

        /// <summary>Ensures <paramref name="fsm"/> is loaded and retrieves state <paramref name="stateName"/> (or null).</summary>
        public static FsmState GetState(PlayMakerFSM fsm, string stateName)
        {
            if (fsm == null) return null;
            EnsureFsmLoaded(fsm);
            return GetState(fsm.Fsm, stateName);
        }

        /// <summary>
        /// Looks up <paramref name="stateName"/> via <see cref="SilksongMobileAPI.PlayMakerHybridCLRBridge.GetFsmStateSafe"/>
        /// with linear <c>fsm.States</c> fallback, locking the state once found.
        /// </summary>
        public static FsmState GetState(Fsm fsm, string stateName)
        {
            if (fsm == null || string.IsNullOrEmpty(stateName)) return null;
            var st = SilksongMobileAPI.PlayMakerHybridCLRBridge.GetFsmStateSafe(fsm, stateName);
            if (st != null)
            {
                EnsureStateLoaded(st);
                return st;
            }
            var states = fsm.States;
            if (states == null) return null;
            for (int i = 0; i < states.Length; i++)
            {
                if (states[i] != null && states[i].Name == stateName)
                {
                    EnsureStateLoaded(states[i]);
                    return states[i];
                }
            }
            return null;
        }

        /// <summary>Alias for <see cref="GetState(PlayMakerFSM, string)"/>.</summary>
        public static FsmState FindState(PlayMakerFSM fsm, string stateName) => GetState(fsm, stateName);
        /// <summary>Alias for <see cref="GetState(Fsm, string)"/>.</summary>
        public static FsmState FindState(Fsm fsm, string stateName) => GetState(fsm, stateName);

        /// <summary>Attempts to retrieve <paramref name="stateName"/> from <paramref name="fsm"/>, returning whether it existed.</summary>
        public static bool TryGetState(PlayMakerFSM fsm, string stateName, out FsmState state)
        {
            state = GetState(fsm, stateName);
            return state != null;
        }

        /// <summary>Attempts to retrieve <paramref name="stateName"/> from <paramref name="fsm"/>, returning whether it existed.</summary>
        public static bool TryGetState(Fsm fsm, string stateName, out FsmState state)
        {
            state = GetState(fsm, stateName);
            return state != null;
        }

        // Tracks missing FSM::State pairs already logged to avoid spamming ModLog.
        private static readonly System.Collections.Generic.HashSet<string> _loggedDummyStateKeys = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// Creates, locks, and attaches an empty dummy <see cref="FsmState"/> so <c>MustGetState</c> callers
        /// do not throw NullReferenceException when targeting a missing/changed state on mobile.
        /// </summary>
        private static FsmState CreateSafeDummyFsmState(Fsm fsm, string stateName)
        {
            var safeFsm = fsm ?? new Fsm();
            var dummy = new FsmState(safeFsm);
            dummy.Name = stateName ?? string.Empty;
            dummy.Actions = Array.Empty<FsmStateAction>();
            dummy.Transitions = Array.Empty<FsmTransition>();
            try { SilksongMobileAPI.PlayMakerHybridCLRBridge.LockStateSafe(dummy); } catch (System.Exception __apiEx_25) { SilksongMobileAPI.SilksongMobileAPIPlugin.LogApiCatch("BepInExShims", "L4128", __apiEx_25); }
            if (fsm != null && !string.IsNullOrEmpty(stateName))
            {
                try
                {
                    var orig = fsm.States ?? Array.Empty<FsmState>();
                    fsm.States = AddItemToArray(orig, dummy);
                }
                catch (System.Exception __apiEx_26) { SilksongMobileAPI.SilksongMobileAPIPlugin.LogApiCatch("BepInExShims", "L4136", __apiEx_26); }
            }
            return dummy;
        }

        /// <summary>Returns <paramref name="stateName"/> on <paramref name="fsm"/>, or logs once and returns a safe dummy state if missing.</summary>
        public static FsmState MustGetState(PlayMakerFSM fsm, string stateName)
        {
            var st = GetState(fsm, stateName);
            if (st == null)
            {
                string fsmLabel = fsm != null ? fsm.FsmName : "null";
                string logKey = fsmLabel + "::" + (stateName ?? "");
                bool shouldLog = false;
                lock (_loggedDummyStateKeys) { shouldLog = _loggedDummyStateKeys.Add(logKey); }
                if (shouldLog)
                {
                    SilksongMobileAPI.SilksongMobileAPIPlugin.LogDiagnosticInfo("[FsmUtil] MustGetState fallback: State '" + stateName + "' not found in PlayMakerFSM '" + fsmLabel + "'. Returning safe dummy FsmState.");
                }
                return CreateSafeDummyFsmState(fsm != null ? fsm.Fsm : null, stateName);
            }
            return st;
        }

        /// <summary>Returns <paramref name="stateName"/> on <paramref name="fsm"/>, or logs once and returns a safe dummy state if missing.</summary>
        public static FsmState MustGetState(Fsm fsm, string stateName)
        {
            var st = GetState(fsm, stateName);
            if (st == null)
            {
                string fsmLabel = fsm != null ? fsm.Name : "null";
                string logKey = fsmLabel + "::" + (stateName ?? "");
                bool shouldLog = false;
                lock (_loggedDummyStateKeys) { shouldLog = _loggedDummyStateKeys.Add(logKey); }
                if (shouldLog)
                {
                    SilksongMobileAPI.SilksongMobileAPIPlugin.LogDiagnosticInfo("[FsmUtil] MustGetState fallback: State '" + stateName + "' not found in Fsm '" + fsmLabel + "'. Returning safe dummy FsmState.");
                }
                return CreateSafeDummyFsmState(fsm, stateName);
            }
            return st;
        }

        /// <summary>Gets transition <paramref name="eventName"/> on <paramref name="stateName"/> (creating dummy state if missing).</summary>
        public static FsmTransition GetTransition(PlayMakerFSM fsm, string stateName, string eventName) => GetTransition(MustGetState(fsm, stateName), eventName);
        /// <summary>Gets transition <paramref name="eventName"/> on <paramref name="stateName"/> (creating dummy state if missing).</summary>
        public static FsmTransition GetTransition(Fsm fsm, string stateName, string eventName) => GetTransition(MustGetState(fsm, stateName), eventName);

        /// <summary>Linearly searches <paramref name="state"/>'s transitions for <paramref name="eventName"/>.</summary>
        public static FsmTransition GetTransition(FsmState state, string eventName)
        {
            if (state == null || state.Transitions == null) return null;
            var trs = state.Transitions;
            for (int i = 0; i < trs.Length; i++)
            {
                if (trs[i] != null && trs[i].EventName == eventName)
                    return trs[i];
            }
            return null;
        }

        /// <summary>Finds transition <paramref name="eventName"/> on <paramref name="stateName"/> without creating a dummy state if absent.</summary>
        public static FsmTransition FindTransition(PlayMakerFSM fsm, string stateName, string eventName)
        {
            var st = GetState(fsm, stateName);
            return st != null ? GetTransition(st, eventName) : null;
        }

        /// <summary>Finds transition <paramref name="eventName"/> on <paramref name="stateName"/> without creating a dummy state if absent.</summary>
        public static FsmTransition FindTransition(Fsm fsm, string stateName, string eventName)
        {
            var st = GetState(fsm, stateName);
            return st != null ? GetTransition(st, eventName) : null;
        }

        /// <summary>Alias for <see cref="GetTransition(FsmState, string)"/>.</summary>
        public static FsmTransition FindTransition(FsmState state, string eventName) => GetTransition(state, eventName);

        /// <summary>Gets global transition <paramref name="globalEventName"/> from <paramref name="fsm"/>.</summary>
        public static FsmTransition GetGlobalTransition(PlayMakerFSM fsm, string globalEventName) => fsm != null ? GetGlobalTransition(fsm.Fsm, globalEventName) : null;

        /// <summary>Linearly searches <c>fsm.GlobalTransitions</c> for <paramref name="globalEventName"/>.</summary>
        public static FsmTransition GetGlobalTransition(Fsm fsm, string globalEventName)
        {
            if (fsm == null || fsm.GlobalTransitions == null) return null;
            var trs = fsm.GlobalTransitions;
            for (int i = 0; i < trs.Length; i++)
            {
                if (trs[i] != null && trs[i].EventName == globalEventName)
                    return trs[i];
            }
            return null;
        }

        /// <summary>Gets typed action at <paramref name="index"/> in <paramref name="stateName"/>.</summary>
        public static T GetAction<T>(PlayMakerFSM fsm, string stateName, int index) where T : FsmStateAction => GetAction<T>(MustGetState(fsm, stateName), index);
        /// <summary>Gets typed action at <paramref name="index"/> in <paramref name="stateName"/>.</summary>
        public static T GetAction<T>(Fsm fsm, string stateName, int index) where T : FsmStateAction => GetAction<T>(MustGetState(fsm, stateName), index);

        /// <summary>Safely retrieves action <paramref name="index"/> from <paramref name="state"/> cast to <typeparamref name="T"/>.</summary>
        public static T GetAction<T>(FsmState state, int index) where T : FsmStateAction
        {
            var acts = SilksongMobileAPI.PlayMakerHybridCLRBridge.GetStateActionsSafe(state);
            if (acts == null || index < 0 || index >= acts.Length) return null;
            return acts[index] as T;
        }

        /// <summary>Gets untyped action at <paramref name="index"/> in <paramref name="stateName"/>.</summary>
        public static FsmStateAction GetAction(PlayMakerFSM fsm, string stateName, int index) => GetStateAction(fsm, stateName, index);
        /// <summary>Gets untyped action at <paramref name="index"/> in <paramref name="stateName"/>.</summary>
        public static FsmStateAction GetAction(Fsm fsm, string stateName, int index) => GetStateAction(fsm, stateName, index);
        /// <summary>Gets untyped action at <paramref name="index"/> in <paramref name="state"/>.</summary>
        public static FsmStateAction GetAction(FsmState state, int index) => GetStateAction(state, index);

        /// <summary>Gets untyped action at <paramref name="index"/> in <paramref name="stateName"/>.</summary>
        public static FsmStateAction GetStateAction(PlayMakerFSM fsm, string stateName, int index) => GetStateAction(MustGetState(fsm, stateName), index);
        /// <summary>Gets untyped action at <paramref name="index"/> in <paramref name="stateName"/>.</summary>
        public static FsmStateAction GetStateAction(Fsm fsm, string stateName, int index) => GetStateAction(MustGetState(fsm, stateName), index);

        /// <summary>Safely retrieves action <paramref name="index"/> from <paramref name="state"/> via <see cref="SilksongMobileAPI.PlayMakerHybridCLRBridge.GetStateActionsSafe"/>.</summary>
        public static FsmStateAction GetStateAction(FsmState state, int index)
        {
            var acts = SilksongMobileAPI.PlayMakerHybridCLRBridge.GetStateActionsSafe(state);
            if (acts == null || index < 0 || index >= acts.Length) return null;
            return acts[index];
        }

        /// <summary>Collects all actions of type <typeparamref name="T"/> in <paramref name="stateName"/>.</summary>
        public static T[] GetActionsOfType<T>(PlayMakerFSM fsm, string stateName) where T : FsmStateAction => GetActionsOfType<T>(MustGetState(fsm, stateName));
        /// <summary>Collects all actions of type <typeparamref name="T"/> in <paramref name="stateName"/>.</summary>
        public static T[] GetActionsOfType<T>(Fsm fsm, string stateName) where T : FsmStateAction => GetActionsOfType<T>(MustGetState(fsm, stateName));

        /// <summary>Filters <paramref name="state"/>'s actions for instances assignable to <typeparamref name="T"/>.</summary>
        public static T[] GetActionsOfType<T>(FsmState state) where T : FsmStateAction
        {
            var acts = SilksongMobileAPI.PlayMakerHybridCLRBridge.GetStateActionsSafe(state);
            if (acts == null || acts.Length == 0) return Array.Empty<T>();
            var list = new System.Collections.Generic.List<T>();
            for (int i = 0; i < acts.Length; i++)
            {
                if (acts[i] is T typed)
                    list.Add(typed);
            }
            return list.Count == 0 ? Array.Empty<T>() : list.ToArray();
        }

        /// <summary>Gets the first action of type <typeparamref name="T"/> in <paramref name="stateName"/>, or null.</summary>
        public static T GetFirstActionOfType<T>(PlayMakerFSM fsm, string stateName) where T : FsmStateAction => GetFirstActionOfType<T>(MustGetState(fsm, stateName));
        /// <summary>Gets the first action of type <typeparamref name="T"/> in <paramref name="stateName"/>, or null.</summary>
        public static T GetFirstActionOfType<T>(Fsm fsm, string stateName) where T : FsmStateAction => GetFirstActionOfType<T>(MustGetState(fsm, stateName));

        /// <summary>Gets the first action of type <typeparamref name="T"/> in <paramref name="state"/>, or null.</summary>
        public static T GetFirstActionOfType<T>(FsmState state) where T : FsmStateAction
        {
            int idx = IndexFirstActionOfType<T>(state);
            return idx == -1 ? null : GetAction<T>(state, idx);
        }

        /// <summary>Gets the last action of type <typeparamref name="T"/> in <paramref name="stateName"/>, or null.</summary>
        public static T GetLastActionOfType<T>(PlayMakerFSM fsm, string stateName) where T : FsmStateAction => GetLastActionOfType<T>(MustGetState(fsm, stateName));
        /// <summary>Gets the last action of type <typeparamref name="T"/> in <paramref name="stateName"/>, or null.</summary>
        public static T GetLastActionOfType<T>(Fsm fsm, string stateName) where T : FsmStateAction => GetLastActionOfType<T>(MustGetState(fsm, stateName));

        /// <summary>Gets the last action of type <typeparamref name="T"/> in <paramref name="state"/>, or null.</summary>
        public static T GetLastActionOfType<T>(FsmState state) where T : FsmStateAction
        {
            int idx = IndexLastActionOfType<T>(state);
            return idx == -1 ? null : GetAction<T>(state, idx);
        }

        /// <summary>Returns the lowest index of an action in <paramref name="state"/> matching <paramref name="predicate"/>, or -1.</summary>
        public static int IndexFirstActionMatching(FsmState state, Func<FsmStateAction, bool> predicate)
        {
            if (state == null || predicate == null) return -1;
            var acts = SilksongMobileAPI.PlayMakerHybridCLRBridge.GetStateActionsSafe(state);
            for (int i = 0; i < acts.Length; i++)
            {
                if (predicate(acts[i])) return i;
            }
            return -1;
        }

        /// <summary>Returns the highest index of an action in <paramref name="state"/> matching <paramref name="predicate"/>, or -1.</summary>
        public static int IndexLastActionMatching(FsmState state, Func<FsmStateAction, bool> predicate)
        {
            if (state == null || predicate == null) return -1;
            var acts = SilksongMobileAPI.PlayMakerHybridCLRBridge.GetStateActionsSafe(state);
            for (int i = acts.Length - 1; i >= 0; i--)
            {
                if (predicate(acts[i])) return i;
            }
            return -1;
        }

        /// <summary>Returns the first index of an action assignable to <typeparamref name="T"/> in <paramref name="state"/>, or -1.</summary>
        public static int IndexFirstActionOfType<T>(FsmState state) where T : FsmStateAction => IndexFirstActionMatching(state, a => a is T);
        /// <summary>Returns the last index of an action assignable to <typeparamref name="T"/> in <paramref name="state"/>, or -1.</summary>
        public static int IndexLastActionOfType<T>(FsmState state) where T : FsmStateAction => IndexLastActionMatching(state, a => a is T);

        /// <summary>Returns a copy of <paramref name="origArray"/> with <paramref name="value"/> appended.</summary>
        public static T[] AddItemToArray<T>(T[] origArray, T value)
        {
            if (origArray == null) return new T[] { value };
            var res = new T[origArray.Length + 1];
            origArray.CopyTo(res, 0);
            res[origArray.Length] = value;
            return res;
        }

        /// <summary>Creates and adds a new empty state named <paramref name="stateName"/> to <paramref name="fsm"/>.</summary>
        public static FsmState AddState(PlayMakerFSM fsm, string stateName) => AddState(fsm.Fsm, new FsmState(fsm.Fsm) { Name = stateName });
        /// <summary>Creates and adds a new empty state named <paramref name="stateName"/> to <paramref name="fsm"/>.</summary>
        public static FsmState AddState(Fsm fsm, string stateName) => AddState(fsm, new FsmState(fsm) { Name = stateName });
        /// <summary>Adds an existing <see cref="FsmState"/> to <paramref name="fsm"/>.</summary>
        public static FsmState AddState(PlayMakerFSM fsm, FsmState state) => AddState(fsm.Fsm, state);

        /// <summary>Appends <paramref name="state"/> to <c>fsm.States</c> and locks it via <see cref="EnsureStateLoaded"/>.</summary>
        public static FsmState AddState(Fsm fsm, FsmState state)
        {
            if (fsm == null || state == null) return state;
            EnsureFsmLoaded(fsm);
            var orig = fsm.States ?? Array.Empty<FsmState>();
            var next = AddItemToArray(orig, state);
            fsm.States = next;
            EnsureStateLoaded(state);
            return state;
        }

        /// <summary>Duplicates <paramref name="fromState"/> as <paramref name="toState"/> inside <paramref name="fsm"/>.</summary>
        public static FsmState CopyState(PlayMakerFSM fsm, string fromState, string toState) => CopyState(fsm.Fsm, fromState, toState);

        /// <summary>
        /// Clones <paramref name="fromState"/> via <see cref="SilksongMobileAPI.PlayMakerHybridCLRBridge.CloneFsmStateSafe"/>,
        /// renames it to <paramref name="toState"/>, re-links transition <c>ToFsmState</c> pointers, and appends it.
        /// </summary>
        public static FsmState CopyState(Fsm fsm, string fromState, string toState)
        {
            EnsureFsmLoaded(fsm);
            var src = GetState(fsm, fromState);
            var copy = SilksongMobileAPI.PlayMakerHybridCLRBridge.CloneFsmStateSafe(src) ?? new FsmState(src);
            copy.Name = toState;
            var trs = copy.Transitions;
            if (trs != null)
            {
                for (int i = 0; i < trs.Length; i++)
                {
                    if (trs[i] != null)
                        trs[i].ToFsmState = GetState(fsm, trs[i].ToState);
                }
            }
            AddState(fsm, copy);
            return copy;
        }

        /// <summary>Adds a transition named <paramref name="eventName"/> from <paramref name="stateName"/> to <paramref name="toState"/>.</summary>
        public static FsmEvent AddTransition(PlayMakerFSM fsm, string stateName, string eventName, string toState) => AddTransition(MustGetState(fsm, stateName), eventName, toState);
        /// <summary>Adds a transition named <paramref name="eventName"/> from <paramref name="stateName"/> to <paramref name="toState"/>.</summary>
        public static FsmEvent AddTransition(Fsm fsm, string stateName, string eventName, string toState) => AddTransition(MustGetState(fsm, stateName), eventName, toState);

        /// <summary>Resolves <see cref="FsmEvent.GetFsmEvent"/> and appends an <see cref="FsmTransition"/> targeting <paramref name="toState"/> to <paramref name="state"/>.</summary>
        public static FsmEvent AddTransition(FsmState state, string eventName, string toState)
        {
            var ev = FsmEvent.GetFsmEvent(eventName);
            if (state == null) return ev;
            if (state.Fsm != null) EnsureFsmLoaded(state.Fsm);
            var tr = new FsmTransition
            {
                ToState = toState,
                ToFsmState = state.Fsm != null ? GetState(state.Fsm, toState) : null,
                FsmEvent = ev
            };
            state.Transitions = AddItemToArray(state.Transitions ?? Array.Empty<FsmTransition>(), tr);
            return ev;
        }

        /// <summary>Adds a transition triggered by <paramref name="fsmEvent"/> from <paramref name="stateName"/> to <paramref name="toState"/>.</summary>
        public static void AddTransition(PlayMakerFSM fsm, string stateName, FsmEvent fsmEvent, string toState) => AddTransition(MustGetState(fsm, stateName), fsmEvent, toState);
        /// <summary>Adds a transition triggered by <paramref name="fsmEvent"/> from <paramref name="stateName"/> to <paramref name="toState"/>.</summary>
        public static void AddTransition(Fsm fsm, string stateName, FsmEvent fsmEvent, string toState) => AddTransition(MustGetState(fsm, stateName), fsmEvent, toState);

        /// <summary>Appends an <see cref="FsmTransition"/> for <paramref name="fsmEvent"/> targeting <paramref name="toState"/> onto <paramref name="state"/>.</summary>
        public static void AddTransition(FsmState state, FsmEvent fsmEvent, string toState)
        {
            if (state == null || fsmEvent == null) return;
            if (state.Fsm != null) EnsureFsmLoaded(state.Fsm);
            var tr = new FsmTransition
            {
                ToState = toState,
                ToFsmState = state.Fsm != null ? GetState(state.Fsm, toState) : null,
                FsmEvent = fsmEvent
            };
            state.Transitions = AddItemToArray(state.Transitions ?? Array.Empty<FsmTransition>(), tr);
        }

        /// <summary>Adds a global transition <paramref name="globalEventName"/> targeting <paramref name="toState"/> on <paramref name="fsm"/>.</summary>
        public static FsmEvent AddGlobalTransition(PlayMakerFSM fsm, string globalEventName, string toState) => AddGlobalTransition(fsm.Fsm, globalEventName, toState);

        /// <summary>Creates a global <see cref="FsmEvent"/> and appends a matching entry to <c>fsm.GlobalTransitions</c>.</summary>
        public static FsmEvent AddGlobalTransition(Fsm fsm, string globalEventName, string toState)
        {
            EnsureFsmLoaded(fsm);
            var ev = new FsmEvent(globalEventName) { IsGlobal = true };
            var tr = new FsmTransition
            {
                ToState = toState,
                ToFsmState = GetState(fsm, toState),
                FsmEvent = ev
            };
            fsm.GlobalTransitions = AddItemToArray(fsm.GlobalTransitions ?? Array.Empty<FsmTransition>(), tr);
            return ev;
        }

        /// <summary>Appends <paramref name="action"/> to <paramref name="stateName"/>.</summary>
        public static void AddAction(PlayMakerFSM fsm, string stateName, FsmStateAction action) => AddAction(MustGetState(fsm, stateName), action);
        /// <summary>Appends <paramref name="action"/> to <paramref name="stateName"/>.</summary>
        public static void AddAction(Fsm fsm, string stateName, FsmStateAction action) => AddAction(MustGetState(fsm, stateName), action);

        /// <summary>Appends <paramref name="action"/> to <paramref name="state"/> using <see cref="SilksongMobileAPI.PlayMakerHybridCLRBridge"/>.</summary>
        public static void AddAction(FsmState state, FsmStateAction action)
        {
            if (state == null || action == null) return;
            var acts = SilksongMobileAPI.PlayMakerHybridCLRBridge.GetStateActionsSafe(state);
            var next = AddItemToArray(acts, action);
            SilksongMobileAPI.PlayMakerHybridCLRBridge.SetStateActionsSafe(state, next);
        }

        /// <summary>Appends multiple actions to <paramref name="stateName"/>.</summary>
        public static void AddActions(PlayMakerFSM fsm, string stateName, params FsmStateAction[] actions) => AddActions(MustGetState(fsm, stateName), actions);
        /// <summary>Appends multiple actions to <paramref name="stateName"/>.</summary>
        public static void AddActions(Fsm fsm, string stateName, params FsmStateAction[] actions) => AddActions(MustGetState(fsm, stateName), actions);

        /// <summary>Sequentially appends <paramref name="actions"/> to <paramref name="state"/>.</summary>
        public static void AddActions(FsmState state, params FsmStateAction[] actions)
        {
            if (state == null || actions == null || actions.Length == 0) return;
            for (int i = 0; i < actions.Length; i++)
            {
                AddAction(state, actions[i]);
            }
        }

        /// <summary>Appends a <see cref="DelegateAction{FsmStateAction}"/> callback to <paramref name="stateName"/>.</summary>
        public static void AddMethod(PlayMakerFSM fsm, string stateName, Action<FsmStateAction> method) => AddMethod(MustGetState(fsm, stateName), method);
        /// <summary>Appends a <see cref="DelegateAction{FsmStateAction}"/> callback to <paramref name="stateName"/>.</summary>
        public static void AddMethod(Fsm fsm, string stateName, Action<FsmStateAction> method) => AddMethod(MustGetState(fsm, stateName), method);

        /// <summary>Appends a <see cref="DelegateAction{FsmStateAction}"/> callback to <paramref name="state"/>.</summary>
        public static void AddMethod(FsmState state, Action<FsmStateAction> method)
        {
            var act = new DelegateAction<FsmStateAction> { Method = method };
            act.Arg = act;
            AddAction(state, act);
        }

        /// <summary>Appends a one-shot <see cref="LambdaAction"/> to <paramref name="stateName"/>.</summary>
        public static void AddMethod(PlayMakerFSM fsm, string stateName, Action method) => AddMethod(MustGetState(fsm, stateName), method, false);
        /// <summary>Appends a one-shot <see cref="LambdaAction"/> to <paramref name="stateName"/>.</summary>
        public static void AddMethod(Fsm fsm, string stateName, Action method) => AddMethod(MustGetState(fsm, stateName), method, false);
        /// <summary>Appends a one-shot <see cref="LambdaAction"/> to <paramref name="state"/>.</summary>
        public static void AddMethod(FsmState state, Action method) => AddMethod(state, method, false);

        /// <summary>Appends a <see cref="LambdaAction"/> (optionally every-frame) to <paramref name="stateName"/>.</summary>
        public static void AddMethod(PlayMakerFSM fsm, string stateName, Action method, bool everyFrame) => AddMethod(MustGetState(fsm, stateName), method, everyFrame);
        /// <summary>Appends a <see cref="LambdaAction"/> (optionally every-frame) to <paramref name="stateName"/>.</summary>
        public static void AddMethod(Fsm fsm, string stateName, Action method, bool everyFrame) => AddMethod(MustGetState(fsm, stateName), method, everyFrame);

        /// <summary>Appends a <see cref="LambdaAction"/> (optionally every-frame) to <paramref name="state"/>.</summary>
        public static void AddMethod(FsmState state, Action method, bool everyFrame)
        {
            var act = new LambdaAction { Method = method, EveryFrame = everyFrame };
            AddAction(state, act);
        }

        /// <summary>Appends a manual-finish <see cref="DelegateAction{Action}"/> to <paramref name="stateName"/>.</summary>
        public static void AddLambdaMethod(PlayMakerFSM fsm, string stateName, Action<Action> method) => AddLambdaMethod(MustGetState(fsm, stateName), method);
        /// <summary>Appends a manual-finish <see cref="DelegateAction{Action}"/> to <paramref name="stateName"/>.</summary>
        public static void AddLambdaMethod(Fsm fsm, string stateName, Action<Action> method) => AddLambdaMethod(MustGetState(fsm, stateName), method);

        /// <summary>Appends a manual-finish <see cref="DelegateAction{Action}"/> passing <c>act.Finish</c> to <paramref name="state"/>.</summary>
        public static void AddLambdaMethod(FsmState state, Action<Action> method)
        {
            var act = new DelegateAction<Action> { Method = method };
            act.Arg = act.Finish;
            AddAction(state, act);
        }

        /// <summary>Appends a <see cref="DelegateAction{FsmStateAction}"/> callback to <paramref name="stateName"/>.</summary>
        public static void AddLambdaMethod(PlayMakerFSM fsm, string stateName, Action<FsmStateAction> method) => AddMethod(MustGetState(fsm, stateName), method);
        /// <summary>Appends a <see cref="DelegateAction{FsmStateAction}"/> callback to <paramref name="stateName"/>.</summary>
        public static void AddLambdaMethod(Fsm fsm, string stateName, Action<FsmStateAction> method) => AddMethod(MustGetState(fsm, stateName), method);
        /// <summary>Appends a <see cref="DelegateAction{FsmStateAction}"/> callback to <paramref name="state"/>.</summary>
        public static void AddLambdaMethod(FsmState state, Action<FsmStateAction> method) => AddMethod(state, method);

        /// <summary>Appends an <see cref="InvokeCoroutine"/> action to <paramref name="stateName"/>.</summary>
        public static void AddCoroutine(PlayMakerFSM fsm, string stateName, Func<System.Collections.IEnumerator> coroutine, bool wait = true) => AddCoroutine(MustGetState(fsm, stateName), coroutine, wait);
        /// <summary>Appends an <see cref="InvokeCoroutine"/> action to <paramref name="stateName"/>.</summary>
        public static void AddCoroutine(Fsm fsm, string stateName, Func<System.Collections.IEnumerator> coroutine, bool wait = true) => AddCoroutine(MustGetState(fsm, stateName), coroutine, wait);

        /// <summary>Appends an <see cref="InvokeCoroutine"/> action to <paramref name="state"/>.</summary>
        public static void AddCoroutine(FsmState state, Func<System.Collections.IEnumerator> coroutine, bool wait = true)
        {
            AddAction(state, new InvokeCoroutine(coroutine, wait));
        }

        /// <summary>Returns a new array with <paramref name="value"/> inserted at clamped <paramref name="index"/>.</summary>
        public static T[] InsertItemIntoArray<T>(T[] origArray, T value, int index)
        {
            if (origArray == null) origArray = Array.Empty<T>();
            int len = origArray.Length;
            // Clamp out-of-range insertion positions safely to [0, len].
            if (index < 0) index = 0;
            if (index > len) index = len;
            var res = new T[len + 1];
            for (int i = 0; i < index; i++) res[i] = origArray[i];
            res[index] = value;
            for (int i = index; i < len; i++) res[i + 1] = origArray[i];
            return res;
        }

        /// <summary>Inserts <paramref name="action"/> at <paramref name="index"/> in <paramref name="stateName"/>.</summary>
        public static void InsertAction(PlayMakerFSM fsm, string stateName, FsmStateAction action, int index) => InsertAction(MustGetState(fsm, stateName), index, action);
        /// <summary>Inserts <paramref name="action"/> at <paramref name="index"/> in <paramref name="stateName"/>.</summary>
        public static void InsertAction(PlayMakerFSM fsm, string stateName, int index, FsmStateAction action) => InsertAction(MustGetState(fsm, stateName), index, action);
        /// <summary>Inserts <paramref name="action"/> at <paramref name="index"/> in <paramref name="stateName"/>.</summary>
        public static void InsertAction(Fsm fsm, string stateName, FsmStateAction action, int index) => InsertAction(MustGetState(fsm, stateName), index, action);
        /// <summary>Inserts <paramref name="action"/> at <paramref name="index"/> in <paramref name="stateName"/>.</summary>
        public static void InsertAction(Fsm fsm, string stateName, int index, FsmStateAction action) => InsertAction(MustGetState(fsm, stateName), index, action);
        /// <summary>Inserts <paramref name="action"/> at <paramref name="index"/> in <paramref name="state"/>.</summary>
        public static void InsertAction(FsmState state, FsmStateAction action, int index) => InsertAction(state, index, action);

        /// <summary>Inserts <paramref name="action"/> at <paramref name="index"/> in <paramref name="state"/> via <see cref="SilksongMobileAPI.PlayMakerHybridCLRBridge"/>.</summary>
        public static void InsertAction(FsmState state, int index, FsmStateAction action)
        {
            if (state == null || action == null) return;
            var acts = SilksongMobileAPI.PlayMakerHybridCLRBridge.GetStateActionsSafe(state);
            var next = InsertItemIntoArray(acts, action, index);
            SilksongMobileAPI.PlayMakerHybridCLRBridge.SetStateActionsSafe(state, next);
        }

        /// <summary>Inserts multiple <paramref name="actions"/> starting at <paramref name="index"/> in <paramref name="stateName"/>.</summary>
        public static void InsertActions(PlayMakerFSM fsm, string stateName, int index, params FsmStateAction[] actions) => InsertActions(MustGetState(fsm, stateName), index, actions);
        /// <summary>Inserts multiple <paramref name="actions"/> starting at <paramref name="index"/> in <paramref name="stateName"/>.</summary>
        public static void InsertActions(Fsm fsm, string stateName, int index, params FsmStateAction[] actions) => InsertActions(MustGetState(fsm, stateName), index, actions);

        /// <summary>Inserts multiple <paramref name="actions"/> sequentially starting at <paramref name="index"/> in <paramref name="state"/>.</summary>
        public static void InsertActions(FsmState state, int index, params FsmStateAction[] actions)
        {
            if (state == null || actions == null) return;
            for (int i = 0; i < actions.Length; i++)
            {
                InsertAction(state, actions[i], index);
                index++;
            }
        }

        /// <summary>Inserts a <see cref="DelegateAction{FsmStateAction}"/> callback at <paramref name="index"/> in <paramref name="stateName"/>.</summary>
        public static void InsertMethod(PlayMakerFSM fsm, string stateName, Action<FsmStateAction> method, int index) => InsertMethod(MustGetState(fsm, stateName), index, method);
        /// <summary>Inserts a <see cref="DelegateAction{FsmStateAction}"/> callback at <paramref name="index"/> in <paramref name="stateName"/>.</summary>
        public static void InsertMethod(PlayMakerFSM fsm, string stateName, int index, Action<FsmStateAction> method) => InsertMethod(MustGetState(fsm, stateName), index, method);
        /// <summary>Inserts a <see cref="DelegateAction{FsmStateAction}"/> callback at <paramref name="index"/> in <paramref name="stateName"/>.</summary>
        public static void InsertMethod(Fsm fsm, string stateName, Action<FsmStateAction> method, int index) => InsertMethod(MustGetState(fsm, stateName), index, method);
        /// <summary>Inserts a <see cref="DelegateAction{FsmStateAction}"/> callback at <paramref name="index"/> in <paramref name="stateName"/>.</summary>
        public static void InsertMethod(Fsm fsm, string stateName, int index, Action<FsmStateAction> method) => InsertMethod(MustGetState(fsm, stateName), index, method);
        /// <summary>Inserts a <see cref="DelegateAction{FsmStateAction}"/> callback at <paramref name="index"/> in <paramref name="state"/>.</summary>
        public static void InsertMethod(FsmState state, Action<FsmStateAction> method, int index) => InsertMethod(state, index, method);

        /// <summary>Wraps <paramref name="method"/> in a <see cref="DelegateAction{FsmStateAction}"/> passing itself as argument and inserts at <paramref name="index"/>.</summary>
        public static void InsertMethod(FsmState state, int index, Action<FsmStateAction> method)
        {
            var act = new DelegateAction<FsmStateAction> { Method = method };
            act.Arg = act;
            InsertAction(state, act, index);
        }

        /// <summary>Inserts a one-shot <see cref="LambdaAction"/> at <paramref name="index"/> in <paramref name="stateName"/>.</summary>
        public static void InsertMethod(PlayMakerFSM fsm, string stateName, Action method, int index) => InsertMethod(MustGetState(fsm, stateName), index, method, false);
        /// <summary>Inserts a one-shot <see cref="LambdaAction"/> at <paramref name="index"/> in <paramref name="stateName"/>.</summary>
        public static void InsertMethod(PlayMakerFSM fsm, string stateName, int index, Action method) => InsertMethod(MustGetState(fsm, stateName), index, method, false);
        /// <summary>Inserts a one-shot <see cref="LambdaAction"/> at <paramref name="index"/> in <paramref name="stateName"/>.</summary>
        public static void InsertMethod(Fsm fsm, string stateName, Action method, int index) => InsertMethod(MustGetState(fsm, stateName), index, method, false);
        /// <summary>Inserts a one-shot <see cref="LambdaAction"/> at <paramref name="index"/> in <paramref name="stateName"/>.</summary>
        public static void InsertMethod(Fsm fsm, string stateName, int index, Action method) => InsertMethod(MustGetState(fsm, stateName), index, method, false);
        /// <summary>Inserts a one-shot <see cref="LambdaAction"/> at <paramref name="index"/> in <paramref name="state"/>.</summary>
        public static void InsertMethod(FsmState state, Action method, int index) => InsertMethod(state, index, method, false);
        /// <summary>Inserts a one-shot <see cref="LambdaAction"/> at <paramref name="index"/> in <paramref name="state"/>.</summary>
        public static void InsertMethod(FsmState state, int index, Action method) => InsertMethod(state, index, method, false);

        /// <summary>Inserts a <see cref="LambdaAction"/> (optionally running every frame) at <paramref name="index"/> in <paramref name="stateName"/>.</summary>
        public static void InsertMethod(PlayMakerFSM fsm, string stateName, Action method, int index, bool everyFrame) => InsertMethod(MustGetState(fsm, stateName), index, method, everyFrame);
        /// <summary>Inserts a <see cref="LambdaAction"/> (optionally running every frame) at <paramref name="index"/> in <paramref name="stateName"/>.</summary>
        public static void InsertMethod(PlayMakerFSM fsm, string stateName, int index, Action method, bool everyFrame) => InsertMethod(MustGetState(fsm, stateName), index, method, everyFrame);
        /// <summary>Inserts a <see cref="LambdaAction"/> (optionally running every frame) at <paramref name="index"/> in <paramref name="stateName"/>.</summary>
        public static void InsertMethod(Fsm fsm, string stateName, Action method, int index, bool everyFrame) => InsertMethod(MustGetState(fsm, stateName), index, method, everyFrame);
        /// <summary>Inserts a <see cref="LambdaAction"/> (optionally running every frame) at <paramref name="index"/> in <paramref name="stateName"/>.</summary>
        public static void InsertMethod(Fsm fsm, string stateName, int index, Action method, bool everyFrame) => InsertMethod(MustGetState(fsm, stateName), index, method, everyFrame);
        /// <summary>Inserts a <see cref="LambdaAction"/> (optionally running every frame) at <paramref name="index"/> in <paramref name="state"/>.</summary>
        public static void InsertMethod(FsmState state, Action method, int index, bool everyFrame) => InsertMethod(state, index, method, everyFrame);

        /// <summary>Wraps <paramref name="method"/> in a <see cref="LambdaAction"/> with <paramref name="everyFrame"/> and inserts at <paramref name="index"/>.</summary>
        public static void InsertMethod(FsmState state, int index, Action method, bool everyFrame)
        {
            var act = new LambdaAction { Method = method, EveryFrame = everyFrame };
            InsertAction(state, act, index);
        }

        /// <summary>Inserts a manual-finish <see cref="DelegateAction{Action}"/> at <paramref name="index"/> in <paramref name="stateName"/>.</summary>
        public static void InsertLambdaMethod(PlayMakerFSM fsm, string stateName, Action<Action> method, int index) => InsertLambdaMethod(MustGetState(fsm, stateName), index, method);
        /// <summary>Inserts a manual-finish <see cref="DelegateAction{Action}"/> at <paramref name="index"/> in <paramref name="stateName"/>.</summary>
        public static void InsertLambdaMethod(PlayMakerFSM fsm, string stateName, int index, Action<Action> method) => InsertLambdaMethod(MustGetState(fsm, stateName), index, method);
        /// <summary>Inserts a manual-finish <see cref="DelegateAction{Action}"/> at <paramref name="index"/> in <paramref name="stateName"/>.</summary>
        public static void InsertLambdaMethod(Fsm fsm, string stateName, Action<Action> method, int index) => InsertLambdaMethod(MustGetState(fsm, stateName), index, method);
        /// <summary>Inserts a manual-finish <see cref="DelegateAction{Action}"/> at <paramref name="index"/> in <paramref name="stateName"/>.</summary>
        public static void InsertLambdaMethod(Fsm fsm, string stateName, int index, Action<Action> method) => InsertLambdaMethod(MustGetState(fsm, stateName), index, method);
        /// <summary>Inserts a manual-finish <see cref="DelegateAction{Action}"/> at <paramref name="index"/> in <paramref name="state"/>.</summary>
        public static void InsertLambdaMethod(FsmState state, Action<Action> method, int index) => InsertLambdaMethod(state, index, method);

        /// <summary>Wraps <paramref name="method"/> in a <see cref="DelegateAction{Action}"/> passing <c>act.Finish</c> so the callback controls action completion.</summary>
        public static void InsertLambdaMethod(FsmState state, int index, Action<Action> method)
        {
            var act = new DelegateAction<Action> { Method = method };
            act.Arg = act.Finish;
            InsertAction(state, act, index);
        }

        /// <summary>Inserts a <see cref="DelegateAction{FsmStateAction}"/> callback at <paramref name="index"/> in <paramref name="stateName"/>.</summary>
        public static void InsertLambdaMethod(PlayMakerFSM fsm, string stateName, Action<FsmStateAction> method, int index) => InsertMethod(MustGetState(fsm, stateName), index, method);
        /// <summary>Inserts a <see cref="DelegateAction{FsmStateAction}"/> callback at <paramref name="index"/> in <paramref name="stateName"/>.</summary>
        public static void InsertLambdaMethod(PlayMakerFSM fsm, string stateName, int index, Action<FsmStateAction> method) => InsertMethod(MustGetState(fsm, stateName), index, method);
        /// <summary>Inserts a <see cref="DelegateAction{FsmStateAction}"/> callback at <paramref name="index"/> in <paramref name="stateName"/>.</summary>
        public static void InsertLambdaMethod(Fsm fsm, string stateName, Action<FsmStateAction> method, int index) => InsertMethod(MustGetState(fsm, stateName), index, method);
        /// <summary>Inserts a <see cref="DelegateAction{FsmStateAction}"/> callback at <paramref name="index"/> in <paramref name="stateName"/>.</summary>
        public static void InsertLambdaMethod(Fsm fsm, string stateName, int index, Action<FsmStateAction> method) => InsertMethod(MustGetState(fsm, stateName), index, method);
        /// <summary>Inserts a <see cref="DelegateAction{FsmStateAction}"/> callback at <paramref name="index"/> in <paramref name="state"/>.</summary>
        public static void InsertLambdaMethod(FsmState state, Action<FsmStateAction> method, int index) => InsertMethod(state, index, method);
        /// <summary>Inserts a <see cref="DelegateAction{FsmStateAction}"/> callback at <paramref name="index"/> in <paramref name="state"/>.</summary>
        public static void InsertLambdaMethod(FsmState state, int index, Action<FsmStateAction> method) => InsertMethod(state, index, method);

        /// <summary>Inserts an <see cref="InvokeCoroutine"/> action at <paramref name="index"/> in <paramref name="stateName"/>.</summary>
        public static void InsertCoroutine(PlayMakerFSM fsm, string stateName, int index, Func<System.Collections.IEnumerator> coroutine, bool wait = true) => InsertCoroutine(MustGetState(fsm, stateName), index, coroutine, wait);
        /// <summary>Inserts an <see cref="InvokeCoroutine"/> action at <paramref name="index"/> in <paramref name="stateName"/>.</summary>
        public static void InsertCoroutine(Fsm fsm, string stateName, int index, Func<System.Collections.IEnumerator> coroutine, bool wait = true) => InsertCoroutine(MustGetState(fsm, stateName), index, coroutine, wait);

        /// <summary>Inserts an <see cref="InvokeCoroutine"/> action at <paramref name="index"/> in <paramref name="state"/>.</summary>
        public static void InsertCoroutine(FsmState state, int index, Func<System.Collections.IEnumerator> coroutine, bool wait = true)
        {
            InsertAction(state, index, new InvokeCoroutine(coroutine, wait));
        }

        /// <summary>Inserts a <see cref="DelegateAction{FsmStateAction}"/> immediately before <paramref name="action"/> in its owning state.</summary>
        public static void InsertMethodBefore(FsmStateAction action, Action<FsmStateAction> method)
        {
            if (action?.State == null) return;
            var acts = SilksongMobileAPI.PlayMakerHybridCLRBridge.GetStateActionsSafe(action.State);
            int idx = Array.IndexOf(acts, action);
            InsertMethod(action.State, idx >= 0 ? idx : 0, method);
        }

        /// <summary>Inserts a <see cref="DelegateAction{FsmStateAction}"/> immediately after <paramref name="action"/> (or at end if missing).</summary>
        public static void InsertMethodAfter(FsmStateAction action, Action<FsmStateAction> method)
        {
            if (action?.State == null) return;
            var acts = SilksongMobileAPI.PlayMakerHybridCLRBridge.GetStateActionsSafe(action.State);
            int idx = Array.IndexOf(acts, action);
            InsertMethod(action.State, idx >= 0 ? idx + 1 : acts.Length, method);
        }

        /// <summary>Inserts a one-shot <see cref="LambdaAction"/> immediately before <paramref name="action"/> in its owning state.</summary>
        public static void InsertMethodBefore(FsmStateAction action, Action method)
        {
            if (action?.State == null) return;
            var acts = SilksongMobileAPI.PlayMakerHybridCLRBridge.GetStateActionsSafe(action.State);
            int idx = Array.IndexOf(acts, action);
            InsertMethod(action.State, idx >= 0 ? idx : 0, method, false);
        }

        /// <summary>Inserts a one-shot <see cref="LambdaAction"/> immediately after <paramref name="action"/> (or at end if missing).</summary>
        public static void InsertMethodAfter(FsmStateAction action, Action method)
        {
            if (action?.State == null) return;
            var acts = SilksongMobileAPI.PlayMakerHybridCLRBridge.GetStateActionsSafe(action.State);
            int idx = Array.IndexOf(acts, action);
            InsertMethod(action.State, idx >= 0 ? idx + 1 : acts.Length, method, false);
        }

        /// <summary>Inserts a manual-finish <see cref="DelegateAction{Action}"/> immediately before <paramref name="action"/>.</summary>
        public static void InsertLambdaMethodBefore(FsmStateAction action, Action<Action> method)
        {
            if (action?.State == null) return;
            var acts = SilksongMobileAPI.PlayMakerHybridCLRBridge.GetStateActionsSafe(action.State);
            int idx = Array.IndexOf(acts, action);
            InsertLambdaMethod(action.State, idx >= 0 ? idx : 0, method);
        }

        /// <summary>Inserts a manual-finish <see cref="DelegateAction{Action}"/> immediately after <paramref name="action"/>.</summary>
        public static void InsertLambdaMethodAfter(FsmStateAction action, Action<Action> method)
        {
            if (action?.State == null) return;
            var acts = SilksongMobileAPI.PlayMakerHybridCLRBridge.GetStateActionsSafe(action.State);
            int idx = Array.IndexOf(acts, action);
            InsertLambdaMethod(action.State, idx >= 0 ? idx + 1 : acts.Length, method);
        }

        /// <summary>Inserts <paramref name="newAction"/> immediately before <paramref name="action"/> in its owning state.</summary>
        public static void InsertActionBefore(FsmStateAction action, FsmStateAction newAction)
        {
            if (action?.State == null) return;
            var acts = SilksongMobileAPI.PlayMakerHybridCLRBridge.GetStateActionsSafe(action.State);
            int idx = Array.IndexOf(acts, action);
            InsertAction(action.State, idx >= 0 ? idx : 0, newAction);
        }

        /// <summary>Inserts <paramref name="newAction"/> immediately after <paramref name="action"/> in its owning state.</summary>
        public static void InsertActionAfter(FsmStateAction action, FsmStateAction newAction)
        {
            if (action?.State == null) return;
            var acts = SilksongMobileAPI.PlayMakerHybridCLRBridge.GetStateActionsSafe(action.State);
            int idx = Array.IndexOf(acts, action);
            InsertAction(action.State, idx >= 0 ? idx + 1 : acts.Length, newAction);
        }

        /// <summary>Replaces the action at <paramref name="index"/> in <paramref name="stateName"/>.</summary>
        public static void ReplaceAction(PlayMakerFSM fsm, string stateName, FsmStateAction action, int index) => ReplaceAction(MustGetState(fsm, stateName), index, action);
        /// <summary>Replaces the action at <paramref name="index"/> in <paramref name="stateName"/>.</summary>
        public static void ReplaceAction(PlayMakerFSM fsm, string stateName, int index, FsmStateAction action) => ReplaceAction(MustGetState(fsm, stateName), index, action);
        /// <summary>Replaces the action at <paramref name="index"/> in <paramref name="stateName"/>.</summary>
        public static void ReplaceAction(Fsm fsm, string stateName, FsmStateAction action, int index) => ReplaceAction(MustGetState(fsm, stateName), index, action);
        /// <summary>Replaces the action at <paramref name="index"/> in <paramref name="stateName"/>.</summary>
        public static void ReplaceAction(Fsm fsm, string stateName, int index, FsmStateAction action) => ReplaceAction(MustGetState(fsm, stateName), index, action);
        /// <summary>Replaces the action at <paramref name="index"/> in <paramref name="state"/>.</summary>
        public static void ReplaceAction(FsmState state, FsmStateAction action, int index) => ReplaceAction(state, index, action);

        /// <summary>Bounds-checks <paramref name="index"/> and replaces the action via <see cref="SilksongMobileAPI.PlayMakerHybridCLRBridge.SetStateActionsSafe"/>.</summary>
        public static void ReplaceAction(FsmState state, int index, FsmStateAction action)
        {
            if (state == null) return;
            var acts = SilksongMobileAPI.PlayMakerHybridCLRBridge.GetStateActionsSafe(state);
            if (index < 0 || index >= acts.Length) return;
            acts[index] = action;
            SilksongMobileAPI.PlayMakerHybridCLRBridge.SetStateActionsSafe(state, acts);
        }

        /// <summary>Replaces all actions in <paramref name="stateName"/> with <paramref name="actions"/>.</summary>
        public static void ReplaceAllActions(PlayMakerFSM fsm, string stateName, params FsmStateAction[] actions) => ReplaceAllActions(MustGetState(fsm, stateName), actions);
        /// <summary>Replaces all actions in <paramref name="stateName"/> with <paramref name="actions"/>.</summary>
        public static void ReplaceAllActions(Fsm fsm, string stateName, params FsmStateAction[] actions) => ReplaceAllActions(MustGetState(fsm, stateName), actions);

        /// <summary>Overwrites all actions on <paramref name="state"/> using <see cref="SilksongMobileAPI.PlayMakerHybridCLRBridge.SetStateActionsSafe"/>.</summary>
        public static void ReplaceAllActions(FsmState state, params FsmStateAction[] actions)
        {
            if (state == null) return;
            SilksongMobileAPI.PlayMakerHybridCLRBridge.SetStateActionsSafe(state, actions ?? Array.Empty<FsmStateAction>());
        }

        /// <summary>Transforms every action of type <typeparamref name="T"/> in <paramref name="state"/> using <paramref name="newActionGenerator"/>.</summary>
        public static void ReplaceActionsOfType<T>(FsmState state, Func<T, FsmStateAction> newActionGenerator) where T : FsmStateAction
        {
            if (state == null || newActionGenerator == null) return;
            var acts = SilksongMobileAPI.PlayMakerHybridCLRBridge.GetStateActionsSafe(state);
            bool changed = false;
            for (int i = 0; i < acts.Length; i++)
            {
                if (acts[i] is T typed)
                {
                    acts[i] = newActionGenerator(typed);
                    changed = true;
                }
            }
            if (changed)
            {
                SilksongMobileAPI.PlayMakerHybridCLRBridge.SetStateActionsSafe(state, acts);
            }
        }

        /// <summary>Replaces the first action matching <typeparamref name="T"/> in <paramref name="state"/> with <paramref name="newAction"/>.</summary>
        public static void ReplaceFirstActionOfType<T>(FsmState state, FsmStateAction newAction) where T : FsmStateAction
        {
            int idx = IndexFirstActionOfType<T>(state);
            if (idx >= 0) ReplaceAction(state, idx, newAction);
        }

        /// <summary>Replaces the last action matching <typeparamref name="T"/> in <paramref name="state"/> with <paramref name="newAction"/>.</summary>
        public static void ReplaceLastActionOfType<T>(FsmState state, FsmStateAction newAction) where T : FsmStateAction
        {
            int idx = IndexLastActionOfType<T>(state);
            if (idx >= 0) ReplaceAction(state, idx, newAction);
        }

        /// <summary>Redirects transition <paramref name="eventName"/> on <paramref name="stateName"/> to <paramref name="toState"/>.</summary>
        public static bool ChangeTransition(PlayMakerFSM fsm, string stateName, string eventName, string toState) => ChangeTransition(MustGetState(fsm, stateName), eventName, toState);
        /// <summary>Redirects transition <paramref name="eventName"/> on <paramref name="stateName"/> to <paramref name="toState"/>.</summary>
        public static bool ChangeTransition(Fsm fsm, string stateName, string eventName, string toState) => ChangeTransition(MustGetState(fsm, stateName), eventName, toState);

        /// <summary>Finds <paramref name="eventName"/> on <paramref name="state"/> and updates both <c>ToState</c> and resolved <c>ToFsmState</c>.</summary>
        public static bool ChangeTransition(FsmState state, string eventName, string toState)
        {
            var tr = GetTransition(state, eventName);
            if (tr == null) return false;
            tr.ToState = toState;
            tr.ToFsmState = state?.Fsm != null ? GetState(state.Fsm, toState) : null;
            return true;
        }

        /// <summary>Redirects global transition <paramref name="globalEventName"/> on <paramref name="fsm"/> to <paramref name="toState"/>.</summary>
        public static bool ChangeGlobalTransition(PlayMakerFSM fsm, string globalEventName, string toState) => ChangeGlobalTransition(fsm.Fsm, globalEventName, toState);

        /// <summary>Finds global transition <paramref name="globalEventName"/> on <paramref name="fsm"/> and updates both <c>ToState</c> and <c>ToFsmState</c>.</summary>
        public static bool ChangeGlobalTransition(Fsm fsm, string globalEventName, string toState)
        {
            var tr = GetGlobalTransition(fsm, globalEventName);
            if (tr == null) return false;
            tr.ToState = toState;
            tr.ToFsmState = GetState(fsm, toState);
            return true;
        }

        /// <summary>Returns a new array excluding elements for which <paramref name="shouldBeRemovedCallback"/> returns true (or <paramref name="origArray"/> unchanged if none).</summary>
        public static T[] RemoveItemsFromArray<T>(T[] origArray, Func<T, bool> shouldBeRemovedCallback)
        {
            if (origArray == null || shouldBeRemovedCallback == null) return origArray ?? Array.Empty<T>();
            int removeCount = 0;
            for (int i = 0; i < origArray.Length; i++)
            {
                if (shouldBeRemovedCallback(origArray[i])) removeCount++;
            }
            if (removeCount == 0) return origArray;
            var res = new T[origArray.Length - removeCount];
            int idx = 0;
            for (int i = 0; i < origArray.Length; i++)
            {
                if (!shouldBeRemovedCallback(origArray[i]))
                    res[idx++] = origArray[i];
            }
            return res;
        }

        /// <summary>Removes state <paramref name="stateName"/> from <paramref name="fsm"/>.</summary>
        public static void RemoveState(PlayMakerFSM fsm, string stateName) => RemoveState(fsm.Fsm, stateName);

        /// <summary>Loads <paramref name="fsm"/> and filters out any state matching <paramref name="stateName"/>.</summary>
        public static void RemoveState(Fsm fsm, string stateName)
        {
            if (fsm == null) return;
            EnsureFsmLoaded(fsm);
            fsm.States = RemoveItemsFromArray(fsm.States ?? Array.Empty<FsmState>(), s => s != null && s.Name == stateName);
        }

        /// <summary>Removes transition <paramref name="eventName"/> from <paramref name="stateName"/>.</summary>
        public static void RemoveTransition(PlayMakerFSM fsm, string stateName, string eventName) => RemoveTransition(MustGetState(fsm, stateName), eventName);
        /// <summary>Removes transition <paramref name="eventName"/> from <paramref name="stateName"/>.</summary>
        public static void RemoveTransition(Fsm fsm, string stateName, string eventName) => RemoveTransition(MustGetState(fsm, stateName), eventName);

        /// <summary>Filters out transitions matching <paramref name="eventName"/> on <paramref name="state"/>.</summary>
        public static void RemoveTransition(FsmState state, string eventName)
        {
            if (state == null || state.Transitions == null) return;
            state.Transitions = RemoveItemsFromArray(state.Transitions, t => t != null && t.EventName == eventName);
        }

        /// <summary>Removes global transition <paramref name="globalEventName"/> from <paramref name="fsm"/>.</summary>
        public static void RemoveGlobalTransition(PlayMakerFSM fsm, string globalEventName) => RemoveGlobalTransition(fsm.Fsm, globalEventName);

        /// <summary>Filters out global transitions matching <paramref name="globalEventName"/> on <paramref name="fsm"/>.</summary>
        public static void RemoveGlobalTransition(Fsm fsm, string globalEventName)
        {
            if (fsm == null || fsm.GlobalTransitions == null) return;
            fsm.GlobalTransitions = RemoveItemsFromArray(fsm.GlobalTransitions, t => t != null && t.EventName == globalEventName);
        }

        /// <summary>Removes all transitions targeting <paramref name="toState"/> across every state in <paramref name="fsm"/>.</summary>
        public static void RemoveTransitionsTo(PlayMakerFSM fsm, string toState) => RemoveTransitionsTo(fsm.Fsm, toState);

        /// <summary>Loads <paramref name="fsm"/> and removes transitions targeting <paramref name="toState"/> from all states.</summary>
        public static void RemoveTransitionsTo(Fsm fsm, string toState)
        {
            if (fsm == null) return;
            EnsureFsmLoaded(fsm);
            var states = fsm.States;
            if (states == null) return;
            for (int i = 0; i < states.Length; i++)
            {
                RemoveTransitionsTo(states[i], toState);
            }
        }

        /// <summary>Removes transitions from <paramref name="stateName"/> targeting <paramref name="toState"/>.</summary>
        public static void RemoveTransitionsTo(PlayMakerFSM fsm, string stateName, string toState) => RemoveTransitionsTo(MustGetState(fsm, stateName), toState);
        /// <summary>Removes transitions from <paramref name="stateName"/> targeting <paramref name="toState"/>.</summary>
        public static void RemoveTransitionsTo(Fsm fsm, string stateName, string toState) => RemoveTransitionsTo(MustGetState(fsm, stateName), toState);

        /// <summary>Filters out transitions on <paramref name="state"/> whose <c>ToState</c> equals <paramref name="toState"/>.</summary>
        public static void RemoveTransitionsTo(FsmState state, string toState)
        {
            if (state == null || state.Transitions == null) return;
            state.Transitions = RemoveItemsFromArray(state.Transitions, t => t != null && t.ToState == toState);
        }

        /// <summary>Clears all outgoing transitions on <paramref name="stateName"/>.</summary>
        public static void RemoveTransitions(PlayMakerFSM fsm, string stateName) => RemoveTransitions(MustGetState(fsm, stateName));
        /// <summary>Clears all outgoing transitions on <paramref name="stateName"/>.</summary>
        public static void RemoveTransitions(Fsm fsm, string stateName) => RemoveTransitions(MustGetState(fsm, stateName));

        /// <summary>Clears all outgoing transitions on <paramref name="state"/>.</summary>
        public static void RemoveTransitions(FsmState state)
        {
            if (state == null) return;
            state.Transitions = Array.Empty<FsmTransition>();
        }

        /// <summary>Removes the action at <paramref name="index"/> from <paramref name="stateName"/>.</summary>
        public static bool RemoveAction(PlayMakerFSM fsm, string stateName, int index) => RemoveAction(MustGetState(fsm, stateName), index);
        /// <summary>Removes the action at <paramref name="index"/> from <paramref name="stateName"/>.</summary>
        public static bool RemoveAction(Fsm fsm, string stateName, int index) => RemoveAction(MustGetState(fsm, stateName), index);

        /// <summary>Bounds-checks <paramref name="index"/> and deletes the action from <paramref name="state"/> via <see cref="SilksongMobileAPI.PlayMakerHybridCLRBridge"/>.</summary>
        public static bool RemoveAction(FsmState state, int index)
        {
            if (state == null) return false;
            var orig = SilksongMobileAPI.PlayMakerHybridCLRBridge.GetStateActionsSafe(state);
            if (index < 0 || index >= orig.Length) return false;
            var next = new FsmStateAction[orig.Length - 1];
            for (int i = 0; i < index; i++) next[i] = orig[i];
            for (int i = index; i < next.Length; i++) next[i] = orig[i + 1];
            SilksongMobileAPI.PlayMakerHybridCLRBridge.SetStateActionsSafe(state, next);
            return true;
        }

        /// <summary>Removes all actions assignable to <typeparamref name="T"/> from every state in <paramref name="fsm"/>.</summary>
        public static void RemoveActionsOfType<T>(PlayMakerFSM fsm) where T : FsmStateAction => RemoveActionsOfType<T>(fsm.Fsm);

        /// <summary>Loads <paramref name="fsm"/> and removes all actions of type <typeparamref name="T"/> across all states.</summary>
        public static void RemoveActionsOfType<T>(Fsm fsm) where T : FsmStateAction
        {
            if (fsm == null) return;
            EnsureFsmLoaded(fsm);
            var states = fsm.States;
            if (states == null) return;
            for (int i = 0; i < states.Length; i++)
            {
                RemoveActionsOfType<T>(states[i]);
            }
        }

        /// <summary>Removes all actions of type <typeparamref name="T"/> from <paramref name="stateName"/>.</summary>
        public static void RemoveActionsOfType<T>(PlayMakerFSM fsm, string stateName) where T : FsmStateAction => RemoveActionsOfType<T>(MustGetState(fsm, stateName));
        /// <summary>Removes all actions of type <typeparamref name="T"/> from <paramref name="stateName"/>.</summary>
        public static void RemoveActionsOfType<T>(Fsm fsm, string stateName) where T : FsmStateAction => RemoveActionsOfType<T>(MustGetState(fsm, stateName));

        /// <summary>Removes all actions assignable to <typeparamref name="T"/> from <paramref name="state"/>.</summary>
        public static void RemoveActionsOfType<T>(FsmState state) where T : FsmStateAction
        {
            if (state == null) return;
            var orig = SilksongMobileAPI.PlayMakerHybridCLRBridge.GetStateActionsSafe(state);
            var next = RemoveItemsFromArray(orig, a => a is T);
            if (!ReferenceEquals(orig, next))
            {
                SilksongMobileAPI.PlayMakerHybridCLRBridge.SetStateActionsSafe(state, next);
            }
        }

        /// <summary>Removes the first action of type <typeparamref name="T"/> from <paramref name="stateName"/>.</summary>
        public static void RemoveFirstActionOfType<T>(PlayMakerFSM fsm, string stateName) where T : FsmStateAction => RemoveFirstActionOfType<T>(MustGetState(fsm, stateName));
        /// <summary>Removes the first action of type <typeparamref name="T"/> from <paramref name="stateName"/>.</summary>
        public static void RemoveFirstActionOfType<T>(Fsm fsm, string stateName) where T : FsmStateAction => RemoveFirstActionOfType<T>(MustGetState(fsm, stateName));

        /// <summary>Removes the first action of type <typeparamref name="T"/> from <paramref name="state"/> if found.</summary>
        public static void RemoveFirstActionOfType<T>(FsmState state) where T : FsmStateAction
        {
            int idx = IndexFirstActionOfType<T>(state);
            if (idx != -1) RemoveAction(state, idx);
        }

        /// <summary>Removes the first action matching <paramref name="predicate"/> from <paramref name="state"/> if found.</summary>
        public static void RemoveFirstActionMatching(FsmState state, Func<FsmStateAction, bool> predicate)
        {
            int idx = IndexFirstActionMatching(state, predicate);
            if (idx != -1) RemoveAction(state, idx);
        }

        /// <summary>Removes the last action of type <typeparamref name="T"/> from <paramref name="stateName"/>.</summary>
        public static void RemoveLastActionOfType<T>(PlayMakerFSM fsm, string stateName) where T : FsmStateAction => RemoveLastActionOfType<T>(MustGetState(fsm, stateName));
        /// <summary>Removes the last action of type <typeparamref name="T"/> from <paramref name="stateName"/>.</summary>
        public static void RemoveLastActionOfType<T>(Fsm fsm, string stateName) where T : FsmStateAction => RemoveLastActionOfType<T>(MustGetState(fsm, stateName));

        /// <summary>Removes the last action of type <typeparamref name="T"/> from <paramref name="state"/> if found.</summary>
        public static void RemoveLastActionOfType<T>(FsmState state) where T : FsmStateAction
        {
            int idx = IndexLastActionOfType<T>(state);
            if (idx != -1) RemoveAction(state, idx);
        }

        /// <summary>Removes the last action matching <paramref name="predicate"/> from <paramref name="state"/> if found.</summary>
        public static void RemoveLastActionMatching(FsmState state, Func<FsmStateAction, bool> predicate)
        {
            int idx = IndexLastActionMatching(state, predicate);
            if (idx != -1) RemoveAction(state, idx);
        }

        /// <summary>Disables the action at <paramref name="index"/> in <paramref name="stateName"/>.</summary>
        public static bool DisableAction(PlayMakerFSM fsm, string stateName, int index) => DisableAction(MustGetState(fsm, stateName), index);
        /// <summary>Disables the action at <paramref name="index"/> in <paramref name="stateName"/>.</summary>
        public static bool DisableAction(Fsm fsm, string stateName, int index) => DisableAction(MustGetState(fsm, stateName), index);

        /// <summary>Sets <c>Enabled = false</c> on action <paramref name="index"/> of <paramref name="state"/> and commits via <c>SetStateActionsSafe</c>.</summary>
        public static bool DisableAction(FsmState state, int index)
        {
            if (state == null) return false;
            var acts = SilksongMobileAPI.PlayMakerHybridCLRBridge.GetStateActionsSafe(state);
            if (index < 0 || index >= acts.Length || acts[index] == null) return false;
            acts[index].Enabled = false;
            SilksongMobileAPI.PlayMakerHybridCLRBridge.SetStateActionsSafe(state, acts);
            return true;
        }

        /// <summary>Disables multiple actions by index in <paramref name="stateName"/>.</summary>
        public static bool DisableActions(PlayMakerFSM fsm, string stateName, params int[] indices) => DisableActions(MustGetState(fsm, stateName), indices);
        /// <summary>Disables multiple actions by index in <paramref name="stateName"/>.</summary>
        public static bool DisableActions(Fsm fsm, string stateName, params int[] indices) => DisableActions(MustGetState(fsm, stateName), indices);

        /// <summary>Disables each action index in <paramref name="indices"/>, returning true only if all succeeded.</summary>
        public static bool DisableActions(FsmState state, params int[] indices)
        {
            if (state == null || indices == null) return false;
            bool ok = true;
            for (int i = 0; i < indices.Length; i++)
            {
                ok = ok && DisableAction(state, indices[i]);
            }
            return ok;
        }

        /// <summary>Disables all actions of type <typeparamref name="T"/> across every state of <paramref name="fsm"/>.</summary>
        public static void DisableActionsOfType<T>(PlayMakerFSM fsm) where T : FsmStateAction => DisableActionsOfType<T>(fsm.Fsm);

        /// <summary>Loads <paramref name="fsm"/> and disables all actions of type <typeparamref name="T"/> in all states.</summary>
        public static void DisableActionsOfType<T>(Fsm fsm) where T : FsmStateAction
        {
            if (fsm == null) return;
            EnsureFsmLoaded(fsm);
            var states = fsm.States;
            if (states == null) return;
            for (int i = 0; i < states.Length; i++)
            {
                DisableActionsOfType<T>(states[i]);
            }
        }

        /// <summary>Disables all actions of type <typeparamref name="T"/> in <paramref name="stateName"/>.</summary>
        public static void DisableActionsOfType<T>(PlayMakerFSM fsm, string stateName) where T : FsmStateAction => DisableActionsOfType<T>(MustGetState(fsm, stateName));
        /// <summary>Disables all actions of type <typeparamref name="T"/> in <paramref name="stateName"/>.</summary>
        public static void DisableActionsOfType<T>(Fsm fsm, string stateName) where T : FsmStateAction => DisableActionsOfType<T>(MustGetState(fsm, stateName));

        /// <summary>Sets <c>Enabled = false</c> on all actions assignable to <typeparamref name="T"/> in <paramref name="state"/>.</summary>
        public static void DisableActionsOfType<T>(FsmState state) where T : FsmStateAction
        {
            if (state == null) return;
            var acts = SilksongMobileAPI.PlayMakerHybridCLRBridge.GetStateActionsSafe(state);
            bool changed = false;
            for (int i = 0; i < acts.Length; i++)
            {
                if (acts[i] is T)
                {
                    acts[i].Enabled = false;
                    changed = true;
                }
            }
            if (changed)
            {
                SilksongMobileAPI.PlayMakerHybridCLRBridge.SetStateActionsSafe(state, acts);
            }
        }

        /// <summary>Appends a newly constructed <typeparamref name="T"/> variable named <paramref name="name"/> to a variable array.</summary>
        public static T[] MakeNewVariableArray<T>(T[] orig, string name) where T : NamedVariable, new()
        {
            if (orig == null) orig = Array.Empty<T>();
            var res = new T[orig.Length + 1];
            orig.CopyTo(res, 0);
            var item = new T { Name = name };
            res[orig.Length] = item;
            return res;
        }

        /// <summary>Adds and registers a new <see cref="FsmFloat"/> variable on <paramref name="fsm"/>.</summary>
        public static FsmFloat AddFloatVariable(PlayMakerFSM fsm, string name) => AddFloatVariable(fsm.Fsm, name);
        /// <summary>Appends a new <see cref="FsmFloat"/> to <c>fsm.Variables.FloatVariables</c> and registers it in PlayMaker's variable lookup.</summary>
        public static FsmFloat AddFloatVariable(Fsm fsm, string name)
        {
            var next = MakeNewVariableArray(fsm.Variables.FloatVariables, name);
            fsm.Variables.FloatVariables = next;
            var v = next[next.Length - 1];
            fsm.Variables.AddVariableLookup(v);
            return v;
        }

        /// <summary>Adds and registers a new <see cref="FsmInt"/> variable on <paramref name="fsm"/>.</summary>
        public static FsmInt AddIntVariable(PlayMakerFSM fsm, string name) => AddIntVariable(fsm.Fsm, name);
        /// <summary>Appends a new <see cref="FsmInt"/> to <c>fsm.Variables.IntVariables</c> and registers it in PlayMaker's variable lookup.</summary>
        public static FsmInt AddIntVariable(Fsm fsm, string name)
        {
            var next = MakeNewVariableArray(fsm.Variables.IntVariables, name);
            fsm.Variables.IntVariables = next;
            var v = next[next.Length - 1];
            fsm.Variables.AddVariableLookup(v);
            return v;
        }

        /// <summary>Adds and registers a new <see cref="FsmBool"/> variable on <paramref name="fsm"/>.</summary>
        public static FsmBool AddBoolVariable(PlayMakerFSM fsm, string name) => AddBoolVariable(fsm.Fsm, name);
        /// <summary>Appends a new <see cref="FsmBool"/> to <c>fsm.Variables.BoolVariables</c> and registers it in PlayMaker's variable lookup.</summary>
        public static FsmBool AddBoolVariable(Fsm fsm, string name)
        {
            var next = MakeNewVariableArray(fsm.Variables.BoolVariables, name);
            fsm.Variables.BoolVariables = next;
            var v = next[next.Length - 1];
            fsm.Variables.AddVariableLookup(v);
            return v;
        }

        /// <summary>Adds and registers a new <see cref="FsmString"/> variable on <paramref name="fsm"/>.</summary>
        public static FsmString AddStringVariable(PlayMakerFSM fsm, string name) => AddStringVariable(fsm.Fsm, name);
        /// <summary>Appends a new <see cref="FsmString"/> to <c>fsm.Variables.StringVariables</c> and registers it in PlayMaker's variable lookup.</summary>
        public static FsmString AddStringVariable(Fsm fsm, string name)
        {
            var next = MakeNewVariableArray(fsm.Variables.StringVariables, name);
            fsm.Variables.StringVariables = next;
            var v = next[next.Length - 1];
            fsm.Variables.AddVariableLookup(v);
            return v;
        }

        /// <summary>Adds and registers a new <see cref="FsmVector2"/> variable on <paramref name="fsm"/>.</summary>
        public static FsmVector2 AddVector2Variable(PlayMakerFSM fsm, string name) => AddVector2Variable(fsm.Fsm, name);
        /// <summary>Appends a new <see cref="FsmVector2"/> to <c>fsm.Variables.Vector2Variables</c> and registers it in PlayMaker's variable lookup.</summary>
        public static FsmVector2 AddVector2Variable(Fsm fsm, string name)
        {
            var next = MakeNewVariableArray(fsm.Variables.Vector2Variables, name);
            fsm.Variables.Vector2Variables = next;
            var v = next[next.Length - 1];
            fsm.Variables.AddVariableLookup(v);
            return v;
        }

        /// <summary>Adds and registers a new <see cref="FsmVector3"/> variable on <paramref name="fsm"/>.</summary>
        public static FsmVector3 AddVector3Variable(PlayMakerFSM fsm, string name) => AddVector3Variable(fsm.Fsm, name);
        /// <summary>Appends a new <see cref="FsmVector3"/> to <c>fsm.Variables.Vector3Variables</c> and registers it in PlayMaker's variable lookup.</summary>
        public static FsmVector3 AddVector3Variable(Fsm fsm, string name)
        {
            var next = MakeNewVariableArray(fsm.Variables.Vector3Variables, name);
            fsm.Variables.Vector3Variables = next;
            var v = next[next.Length - 1];
            fsm.Variables.AddVariableLookup(v);
            return v;
        }

        /// <summary>Adds and registers a new <see cref="FsmRect"/> variable on <paramref name="fsm"/>.</summary>
        public static FsmRect AddRectVariable(PlayMakerFSM fsm, string name) => AddRectVariable(fsm.Fsm, name);
        /// <summary>Appends a new <see cref="FsmRect"/> to <c>fsm.Variables.RectVariables</c> and registers it in PlayMaker's variable lookup.</summary>
        public static FsmRect AddRectVariable(Fsm fsm, string name)
        {
            var next = MakeNewVariableArray(fsm.Variables.RectVariables, name);
            fsm.Variables.RectVariables = next;
            var v = next[next.Length - 1];
            fsm.Variables.AddVariableLookup(v);
            return v;
        }

        /// <summary>Adds and registers a new <see cref="FsmQuaternion"/> variable on <paramref name="fsm"/>.</summary>
        public static FsmQuaternion AddQuaternionVariable(PlayMakerFSM fsm, string name) => AddQuaternionVariable(fsm.Fsm, name);
        /// <summary>Appends a new <see cref="FsmQuaternion"/> to <c>fsm.Variables.QuaternionVariables</c> and registers it in PlayMaker's variable lookup.</summary>
        public static FsmQuaternion AddQuaternionVariable(Fsm fsm, string name)
        {
            var next = MakeNewVariableArray(fsm.Variables.QuaternionVariables, name);
            fsm.Variables.QuaternionVariables = next;
            var v = next[next.Length - 1];
            fsm.Variables.AddVariableLookup(v);
            return v;
        }

        /// <summary>Adds and registers a new <see cref="FsmColor"/> variable on <paramref name="fsm"/>.</summary>
        public static FsmColor AddColorVariable(PlayMakerFSM fsm, string name) => AddColorVariable(fsm.Fsm, name);
        /// <summary>Appends a new <see cref="FsmColor"/> to <c>fsm.Variables.ColorVariables</c> and registers it in PlayMaker's variable lookup.</summary>
        public static FsmColor AddColorVariable(Fsm fsm, string name)
        {
            var next = MakeNewVariableArray(fsm.Variables.ColorVariables, name);
            fsm.Variables.ColorVariables = next;
            var v = next[next.Length - 1];
            fsm.Variables.AddVariableLookup(v);
            return v;
        }

        /// <summary>Adds and registers a new <see cref="FsmGameObject"/> variable on <paramref name="fsm"/>.</summary>
        public static FsmGameObject AddGameObjectVariable(PlayMakerFSM fsm, string name) => AddGameObjectVariable(fsm.Fsm, name);
        /// <summary>Appends a new <see cref="FsmGameObject"/> to <c>fsm.Variables.GameObjectVariables</c> and registers it in PlayMaker's variable lookup.</summary>
        public static FsmGameObject AddGameObjectVariable(Fsm fsm, string name)
        {
            var next = MakeNewVariableArray(fsm.Variables.GameObjectVariables, name);
            fsm.Variables.GameObjectVariables = next;
            var v = next[next.Length - 1];
            fsm.Variables.AddVariableLookup(v);
            return v;
        }

        /// <summary>Adds and registers a new <see cref="FsmArray"/> variable on <paramref name="fsm"/>.</summary>
        public static FsmArray AddArrayVariable(PlayMakerFSM fsm, string name) => AddArrayVariable(fsm.Fsm, name);
        /// <summary>Appends a new <see cref="FsmArray"/> to <c>fsm.Variables.ArrayVariables</c> and registers it in PlayMaker's variable lookup.</summary>
        public static FsmArray AddArrayVariable(Fsm fsm, string name)
        {
            var next = MakeNewVariableArray(fsm.Variables.ArrayVariables, name);
            fsm.Variables.ArrayVariables = next;
            var v = next[next.Length - 1];
            fsm.Variables.AddVariableLookup(v);
            return v;
        }

        /// <summary>Adds and registers a new <see cref="FsmEnum"/> variable on <paramref name="fsm"/>.</summary>
        public static FsmEnum AddEnumVariable(PlayMakerFSM fsm, string name) => AddEnumVariable(fsm.Fsm, name);
        /// <summary>Appends a new <see cref="FsmEnum"/> to <c>fsm.Variables.EnumVariables</c> and registers it in PlayMaker's variable lookup.</summary>
        public static FsmEnum AddEnumVariable(Fsm fsm, string name)
        {
            var next = MakeNewVariableArray(fsm.Variables.EnumVariables, name);
            fsm.Variables.EnumVariables = next;
            var v = next[next.Length - 1];
            fsm.Variables.AddVariableLookup(v);
            return v;
        }

        /// <summary>Adds and registers a new <see cref="FsmObject"/> variable on <paramref name="fsm"/>.</summary>
        public static FsmObject AddObjectVariable(PlayMakerFSM fsm, string name) => AddObjectVariable(fsm.Fsm, name);
        /// <summary>Appends a new <see cref="FsmObject"/> to <c>fsm.Variables.ObjectVariables</c> and registers it in PlayMaker's variable lookup.</summary>
        public static FsmObject AddObjectVariable(Fsm fsm, string name)
        {
            var next = MakeNewVariableArray(fsm.Variables.ObjectVariables, name);
            fsm.Variables.ObjectVariables = next;
            var v = next[next.Length - 1];
            fsm.Variables.AddVariableLookup(v);
            return v;
        }

        /// <summary>Adds and registers a new <see cref="FsmMaterial"/> variable on <paramref name="fsm"/>.</summary>
        public static FsmMaterial AddMaterialVariable(PlayMakerFSM fsm, string name) => AddMaterialVariable(fsm.Fsm, name);
        /// <summary>Appends a new <see cref="FsmMaterial"/> to <c>fsm.Variables.MaterialVariables</c> and registers it in PlayMaker's variable lookup.</summary>
        public static FsmMaterial AddMaterialVariable(Fsm fsm, string name)
        {
            var next = MakeNewVariableArray(fsm.Variables.MaterialVariables, name);
            fsm.Variables.MaterialVariables = next;
            var v = next[next.Length - 1];
            fsm.Variables.AddVariableLookup(v);
            return v;
        }

        /// <summary>Adds and registers a new <see cref="FsmTexture"/> variable on <paramref name="fsm"/>.</summary>
        public static FsmTexture AddTextureVariable(PlayMakerFSM fsm, string name) => AddTextureVariable(fsm.Fsm, name);
        /// <summary>Appends a new <see cref="FsmTexture"/> to <c>fsm.Variables.TextureVariables</c> and registers it in PlayMaker's variable lookup.</summary>
        public static FsmTexture AddTextureVariable(Fsm fsm, string name)
        {
            var next = MakeNewVariableArray(fsm.Variables.TextureVariables, name);
            fsm.Variables.TextureVariables = next;
            var v = next[next.Length - 1];
            fsm.Variables.AddVariableLookup(v);
            return v;
        }

        /// <summary>Linearly searches <paramref name="orig"/> for a <see cref="NamedVariable"/> whose <c>Name</c> equals <paramref name="name"/>.</summary>
        public static T FindInVariableArray<T>(T[] orig, string name) where T : NamedVariable
        {
            if (orig == null) return default;
            for (int i = 0; i < orig.Length; i++)
            {
                if (orig[i] != null && orig[i].Name == name)
                    return orig[i];
            }
            return default;
        }

        /// <summary>Finds an existing <see cref="FsmFloat"/> variable by name, or null if absent.</summary>
        public static FsmFloat FindFloatVariable(PlayMakerFSM fsm, string name) => FindFloatVariable(fsm.Fsm, name);
        /// <summary>Finds an existing <see cref="FsmFloat"/> variable by name, or null if absent.</summary>
        public static FsmFloat FindFloatVariable(Fsm fsm, string name) => FindInVariableArray(fsm.Variables.FloatVariables, name);

        /// <summary>Finds an existing <see cref="FsmInt"/> variable by name, or null if absent.</summary>
        public static FsmInt FindIntVariable(PlayMakerFSM fsm, string name) => FindIntVariable(fsm.Fsm, name);
        /// <summary>Finds an existing <see cref="FsmInt"/> variable by name, or null if absent.</summary>
        public static FsmInt FindIntVariable(Fsm fsm, string name) => FindInVariableArray(fsm.Variables.IntVariables, name);

        /// <summary>Finds an existing <see cref="FsmBool"/> variable by name, or null if absent.</summary>
        public static FsmBool FindBoolVariable(PlayMakerFSM fsm, string name) => FindBoolVariable(fsm.Fsm, name);
        /// <summary>Finds an existing <see cref="FsmBool"/> variable by name, or null if absent.</summary>
        public static FsmBool FindBoolVariable(Fsm fsm, string name) => FindInVariableArray(fsm.Variables.BoolVariables, name);

        /// <summary>Finds an existing <see cref="FsmString"/> variable by name, or null if absent.</summary>
        public static FsmString FindStringVariable(PlayMakerFSM fsm, string name) => FindStringVariable(fsm.Fsm, name);
        /// <summary>Finds an existing <see cref="FsmString"/> variable by name, or null if absent.</summary>
        public static FsmString FindStringVariable(Fsm fsm, string name) => FindInVariableArray(fsm.Variables.StringVariables, name);

        /// <summary>Finds an existing <see cref="FsmVector2"/> variable by name, or null if absent.</summary>
        public static FsmVector2 FindVector2Variable(PlayMakerFSM fsm, string name) => FindVector2Variable(fsm.Fsm, name);
        /// <summary>Finds an existing <see cref="FsmVector2"/> variable by name, or null if absent.</summary>
        public static FsmVector2 FindVector2Variable(Fsm fsm, string name) => FindInVariableArray(fsm.Variables.Vector2Variables, name);

        /// <summary>Finds an existing <see cref="FsmVector3"/> variable by name, or null if absent.</summary>
        public static FsmVector3 FindVector3Variable(PlayMakerFSM fsm, string name) => FindVector3Variable(fsm.Fsm, name);
        /// <summary>Finds an existing <see cref="FsmVector3"/> variable by name, or null if absent.</summary>
        public static FsmVector3 FindVector3Variable(Fsm fsm, string name) => FindInVariableArray(fsm.Variables.Vector3Variables, name);

        /// <summary>Finds an existing <see cref="FsmRect"/> variable by name, or null if absent.</summary>
        public static FsmRect FindRectVariable(PlayMakerFSM fsm, string name) => FindRectVariable(fsm.Fsm, name);
        /// <summary>Finds an existing <see cref="FsmRect"/> variable by name, or null if absent.</summary>
        public static FsmRect FindRectVariable(Fsm fsm, string name) => FindInVariableArray(fsm.Variables.RectVariables, name);

        /// <summary>Finds an existing <see cref="FsmQuaternion"/> variable by name, or null if absent.</summary>
        public static FsmQuaternion FindQuaternionVariable(PlayMakerFSM fsm, string name) => FindQuaternionVariable(fsm.Fsm, name);
        /// <summary>Finds an existing <see cref="FsmQuaternion"/> variable by name, or null if absent.</summary>
        public static FsmQuaternion FindQuaternionVariable(Fsm fsm, string name) => FindInVariableArray(fsm.Variables.QuaternionVariables, name);

        /// <summary>Finds an existing <see cref="FsmColor"/> variable by name, or null if absent.</summary>
        public static FsmColor FindColorVariable(PlayMakerFSM fsm, string name) => FindColorVariable(fsm.Fsm, name);
        /// <summary>Finds an existing <see cref="FsmColor"/> variable by name, or null if absent.</summary>
        public static FsmColor FindColorVariable(Fsm fsm, string name) => FindInVariableArray(fsm.Variables.ColorVariables, name);

        /// <summary>Finds an existing <see cref="FsmGameObject"/> variable by name, or null if absent.</summary>
        public static FsmGameObject FindGameObjectVariable(PlayMakerFSM fsm, string name) => FindGameObjectVariable(fsm.Fsm, name);
        /// <summary>Finds an existing <see cref="FsmGameObject"/> variable by name, or null if absent.</summary>
        public static FsmGameObject FindGameObjectVariable(Fsm fsm, string name) => FindInVariableArray(fsm.Variables.GameObjectVariables, name);

        /// <summary>Finds an existing <see cref="FsmArray"/> variable by name, or null if absent.</summary>
        public static FsmArray FindArrayVariable(PlayMakerFSM fsm, string name) => FindArrayVariable(fsm.Fsm, name);
        /// <summary>Finds an existing <see cref="FsmArray"/> variable by name, or null if absent.</summary>
        public static FsmArray FindArrayVariable(Fsm fsm, string name) => FindInVariableArray(fsm.Variables.ArrayVariables, name);

        /// <summary>Finds an existing <see cref="FsmEnum"/> variable by name, or null if absent.</summary>
        public static FsmEnum FindEnumVariable(PlayMakerFSM fsm, string name) => FindEnumVariable(fsm.Fsm, name);
        /// <summary>Finds an existing <see cref="FsmEnum"/> variable by name, or null if absent.</summary>
        public static FsmEnum FindEnumVariable(Fsm fsm, string name) => FindInVariableArray(fsm.Variables.EnumVariables, name);

        /// <summary>Finds an existing <see cref="FsmObject"/> variable by name, or null if absent.</summary>
        public static FsmObject FindObjectVariable(PlayMakerFSM fsm, string name) => FindObjectVariable(fsm.Fsm, name);
        /// <summary>Finds an existing <see cref="FsmObject"/> variable by name, or null if absent.</summary>
        public static FsmObject FindObjectVariable(Fsm fsm, string name) => FindInVariableArray(fsm.Variables.ObjectVariables, name);

        /// <summary>Finds an existing <see cref="FsmMaterial"/> variable by name, or null if absent.</summary>
        public static FsmMaterial FindMaterialVariable(PlayMakerFSM fsm, string name) => FindMaterialVariable(fsm.Fsm, name);
        /// <summary>Finds an existing <see cref="FsmMaterial"/> variable by name, or null if absent.</summary>
        public static FsmMaterial FindMaterialVariable(Fsm fsm, string name) => FindInVariableArray(fsm.Variables.MaterialVariables, name);

        /// <summary>Finds an existing <see cref="FsmTexture"/> variable by name, or null if absent.</summary>
        public static FsmTexture FindTextureVariable(PlayMakerFSM fsm, string name) => FindTextureVariable(fsm.Fsm, name);
        /// <summary>Finds an existing <see cref="FsmTexture"/> variable by name, or null if absent.</summary>
        public static FsmTexture FindTextureVariable(Fsm fsm, string name) => FindInVariableArray(fsm.Variables.TextureVariables, name);

        /// <summary>Returns existing <see cref="FsmFloat"/> variable or creates and registers a new one.</summary>
        public static FsmFloat GetFloatVariable(PlayMakerFSM fsm, string name) => GetFloatVariable(fsm.Fsm, name);
        /// <summary>Returns existing <see cref="FsmFloat"/> variable or creates and registers a new one.</summary>
        public static FsmFloat GetFloatVariable(Fsm fsm, string name) => FindFloatVariable(fsm, name) ?? AddFloatVariable(fsm, name);

        /// <summary>Returns existing <see cref="FsmInt"/> variable or creates and registers a new one.</summary>
        public static FsmInt GetIntVariable(PlayMakerFSM fsm, string name) => GetIntVariable(fsm.Fsm, name);
        /// <summary>Returns existing <see cref="FsmInt"/> variable or creates and registers a new one.</summary>
        public static FsmInt GetIntVariable(Fsm fsm, string name) => FindIntVariable(fsm, name) ?? AddIntVariable(fsm, name);

        /// <summary>Returns existing <see cref="FsmBool"/> variable or creates and registers a new one.</summary>
        public static FsmBool GetBoolVariable(PlayMakerFSM fsm, string name) => GetBoolVariable(fsm.Fsm, name);
        /// <summary>Returns existing <see cref="FsmBool"/> variable or creates and registers a new one.</summary>
        public static FsmBool GetBoolVariable(Fsm fsm, string name) => FindBoolVariable(fsm, name) ?? AddBoolVariable(fsm, name);

        /// <summary>Returns existing <see cref="FsmString"/> variable or creates and registers a new one.</summary>
        public static FsmString GetStringVariable(PlayMakerFSM fsm, string name) => GetStringVariable(fsm.Fsm, name);
        /// <summary>Returns existing <see cref="FsmString"/> variable or creates and registers a new one.</summary>
        public static FsmString GetStringVariable(Fsm fsm, string name) => FindStringVariable(fsm, name) ?? AddStringVariable(fsm, name);

        /// <summary>Returns existing <see cref="FsmVector2"/> variable or creates and registers a new one.</summary>
        public static FsmVector2 GetVector2Variable(PlayMakerFSM fsm, string name) => GetVector2Variable(fsm.Fsm, name);
        /// <summary>Returns existing <see cref="FsmVector2"/> variable or creates and registers a new one.</summary>
        public static FsmVector2 GetVector2Variable(Fsm fsm, string name) => FindVector2Variable(fsm, name) ?? AddVector2Variable(fsm, name);

        /// <summary>Returns existing <see cref="FsmVector3"/> variable or creates and registers a new one.</summary>
        public static FsmVector3 GetVector3Variable(PlayMakerFSM fsm, string name) => GetVector3Variable(fsm.Fsm, name);
        /// <summary>Returns existing <see cref="FsmVector3"/> variable or creates and registers a new one.</summary>
        public static FsmVector3 GetVector3Variable(Fsm fsm, string name) => FindVector3Variable(fsm, name) ?? AddVector3Variable(fsm, name);

        /// <summary>Returns existing <see cref="FsmRect"/> variable or creates and registers a new one.</summary>
        public static FsmRect GetRectVariable(PlayMakerFSM fsm, string name) => GetRectVariable(fsm.Fsm, name);
        /// <summary>Returns existing <see cref="FsmRect"/> variable or creates and registers a new one.</summary>
        public static FsmRect GetRectVariable(Fsm fsm, string name) => FindRectVariable(fsm, name) ?? AddRectVariable(fsm, name);

        /// <summary>Returns existing <see cref="FsmQuaternion"/> variable or creates and registers a new one.</summary>
        public static FsmQuaternion GetQuaternionVariable(PlayMakerFSM fsm, string name) => GetQuaternionVariable(fsm.Fsm, name);
        /// <summary>Returns existing <see cref="FsmQuaternion"/> variable or creates and registers a new one.</summary>
        public static FsmQuaternion GetQuaternionVariable(Fsm fsm, string name) => FindQuaternionVariable(fsm, name) ?? AddQuaternionVariable(fsm, name);

        /// <summary>Returns existing <see cref="FsmColor"/> variable or creates and registers a new one.</summary>
        public static FsmColor GetColorVariable(PlayMakerFSM fsm, string name) => GetColorVariable(fsm.Fsm, name);
        /// <summary>Returns existing <see cref="FsmColor"/> variable or creates and registers a new one.</summary>
        public static FsmColor GetColorVariable(Fsm fsm, string name) => FindColorVariable(fsm, name) ?? AddColorVariable(fsm, name);

        /// <summary>Returns existing <see cref="FsmGameObject"/> variable or creates and registers a new one.</summary>
        public static FsmGameObject GetGameObjectVariable(PlayMakerFSM fsm, string name) => GetGameObjectVariable(fsm.Fsm, name);
        /// <summary>Returns existing <see cref="FsmGameObject"/> variable or creates and registers a new one.</summary>
        public static FsmGameObject GetGameObjectVariable(Fsm fsm, string name) => FindGameObjectVariable(fsm, name) ?? AddGameObjectVariable(fsm, name);

        /// <summary>Returns existing <see cref="FsmArray"/> variable or creates and registers a new one.</summary>
        public static FsmArray GetArrayVariable(PlayMakerFSM fsm, string name) => GetArrayVariable(fsm.Fsm, name);
        /// <summary>Returns existing <see cref="FsmArray"/> variable or creates and registers a new one.</summary>
        public static FsmArray GetArrayVariable(Fsm fsm, string name) => FindArrayVariable(fsm, name) ?? AddArrayVariable(fsm, name);

        /// <summary>Returns existing <see cref="FsmEnum"/> variable or creates and registers a new one.</summary>
        public static FsmEnum GetEnumVariable(PlayMakerFSM fsm, string name) => GetEnumVariable(fsm.Fsm, name);
        /// <summary>Returns existing <see cref="FsmEnum"/> variable or creates and registers a new one.</summary>
        public static FsmEnum GetEnumVariable(Fsm fsm, string name) => FindEnumVariable(fsm, name) ?? AddEnumVariable(fsm, name);

        /// <summary>Returns existing <see cref="FsmObject"/> variable or creates and registers a new one.</summary>
        public static FsmObject GetObjectVariable(PlayMakerFSM fsm, string name) => GetObjectVariable(fsm.Fsm, name);
        /// <summary>Returns existing <see cref="FsmObject"/> variable or creates and registers a new one.</summary>
        public static FsmObject GetObjectVariable(Fsm fsm, string name) => FindObjectVariable(fsm, name) ?? AddObjectVariable(fsm, name);

        /// <summary>Returns existing <see cref="FsmMaterial"/> variable or creates and registers a new one.</summary>
        public static FsmMaterial GetMaterialVariable(PlayMakerFSM fsm, string name) => GetMaterialVariable(fsm.Fsm, name);
        /// <summary>Returns existing <see cref="FsmMaterial"/> variable or creates and registers a new one.</summary>
        public static FsmMaterial GetMaterialVariable(Fsm fsm, string name) => FindMaterialVariable(fsm, name) ?? AddMaterialVariable(fsm, name);

        /// <summary>Returns existing <see cref="FsmTexture"/> variable or creates and registers a new one.</summary>
        public static FsmTexture GetTextureVariable(PlayMakerFSM fsm, string name) => GetTextureVariable(fsm.Fsm, name);
        /// <summary>Returns existing <see cref="FsmTexture"/> variable or creates and registers a new one.</summary>
        public static FsmTexture GetTextureVariable(Fsm fsm, string name) => FindTextureVariable(fsm, name) ?? AddTextureVariable(fsm, name);

        /// <summary>Instruments every state/action of <paramref name="fsm"/> with runtime <see cref="LogAction"/> traces.</summary>
        public static void MakeLog(PlayMakerFSM fsm, bool additionalLogging = false) => MakeLog(fsm.Fsm, additionalLogging);

        /// <summary>
        /// Walks every state of <paramref name="fsm"/> and inserts <see cref="LogAction"/> diagnostics (and optional
        /// FSM header log callbacks when <paramref name="additionalLogging"/> is true) before each existing action.
        /// </summary>
        public static void MakeLog(Fsm fsm, bool additionalLogging = false)
        {
            if (fsm == null) return;
            EnsureFsmLoaded(fsm);
            var states = fsm.States;
            if (states == null) return;
            for (int i = 0; i < states.Length; i++)
            {
                var st = states[i];
                if (st == null) continue;
                var acts = SilksongMobileAPI.PlayMakerHybridCLRBridge.GetStateActionsSafe(st);
                // Iterate backward so earlier insertion indices remain valid for preceding actions.
                for (int j = acts.Length - 1; j >= 0; j--)
                {
                    InsertAction(fsm, st.Name, new LogAction { Text = $"{j} - {acts[j]?.GetType().FullName}" }, j);
                    if (additionalLogging)
                    {
                        InsertMethod(fsm, st.Name, () => Log(fsm, fsm.GameObjectName), j + 1, false);
                    }
                }
            }
        }

        /// <summary>Logs the FSM name and owning GameObject name for <paramref name="fsm"/>.</summary>
        public static void Log(PlayMakerFSM fsm)
        {
            if (fsm == null) return;
            Log(fsm.Fsm, fsm.gameObject != null ? fsm.gameObject.name : "");
        }

        /// <summary>Logs the FSM name and <paramref name="gameObjectName"/> via <see cref="InternalLogger"/>.</summary>
        public static void Log(Fsm fsm, string gameObjectName)
        {
            if (fsm == null) return;
            Log($"FSM \"{fsm.Name}\" on \"{gameObjectName}\"");
        }

        /// <summary>Logs a formatted <c>[goName]:[fsmName]:[part] - msg</c> diagnostic line.</summary>
        public static void Log(string goName, string fsmName, string part, string msg)
        {
            Log(string.Concat("[", goName, "]:[", fsmName, "]:[", part, "]"), msg);
        }

        /// <summary>Logs a message prefixed with <c>[Core]:[FsmUtil]:[FsmUtil]</c>.</summary>
        public static void Log(string msg)
        {
            Log("[Core]:[FsmUtil]:[FsmUtil]", msg);
        }

        /// <summary>Forwards <paramref name="pre"/> and <paramref name="post"/> formatted as <c>pre - post</c> to <see cref="InternalLogger.Log"/>.</summary>
        public static void Log(string pre, string post)
        {
            InternalLogger.Log(pre + " - " + post);
        }
    }
}

// ==============================================================================
// Ported from Hollow Knight Mobile API (Hollow Knight.zip):
// 1. AotContractResolver & ShouldSerializeContractResolver & JsonRuntimeFix
// 2. Vector2Converter & Vector3Converter (Newtonsoft.Json Unity struct safety)
// 3. AndroidCrashReporter (Persistent Crash.log + threaded Unity log & UnhandledException capture)
// 4. Modding.ReflectionHelper, Modding.CanvasUtil, Modding.KeybindUtil
// ==============================================================================
namespace Modding.Patches
{
    /// <summary>
    /// Newtonsoft.Json contract resolver shim using <see cref="Newtonsoft.Json.Serialization.ReflectionValueProvider"/>
    /// instead of dynamic IL/expression-tree member providers unsupported under IL2CPP AOT.
    /// </summary>
    public class AotContractResolver : Newtonsoft.Json.Serialization.DefaultContractResolver
    {
        /// <summary>Shared singleton resolver instance.</summary>
        public static readonly AotContractResolver Instance = new AotContractResolver();

        /// <summary>Creates an AOT-safe reflection-backed member value provider.</summary>
        protected override Newtonsoft.Json.Serialization.IValueProvider CreateMemberValueProvider(System.Reflection.MemberInfo member)
        {
            return new Newtonsoft.Json.Serialization.ReflectionValueProvider(member);
        }
    }

    /// <summary>
    /// Contract resolver extending <see cref="AotContractResolver"/> to ignore members declared in
    /// <c>UnityEngine*</c> assemblies so serialization avoids native Unity object cycles/crashes.
    /// </summary>
    public class ShouldSerializeContractResolver : AotContractResolver
    {
        /// <summary>Shared singleton resolver instance.</summary>
        public static new readonly ShouldSerializeContractResolver Instance = new ShouldSerializeContractResolver();

        /// <summary>
        /// Builds the JSON property metadata and marks any member declared in a <c>UnityEngine*</c> assembly as ignored.
        /// </summary>
        protected override Newtonsoft.Json.Serialization.JsonProperty CreateProperty(
            System.Reflection.MemberInfo member,
            Newtonsoft.Json.MemberSerialization memberSerialization)
        {
            Newtonsoft.Json.Serialization.JsonProperty prop = base.CreateProperty(member, memberSerialization);
            // Skip UnityEngine-declared members (native pointers, cyclic transforms, etc.).
            if (member?.DeclaringType?.Assembly?.FullName != null &&
                member.DeclaringType.Assembly.FullName.StartsWith("UnityEngine", System.StringComparison.Ordinal))
            {
                prop.Ignored = true;
            }
            return prop;
        }
    }

    /// <summary>
    /// One-time runtime configurator installing AOT-safe <see cref="Newtonsoft.Json.JsonConvert.DefaultSettings"/>.
    /// </summary>
    public static class JsonRuntimeFix
    {
        private static bool _applied;

        /// <summary>
        /// Configures <c>JsonConvert.DefaultSettings</c> once with <see cref="ShouldSerializeContractResolver"/>,
        /// safe type-name handling, and Unity <see cref="Modding.Converters.Vector2Converter"/>/<see cref="Modding.Converters.Vector3Converter"/>.
        /// </summary>
        public static void ApplyAotDefaults()
        {
            if (_applied) return;
            _applied = true;
            try
            {
                Newtonsoft.Json.JsonConvert.DefaultSettings = () =>
                {
                    var settings = new Newtonsoft.Json.JsonSerializerSettings
                    {
                        ContractResolver = ShouldSerializeContractResolver.Instance,
                        TypeNameHandling = Newtonsoft.Json.TypeNameHandling.None,
                        Formatting = Newtonsoft.Json.Formatting.Indented,
                        NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore,
                        MissingMemberHandling = Newtonsoft.Json.MissingMemberHandling.Ignore
                    };
                    settings.Converters.Add(new Modding.Converters.Vector2Converter());
                    settings.Converters.Add(new Modding.Converters.Vector3Converter());
                    return settings;
                };
                SilksongMobileAPI.SilksongMobileAPIPlugin.LogDiagnosticInfo(
                    "[JsonRuntimeFix] Applied Hollow Knight Mobile API Newtonsoft.Json AOT defaults (ReflectionValueProvider + Vector2/Vector3 converters).");
            }
            catch (System.Exception ex)
            {
                SilksongMobileAPI.SilksongMobileAPIPlugin.LogApiCatch("JsonRuntimeFix", "ApplyAotDefaults", ex);
            }
        }
    }
}

// ============================================================================
// Modding.Converters: HK Modding API Newtonsoft.Json converter shims
// ============================================================================
namespace Modding.Converters
{
    /// <summary>
    /// Base typed <see cref="Newtonsoft.Json.JsonConverter"/> shim buffering JSON object properties into a
    /// case-insensitive dictionary before delegating to <see cref="ReadJson(System.Collections.Generic.Dictionary{string, object}, object)"/>.
    /// </summary>
    public abstract class JsonConverter<TClass> : Newtonsoft.Json.JsonConverter
    {
        /// <summary>Returns true when <paramref name="objectType"/> exactly matches <typeparamref name="TClass"/>.</summary>
        public override bool CanConvert(System.Type objectType)
        {
            return typeof(TClass) == objectType;
        }

        /// <summary>
        /// Reads key/value property pairs from a JSON object token stream into a dictionary for subclass deserialization,
        /// or delegates to <paramref name="serializer"/> if <paramref name="objectType"/> differs.
        /// </summary>
        public override object ReadJson(
            Newtonsoft.Json.JsonReader reader,
            System.Type objectType,
            object existingValue,
            Newtonsoft.Json.JsonSerializer serializer)
        {
            if (typeof(TClass) == objectType)
            {
                var token = new System.Collections.Generic.Dictionary<string, object>(System.StringComparer.OrdinalIgnoreCase);
                reader.Read();
                while (reader.TokenType == Newtonsoft.Json.JsonToken.PropertyName)
                {
                    string name = (string)reader.Value;
                    reader.Read();
                    token[name] = reader.Value;
                    reader.Read();
                }
                return ReadJson(token, existingValue);
            }
            return serializer.Deserialize(reader);
        }

        /// <summary>Writes enclosing JSON object braces around the subclass <see cref="WriteJson(Newtonsoft.Json.JsonWriter, TClass)"/> output.</summary>
        public override void WriteJson(
            Newtonsoft.Json.JsonWriter writer,
            object value,
            Newtonsoft.Json.JsonSerializer serializer)
        {
            writer.WriteStartObject();
            WriteJson(writer, (TClass)value);
            writer.WriteEndObject();
        }

        /// <summary>Reconstructs <typeparamref name="TClass"/> from parsed property values.</summary>
        public abstract TClass ReadJson(System.Collections.Generic.Dictionary<string, object> token, object existingValue);
        /// <summary>Serializes <paramref name="value"/> fields inside an open JSON object.</summary>
        public abstract void WriteJson(Newtonsoft.Json.JsonWriter writer, TClass value);
    }

    /// <summary>
    /// Safe <see cref="UnityEngine.Vector2"/> JSON converter avoiding Unity's cyclic <c>normalized</c>/<c>magnitude</c> properties.
    /// </summary>
    public class Vector2Converter : JsonConverter<UnityEngine.Vector2>
    {
        /// <summary>Deserializes <c>x</c> and <c>y</c> floats (defaulting to 0) into a <see cref="UnityEngine.Vector2"/>.</summary>
        public override UnityEngine.Vector2 ReadJson(System.Collections.Generic.Dictionary<string, object> token, object existingValue)
        {
            float x = token.TryGetValue("x", out var xv) && xv != null ? System.Convert.ToSingle(xv) : 0f;
            float y = token.TryGetValue("y", out var yv) && yv != null ? System.Convert.ToSingle(yv) : 0f;
            return new UnityEngine.Vector2(x, y);
        }

        /// <summary>Serializes <c>x</c> and <c>y</c> components of <paramref name="value"/>.</summary>
        public override void WriteJson(Newtonsoft.Json.JsonWriter writer, UnityEngine.Vector2 value)
        {
            writer.WritePropertyName("x");
            writer.WriteValue(value.x);
            writer.WritePropertyName("y");
            writer.WriteValue(value.y);
        }
    }

    /// <summary>
    /// Safe <see cref="UnityEngine.Vector3"/> JSON converter avoiding Unity's cyclic vector properties.
    /// </summary>
    public class Vector3Converter : JsonConverter<UnityEngine.Vector3>
    {
        /// <summary>Deserializes <c>x</c>, <c>y</c>, and <c>z</c> floats (defaulting to 0) into a <see cref="UnityEngine.Vector3"/>.</summary>
        public override UnityEngine.Vector3 ReadJson(System.Collections.Generic.Dictionary<string, object> token, object existingValue)
        {
            float x = token.TryGetValue("x", out var xv) && xv != null ? System.Convert.ToSingle(xv) : 0f;
            float y = token.TryGetValue("y", out var yv) && yv != null ? System.Convert.ToSingle(yv) : 0f;
            float z = token.TryGetValue("z", out var zv) && zv != null ? System.Convert.ToSingle(zv) : 0f;
            return new UnityEngine.Vector3(x, y, z);
        }

        /// <summary>Serializes <c>x</c>, <c>y</c>, and <c>z</c> components of <paramref name="value"/>.</summary>
        public override void WriteJson(Newtonsoft.Json.JsonWriter writer, UnityEngine.Vector3 value)
        {
            writer.WritePropertyName("x");
            writer.WriteValue(value.x);
            writer.WritePropertyName("y");
            writer.WriteValue(value.y);
            writer.WritePropertyName("z");
            writer.WriteValue(value.z);
        }
    }
}

// ============================================================================
// Modding: Android crash capture, HK Modding ReflectionHelper, HybridCLR & PlayMaker helpers
// ============================================================================
namespace Modding
{
    /// <summary>
    /// Installs IL2CPP-safe crash/logcat capture and routes Unity error/exception logs to IRIS's diagnostic log.
    /// </summary>
    public static class AndroidCrashReporter
    {
        // Atomic guard (0 = uninstalled, 1 = installed) ensuring single initialization.
        private static int _installed;
        /// <summary>Gets the destination log path (<see cref="SilksongMobileAPI.SilksongMobileAPIPlugin.DiagnosticLogPath"/>).</summary>
        public static string CrashLogPath => SilksongMobileAPI.SilksongMobileAPIPlugin.DiagnosticLogPath;

        /// <summary>
        /// Removes legacy <c>Crash.log</c> files, installs native crash/logcat capture, and reflectively
        /// hooks <c>Application.logMessageReceivedThreaded</c>.
        /// </summary>
        public static void Initialize()
        {
            if (System.Threading.Interlocked.Exchange(ref _installed, 1) != 0)
                return;

            try
            {
                // Clean up any old standalone Crash.log so only LogOutput.log and ModLog.log exist
                string persDir = UnityEngine.Application.persistentDataPath;
                if (!string.IsNullOrEmpty(persDir))
                {
                    string oldCrash = System.IO.Path.Combine(persDir, "Crash.log");
                    if (System.IO.File.Exists(oldCrash)) { try { System.IO.File.Delete(oldCrash); } catch { } }
                }
                if (!string.IsNullOrEmpty(BepInEx.Paths.BepInExRootPath))
                {
                    string oldCrash2 = System.IO.Path.Combine(BepInEx.Paths.BepInExRootPath, "Crash.log");
                    if (System.IO.File.Exists(oldCrash2)) { try { System.IO.File.Delete(oldCrash2); } catch { } }
                }

                // Do not emit direct CIL calls to Application.logMessageReceivedThreaded or
                // AppDomain.CurrentDomain.UnhandledException because Unity 6000 Android IL2CPP strips
                // unreferenced event accessors, causing HybridCLR HiTransform::Transform to throw
                // MissingMethodException when compiling Initialize().
                SilksongMobileAPI.SilksongMobileAPIPlugin.InstallCrashAndLogcatCapture();
                try
                {
                    // Subscribe via reflection so stripped event add accessors fail gracefully without breaking JIT/interpreter compilation.
                    var threadedEvt = typeof(UnityEngine.Application).GetEvent(
                        "logMessageReceivedThreaded",
                        System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                    var addMethod = threadedEvt?.GetAddMethod();
                    if (addMethod != null)
                    {
                        var cb = new UnityEngine.Application.LogCallback(HandleUnityLog);
                        addMethod.Invoke(null, new object[] { cb });
                    }
                }
                catch { }

                SilksongMobileAPI.SilksongMobileAPIPlugin.LogDiagnosticInfo(
                    "[AndroidCrashReporter] Installed IL2CPP-safe Unity log & crash capture hooks -> routed to ModLog.log");
            }
            catch (System.Exception ex)
            {
                SilksongMobileAPI.SilksongMobileAPIPlugin.LogApiCatch("AndroidCrashReporter", "Initialize", ex);
            }
        }

        /// <summary>
        /// Filters out noisy benign Unity/tk2d/PlayMaker/crest log messages and forwards genuine
        /// errors, exceptions, and asserts to <see cref="SilksongMobileAPI.SilksongMobileAPIPlugin.RecordCrashOrThreadedError"/>.
        /// </summary>
        private static void HandleUnityLog(string message, string stackTrace, UnityEngine.LogType type)
        {
            if (type != UnityEngine.LogType.Error &&
                type != UnityEngine.LogType.Exception &&
                type != UnityEngine.LogType.Assert)
                return;
            if (string.IsNullOrEmpty(message)) return;
            // Main-thread Unity errors/exceptions are already captured by SilksongMobileAPIPlugin.OnUnityLogMessageReceived;
            // skip them here to avoid duplicate string formatting, lock contention, and ModLog.log bloat.
            int mainTid = SilksongMobileAPI.SilksongMobileAPIPlugin.MainThreadId;
            if (mainTid > 0 && System.Threading.Thread.CurrentThread.ManagedThreadId == mainTid)
                return;
            // Suppress high-frequency benign engine/game warnings that otherwise flood ModLog.log.
            if (message.IndexOf("Cannot set the parent of the GameObject", System.StringComparison.Ordinal) >= 0 ||
                message.IndexOf("Sprite not found attached to tk2dSpriteAnimator", System.StringComparison.Ordinal) >= 0 ||
                message.IndexOf("get_fsm: Fsm not initialized", System.StringComparison.Ordinal) >= 0 ||
                message.IndexOf("Could not parse crest id ", System.StringComparison.Ordinal) >= 0 ||
                message.IndexOf("Could not load crest ", System.StringComparison.Ordinal) >= 0)
                return;

            SilksongMobileAPI.SilksongMobileAPIPlugin.RecordCrashOrThreadedError(
                type == UnityEngine.LogType.Exception ? "UNITY_EXCEPTION" : "UNITY_ERROR",
                message,
                stackTrace);
        }

        /// <summary>Records an explicit crash reporter message line into the diagnostic log.</summary>
        public static void Write(string line)
        {
            SilksongMobileAPI.SilksongMobileAPIPlugin.RecordCrashOrThreadedError("CRASH_REPORTER", line, null);
        }
    }

    /// <summary>
    /// Cached reflection accessor shim matching Hollow Knight's <c>Modding.ReflectionHelper</c>,
    /// caching <see cref="System.Reflection.FieldInfo"/>, <see cref="System.Reflection.PropertyInfo"/>,
    /// <see cref="System.Reflection.MethodInfo"/>, and typed getter/setter delegates for IL2CPP/HybridCLR safety.
    /// </summary>
    public static class ReflectionHelper
    {
        // Thread-safe per-type member metadata and delegate caches.
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<System.Type, System.Collections.Concurrent.ConcurrentDictionary<string, System.Reflection.FieldInfo>> Fields =
            new System.Collections.Concurrent.ConcurrentDictionary<System.Type, System.Collections.Concurrent.ConcurrentDictionary<string, System.Reflection.FieldInfo>>();
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<System.Reflection.FieldInfo, System.Delegate> FieldGetters =
            new System.Collections.Concurrent.ConcurrentDictionary<System.Reflection.FieldInfo, System.Delegate>();
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<System.Reflection.FieldInfo, System.Delegate> FieldSetters =
            new System.Collections.Concurrent.ConcurrentDictionary<System.Reflection.FieldInfo, System.Delegate>();

        private static readonly System.Collections.Concurrent.ConcurrentDictionary<System.Type, System.Collections.Concurrent.ConcurrentDictionary<string, System.Reflection.PropertyInfo>> Properties =
            new System.Collections.Concurrent.ConcurrentDictionary<System.Type, System.Collections.Concurrent.ConcurrentDictionary<string, System.Reflection.PropertyInfo>>();
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<System.Reflection.PropertyInfo, System.Delegate> PropertyGetters =
            new System.Collections.Concurrent.ConcurrentDictionary<System.Reflection.PropertyInfo, System.Delegate>();
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<System.Reflection.PropertyInfo, System.Delegate> PropertySetters =
            new System.Collections.Concurrent.ConcurrentDictionary<System.Reflection.PropertyInfo, System.Delegate>();

        private static readonly System.Collections.Concurrent.ConcurrentDictionary<System.Type, System.Collections.Concurrent.ConcurrentDictionary<string, System.Reflection.MethodInfo>> Methods =
            new System.Collections.Concurrent.ConcurrentDictionary<System.Type, System.Collections.Concurrent.ConcurrentDictionary<string, System.Reflection.MethodInfo>>();

        private static bool _preloaded;

        private const System.Reflection.BindingFlags AllFlags =
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic |
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static;

        /// <summary>Eagerly populates the field lookup cache for type <typeparamref name="T"/>.</summary>
        private static void CacheFields<T>()
        {
            System.Type t = typeof(T);
            var map = Fields.GetOrAdd(t, _ => new System.Collections.Concurrent.ConcurrentDictionary<string, System.Reflection.FieldInfo>(System.StringComparer.Ordinal));
            foreach (var f in t.GetFields(AllFlags))
            {
                if (f != null) map[f.Name] = f;
            }
        }

        /// <summary>
        /// Sequentially warms field caches for core game types (<see cref="PlayerData"/>, <see cref="HeroController"/>,
        /// <see cref="HeroControllerStates"/>, <see cref="GameManager"/>, <see cref="UIManager"/>, <see cref="HealthManager"/>).
        /// </summary>
        public static void PreloadCommonTypes()
        {
            if (_preloaded) return;
            _preloaded = true;
            // Sequential preloading: System.Threading.Tasks.Parallel::Invoke is stripped in Silksong Android IL2CPP!
            try { CacheFields<PlayerData>(); } catch { }
            try { CacheFields<HeroController>(); } catch { }
            try { CacheFields<HeroControllerStates>(); } catch { }
            try { CacheFields<GameManager>(); } catch { }
            try { CacheFields<UIManager>(); } catch { }
            try { CacheFields<HealthManager>(); } catch { }
        }

        /// <summary>Gets and caches a <see cref="System.Reflection.FieldInfo"/> by name on <paramref name="t"/> using <see cref="AllFlags"/>.</summary>
        public static System.Reflection.FieldInfo GetFieldInfo(System.Type t, string name, bool instance = true)
        {
            if (t == null || string.IsNullOrEmpty(name)) return null;
            var map = Fields.GetOrAdd(t, _ => new System.Collections.Concurrent.ConcurrentDictionary<string, System.Reflection.FieldInfo>(System.StringComparer.Ordinal));
            return map.GetOrAdd(name, n => t.GetField(n, AllFlags));
        }

        /// <summary>Gets and caches a <see cref="System.Reflection.PropertyInfo"/> by name on <paramref name="t"/> using <see cref="AllFlags"/>.</summary>
        public static System.Reflection.PropertyInfo GetPropertyInfo(System.Type t, string name, bool instance = true)
        {
            if (t == null || string.IsNullOrEmpty(name)) return null;
            var map = Properties.GetOrAdd(t, _ => new System.Collections.Concurrent.ConcurrentDictionary<string, System.Reflection.PropertyInfo>(System.StringComparer.Ordinal));
            return map.GetOrAdd(name, n => t.GetProperty(n, AllFlags));
        }

        /// <summary>Gets and caches a <see cref="System.Reflection.MethodInfo"/> by name on <paramref name="t"/> using <see cref="AllFlags"/>.</summary>
        public static System.Reflection.MethodInfo GetMethodInfo(System.Type t, string name, bool instance = true)
        {
            if (t == null || string.IsNullOrEmpty(name)) return null;
            var map = Methods.GetOrAdd(t, _ => new System.Collections.Concurrent.ConcurrentDictionary<string, System.Reflection.MethodInfo>(System.StringComparer.Ordinal));
            return map.GetOrAdd(name, n => t.GetMethod(n, AllFlags));
        }

        /// <summary>Gets or creates a cached instance field getter delegate wrapping <see cref="System.Reflection.FieldInfo.GetValue"/>.</summary>
        private static System.Delegate GetInstanceFieldGetter<TType, TField>(System.Reflection.FieldInfo fi)
        {
            return FieldGetters.GetOrAdd(fi, f => new System.Func<TType, TField>(obj => (TField)SilksongMobileAPI.HarmonyBridge.FieldGetValueSafe(f, obj)));
        }

        /// <summary>Gets or creates a cached static field getter delegate wrapping <see cref="System.Reflection.FieldInfo.GetValue"/>.</summary>
        private static System.Delegate GetStaticFieldGetter<TField>(System.Reflection.FieldInfo fi)
        {
            return FieldGetters.GetOrAdd(fi, f => new System.Func<TField>(() => (TField)SilksongMobileAPI.HarmonyBridge.FieldGetValueSafe(f, null)));
        }

        /// <summary>Gets or creates a cached instance field setter delegate wrapping <see cref="System.Reflection.FieldInfo.SetValue"/>.</summary>
        private static System.Delegate GetInstanceFieldSetter<TType, TField>(System.Reflection.FieldInfo fi)
        {
            return FieldSetters.GetOrAdd(fi, f => new System.Action<TType, TField>((obj, val) => SilksongMobileAPI.HarmonyBridge.FieldSetValueSafe(f, obj, val)));
        }

        /// <summary>Gets or creates a cached static field setter delegate wrapping <see cref="System.Reflection.FieldInfo.SetValue"/>.</summary>
        private static System.Delegate GetStaticFieldSetter<TField>(System.Reflection.FieldInfo fi)
        {
            return FieldSetters.GetOrAdd(fi, f => new System.Action<TField>(val => SilksongMobileAPI.HarmonyBridge.FieldSetValueSafe(f, null, val)));
        }

        /// <summary>Reads instance field <paramref name="name"/> typed as <typeparamref name="TField"/> and casts to <typeparamref name="TCast"/>, returning <paramref name="default"/> if not found.</summary>
        public static TCast GetField<TObject, TField, TCast>(TObject obj, string name, TCast @default = default)
        {
            var fi = GetFieldInfo(typeof(TObject), name, true);
            return fi == null ? @default : (TCast)(object)((System.Func<TObject, TField>)GetInstanceFieldGetter<TObject, TField>(fi))(obj);
        }

        /// <summary>Reads instance field <paramref name="name"/> on <paramref name="obj"/>, returning <c>default(TField)</c> if not found.</summary>
        public static TField GetField<TObject, TField>(TObject obj, string name)
        {
            var fi = GetFieldInfo(typeof(TObject), name, true);
            return fi != null ? ((System.Func<TObject, TField>)GetInstanceFieldGetter<TObject, TField>(fi))(obj) : default;
        }

        /// <summary>Reads static field <paramref name="name"/> on <typeparamref name="TType"/>, returning <c>default(TField)</c> if not found.</summary>
        public static TField GetField<TType, TField>(string name)
        {
            var fi = GetFieldInfo(typeof(TType), name, false);
            return fi != null ? ((System.Func<TField>)GetStaticFieldGetter<TField>(fi))() : default;
        }

        /// <summary>Reads static field <paramref name="name"/> on runtime <paramref name="type"/>, returning <c>default(TField)</c> if not found.</summary>
        public static TField GetField<TField>(System.Type type, string name)
        {
            var fi = GetFieldInfo(type, name, false);
            return fi != null ? ((System.Func<TField>)GetStaticFieldGetter<TField>(fi))() : default;
        }

        /// <summary>Sets instance field <paramref name="name"/> on <paramref name="obj"/> if present (silently ignoring missing fields).</summary>
        public static void SetFieldSafe<TObject, TField>(TObject obj, string name, TField value)
        {
            var fi = GetFieldInfo(typeof(TObject), name, true);
            if (fi != null) ((System.Action<TObject, TField>)GetInstanceFieldSetter<TObject, TField>(fi))(obj, value);
        }

        /// <summary>Sets instance field <paramref name="name"/> on <paramref name="obj"/> if present.</summary>
        public static void SetField<TObject, TField>(TObject obj, string name, TField value)
        {
            var fi = GetFieldInfo(typeof(TObject), name, true);
            if (fi != null) ((System.Action<TObject, TField>)GetInstanceFieldSetter<TObject, TField>(fi))(obj, value);
        }

        /// <summary>Sets static field <paramref name="name"/> on <typeparamref name="TType"/> if present.</summary>
        public static void SetField<TType, TField>(string name, TField value)
        {
            var fi = GetFieldInfo(typeof(TType), name, false);
            if (fi != null) ((System.Action<TField>)GetStaticFieldSetter<TField>(fi))(value);
        }

        /// <summary>Sets static field <paramref name="name"/> on runtime <paramref name="type"/> if present.</summary>
        public static void SetField<TField>(System.Type type, string name, TField value)
        {
            var fi = GetFieldInfo(type, name, false);
            if (fi != null) ((System.Action<TField>)GetStaticFieldSetter<TField>(fi))(value);
        }

        /// <summary>
        /// Reads instance property <paramref name="name"/> via a cached open delegate when possible,
        /// falling back to <see cref="System.Reflection.PropertyInfo.GetValue(object, object[])"/>.
        /// </summary>
        public static TProp GetProperty<TObject, TProp>(TObject obj, string name)
        {
            var pi = GetPropertyInfo(typeof(TObject), name, true);
            if (pi == null) return default;
            var del = (System.Func<TObject, TProp>)PropertyGetters.GetOrAdd(pi, p =>
            {
                try
                {
                    // Prefer a direct open-instance delegate over reflection Invoke when IL2CPP signature matches.
                    var getter = p.GetGetMethod(true);
                    if (getter != null)
                    {
                        var d = System.Delegate.CreateDelegate(typeof(System.Func<TObject, TProp>), null, getter, false);
                        if (d != null) return d;
                    }
                }
                catch { }
                return new System.Func<TObject, TProp>(o => (TProp)p.GetValue(o, null));
            });
            return del(obj);
        }

        /// <summary>
        /// Writes instance property <paramref name="name"/> via a cached open delegate when possible,
        /// falling back to <see cref="System.Reflection.PropertyInfo.SetValue(object, object, object[])"/>.
        /// </summary>
        public static void SetProperty<TObject, TProp>(TObject obj, string name, TProp value)
        {
            var pi = GetPropertyInfo(typeof(TObject), name, true);
            if (pi == null) return;
            var del = (System.Action<TObject, TProp>)PropertySetters.GetOrAdd(pi, p =>
            {
                try
                {
                    var setter = p.GetSetMethod(true);
                    if (setter != null)
                    {
                        var d = System.Delegate.CreateDelegate(typeof(System.Action<TObject, TProp>), null, setter, false);
                        if (d != null) return d;
                    }
                }
                catch { }
                return new System.Action<TObject, TProp>((o, v) => p.SetValue(o, v, null));
            });
            del(obj, value);
        }

        /// <summary>Invokes method <paramref name="name"/> on <paramref name="obj"/> via cached <see cref="GetMethodInfo"/> lookup.</summary>
        public static object CallMethod<TObject>(TObject obj, string name, params object[] args)
        {
            var mi = GetMethodInfo(typeof(TObject), name, true);
            return mi?.Invoke(obj, args);
        }
    }

    // Ported from Hollow Knight Mobile API (API.zip): HybridCLR stack sizing + PlayMaker2D FSM Preprocessing
    public static class HybridCLRRuntimeTuner
    {
        private static bool _tuned;

        /// <summary>
        /// Reflectively locates <c>HybridCLR.RuntimeApi</c> and increases object stack size to 131,072
        /// and frame stack size to 32,768 once per process.
        /// </summary>
        public static void TuneInterpreterStacks()
        {
            if (_tuned) return;
            _tuned = true;
            try
            {
                System.Type runtimeApiType = null;
                foreach (var asm in SilksongMobileAPI.HarmonyBridge.GetCachedLoadedAssemblies())
                {
                    if (asm == null) continue;
                    runtimeApiType = asm.GetType("HybridCLR.RuntimeApi", false);
                    if (runtimeApiType != null) break;
                }
                if (runtimeApiType != null)
                {
                    const System.Reflection.BindingFlags S = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
                    var setObjStack = runtimeApiType.GetMethod("SetInterpreterThreadObjectStackSize", S);
                    var setFrameStack = runtimeApiType.GetMethod("SetInterpreterThreadFrameStackSize", S);
                    setObjStack?.Invoke(null, new object[] { 1024 * 128 });
                    setFrameStack?.Invoke(null, new object[] { 1024 * 32 });
                    SilksongMobileAPI.SilksongMobileAPIPlugin.LogDiagnosticInfo(
                        "[HKMobileAPI.HybridCLRInitializer] Tuned HybridCLR interpreter thread stacks (ObjectStack=131072, FrameStack=32768).");
                }
            }
            catch { }
        }
    }

    /// <summary>
    /// Deduplicating helper that calls <see cref="PlayMakerFSM.Preprocess"/> on mod-loaded FSM prefabs
    /// so custom state machines initialize cleanly before instantiation.
    /// </summary>
    public static class PlayMakerPrefabPreprocessor
    {
        // Tracks Unity instance IDs already preprocessed to keep calls idempotent.
        private static readonly System.Collections.Generic.HashSet<int> _processedFsmIds = new System.Collections.Generic.HashSet<int>();

        /// <summary>Preprocesses all <see cref="PlayMakerFSM"/> components under <paramref name="root"/> (including inactive children) once each.</summary>
        public static int PreprocessGameObjectFsms(UnityEngine.GameObject root)
        {
            if (root == null) return 0;
            int count = 0;
            try
            {
                var fsms = root.GetComponentsInChildren<PlayMakerFSM>(true);
                if (fsms == null) return 0;
                for (int i = 0; i < fsms.Length; i++)
                {
                    var fsm = fsms[i];
                    if (fsm == null) continue;
                    int id = fsm.GetInstanceID();
                    if (!_processedFsmIds.Add(id)) continue;
                    try
                    {
                        fsm.Preprocess();
                        count++;
                    }
                    catch { }
                }
            }
            catch { }
            return count;
        }

        /// <summary>
        /// Scans <see cref="UnityEngine.Resources.FindObjectsOfTypeAll{PlayMakerFSM}"/> and preprocesses
        /// unloaded/DontDestroyOnLoad prefab FSM templates while skipping active loaded-scene FSMs.
        /// </summary>
        public static int PreprocessAllModPrefabFsms()
        {
            int count = 0;
            try
            {
                var fsms = UnityEngine.Resources.FindObjectsOfTypeAll<PlayMakerFSM>();
                if (fsms == null) return 0;
                for (int i = 0; i < fsms.Length; i++)
                {
                    var fsm = fsms[i];
                    if (fsm == null || fsm.gameObject == null) continue;
                    var sc = fsm.gameObject.scene;
                    if (sc.IsValid() && sc.isLoaded) continue; // Only preprocess unloaded/DontDestroyOnLoad prefab templates
                    int id = fsm.GetInstanceID();
                    if (!_processedFsmIds.Add(id)) continue;
                    try
                    {
                        fsm.Preprocess();
                        count++;
                    }
                    catch { }
                }
            }
            catch { }
            return count;
        }
    }
}

// ============================================================================
// Miscellaneous engine/library polyfills & stubs (CodeAnalysis, Mathematics, FX, NAudio)
// ============================================================================
namespace System.Diagnostics.CodeAnalysis
{
    /// <summary>Polyfill nullable-analysis attribute indicating a parameter may be null when returning <see cref="ReturnValue"/>.</summary>
    [AttributeUsage(AttributeTargets.Parameter, Inherited = false)]
    public sealed class MaybeNullWhenAttribute : Attribute
    {
        /// <summary>Gets the boolean return condition under which the parameter may be null.</summary>
        public bool ReturnValue { get; }
        /// <summary>Initializes the attribute with its return-value condition.</summary>
        public MaybeNullWhenAttribute(bool returnValue) { ReturnValue = returnValue; }
    }
}

namespace Unity.Mathematics
{
    /// <summary>Minimal <c>Unity.Mathematics.math</c> scalar shim delegating to <see cref="Math"/> and <see cref="Mathf"/>.</summary>
    public static class math
    {
        /// <summary>Returns absolute value of integer <paramref name="x"/>.</summary>
        public static int abs(int x) => Math.Abs(x);
        /// <summary>Returns absolute value of float <paramref name="x"/>.</summary>
        public static float abs(float x) => Math.Abs(x);
        /// <summary>Returns absolute value of double <paramref name="x"/>.</summary>
        public static double abs(double x) => Math.Abs(x);
        /// <summary>Returns the minimum of two integers.</summary>
        public static int min(int a, int b) => Math.Min(a, b);
        /// <summary>Returns the minimum of two floats.</summary>
        public static float min(float a, float b) => Math.Min(a, b);
        /// <summary>Returns the maximum of two integers.</summary>
        public static int max(int a, int b) => Math.Max(a, b);
        /// <summary>Returns the maximum of two floats.</summary>
        public static float max(float a, float b) => Math.Max(a, b);
        /// <summary>Clamps float <paramref name="x"/> to [<paramref name="a"/>, <paramref name="b"/>].</summary>
        public static float clamp(float x, float a, float b) => Mathf.Clamp(x, a, b);
        /// <summary>Clamps integer <paramref name="x"/> to [<paramref name="a"/>, <paramref name="b"/>].</summary>
        public static int clamp(int x, int a, int b) => Mathf.Clamp(x, a, b);
    }
}

namespace UnityStandardAssets.ImageEffects
{
    /// <summary>Stub <see cref="MonoBehaviour"/> for legacy Unity Standard Assets <c>FastNoise</c> post-effect.</summary>
    public class FastNoise : MonoBehaviour
    {
        public float intensityMultiplier = 0.25f;
        public float generalIntensity = 0.5f;
        public float blackIntensity = 1f;
        public float whiteIntensity = 1f;
        public float midGrey = 0.2f;
        public bool monochrome = false;
        public FilterMode filterMode = FilterMode.Bilinear;
        /// <summary>Reports shader/resource checks as unavailable on mobile stub.</summary>
        public bool CheckResources() => false;
    }
}

namespace TeamCherry.NestedFadeGroup
{
    /// <summary>Stub component for Team Cherry's <c>NestedFadeGroupTimedFader</c>.</summary>
    public class NestedFadeGroupTimedFader : MonoBehaviour
    {
        /// <summary>Configured fade duration in seconds.</summary>
        public float fadeTime = 0.5f;
        /// <summary>No-op fade stub.</summary>
        public void FadeTo(float alpha, float duration) { }
    }
}

// ============================================================================
// HutongGames.PlayMaker.Actions: Missing Silksong PlayMaker action shims
// ============================================================================
namespace HutongGames.PlayMaker.Actions
{
    /// <summary>Stub PlayMaker action for <c>FadeNestedFadeGroup</c> that immediately triggers <see cref="finishEvent"/> and finishes.</summary>
    public class FadeNestedFadeGroup : FsmStateAction
    {
        public FsmOwnerDefault target;
        public FsmFloat targetAlpha = 1f;
        public FsmFloat fadeTime = 0.25f;
        public FsmEvent finishEvent;
        /// <summary>Resets action parameters to default values.</summary>
        public override void Reset()
        {
            target = null;
            targetAlpha = 1f;
            fadeTime = 0.25f;
            finishEvent = null;
        }
        /// <summary>Immediately dispatches <see cref="finishEvent"/> (if set) and marks the action finished.</summary>
        public override void OnEnter()
        {
            if (finishEvent != null && Fsm != null)
                Fsm.Event(finishEvent);
            Finish();
        }
    }

    /// <summary>Stub PlayMaker action for <c>FadeNestedFadeGroupV3</c> that immediately triggers <see cref="FinishEvent"/> and finishes.</summary>
    public class FadeNestedFadeGroupV3 : FsmStateAction
    {
        public FsmOwnerDefault Target;
        public FsmFloat TargetAlpha = 1f;
        public FsmFloat FadeTime = 0.25f;
        public FsmEvent FinishEvent;
        /// <summary>Resets action parameters to default values.</summary>
        public override void Reset()
        {
            Target = null;
            TargetAlpha = 1f;
            FadeTime = 0.25f;
            FinishEvent = null;
        }
        /// <summary>Immediately dispatches <see cref="FinishEvent"/> (if set) and marks the action finished.</summary>
        public override void OnEnter()
        {
            if (FinishEvent != null && Fsm != null)
                Fsm.Event(FinishEvent);
            Finish();
        }
    }
}

namespace NAudio.Wave
{
    /// <summary>Minimal wave stream interface shim matching <c>NAudio.Wave.IWaveProvider</c>.</summary>
    public interface IWaveProvider
    {
        /// <summary>Reads PCM bytes into <paramref name="buffer"/>.</summary>
        int Read(byte[] buffer, int offset, int count);
    }

    /// <summary>Unsupported Windows MediaFoundation reader stub throwing <see cref="NotSupportedException"/> on Android.</summary>
    public class MediaFoundationReader : IDisposable, IWaveProvider
    {
        /// <summary>Throws <see cref="NotSupportedException"/> because Windows MediaFoundation is unavailable on Android.</summary>
        public MediaFoundationReader(string file)
        {
            throw new NotSupportedException("Windows MediaFoundation is not used on Android; use .ogg/.wav/.mp3 tracks.");
        }
        /// <summary>Stub read returning 0 bytes.</summary>
        public int Read(byte[] buffer, int offset, int count) => 0;
        /// <summary>No-op disposal stub.</summary>
        public void Dispose() { }
    }

    /// <summary>Unsupported Windows MediaFoundation MP3 encoder stub throwing <see cref="NotSupportedException"/> on Android.</summary>
    public static class MediaFoundationEncoder
    {
        /// <summary>Throws <see cref="NotSupportedException"/> because Windows MediaFoundation is unavailable on Android.</summary>
        public static void EncodeToMp3(IWaveProvider inputProvider, string outputFile, int desiredBitRate = 192000)
        {
            throw new NotSupportedException("Windows MediaFoundation is not used on Android.");
        }
    }
}

// ============================================================================
// DanielSteginkUtils.Utilities & ExternalFiles: Reflection, constants, and asset loading shims
// ============================================================================
namespace DanielSteginkUtils.Utilities
{
    /// <summary>Reflection field get/set helpers shimming <c>DanielSteginkUtils.Utilities.ClassIntegrations</c>.</summary>
    public static class ClassIntegrations
    {
        /// <summary>Reads field <paramref name="fieldName"/> on <paramref name="instance"/> via <see cref="HarmonyLib.AccessTools.Field"/>.</summary>
        public static T GetField<T>(object instance, string fieldName, BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
        {
            if (instance == null || string.IsNullOrEmpty(fieldName)) return default;
            try
            {
                var f = HarmonyLib.AccessTools.Field(instance.GetType(), fieldName);
                if (f != null && SilksongMobileAPI.HarmonyBridge.FieldGetValueSafe(f, instance) is T val) return val;
            }
            catch { }
            return default;
        }

        /// <summary>Writes field <paramref name="fieldName"/> on <paramref name="instance"/> (or static target if <paramref name="instance"/> is a <see cref="Type"/>).</summary>
        public static void SetField<I>(I instance, string fieldName, object value, BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
        {
            if (instance == null || string.IsNullOrEmpty(fieldName)) return;
            try
            {
                var t = instance is Type typeObj ? typeObj : instance.GetType();
                var f = HarmonyLib.AccessTools.Field(t, fieldName);
                if (f != null)
                    SilksongMobileAPI.HarmonyBridge.FieldSetValueSafe(f, instance is Type ? null : (object)instance, value);
            }
            catch { }
        }
    }
}

// ============================================================================
// DanielSteginkUtils.Utilities: Unity GameObject/Component utility shims
// ============================================================================
namespace DanielSteginkUtils.Utilities
{
    /// <summary>Default gameplay scaling constants shimming <c>DanielSteginkUtils.Utilities.NotchCosts</c>.</summary>
    public static class NotchCosts
    {
        /// <summary>Returns nail damage bonus per notch (0.10).</summary>
        public static float NailDamagePerNotch() => 0.10f;
        /// <summary>Returns spell damage bonus per notch (0.15).</summary>
        public static float SpellDamagePerNotch() => 0.15f;
        /// <summary>Returns passive heal interval in seconds (30).</summary>
        public static float PassiveHealTime() => 30f;
        /// <summary>Returns passive silk regeneration interval in seconds (8).</summary>
        public static float PassiveSilkTime() => 8f;
    }
}

namespace DanielSteginkUtils.ExternalFiles
{
    /// <summary>Disk image loading shim for <c>DanielSteginkUtils.ExternalFiles.GetSprite</c>.</summary>
    public static class GetSprite
    {
        /// <summary>
        /// Loads an image file at <paramref name="filePath"/> into a centered <see cref="Sprite"/>,
        /// returning a 2x2 dummy sprite if the file is missing or decoding fails.
        /// </summary>
        public static Sprite GetLocalSprite(string filePath, float pixelsPerUnit = 100f)
        {
            try
            {
                if (!string.IsNullOrEmpty(filePath) && System.IO.File.Exists(filePath))
                {
                    byte[] bytes = System.IO.File.ReadAllBytes(filePath);
                    var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    if (UnityEngine.ImageConversion.LoadImage(tex, bytes))
                        return Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), pixelsPerUnit);
                }
            }
            catch { }
            var fallback = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            return Sprite.Create(fallback, new Rect(0f, 0f, 2f, 2f), new Vector2(0.5f, 0.5f), pixelsPerUnit);
        }
    }

    /// <summary>Embedded/stream WAV audio loading shim for <c>DanielSteginkUtils.ExternalFiles.GetAudioClip</c>.</summary>
    public static class GetAudioClip
    {
        /// <summary>
        /// Reads manifest resource <paramref name="resourceName"/> from <paramref name="asm"/> via <see cref="GetAudioClipFromStream"/>,
        /// falling back to a silent 4410-sample placeholder clip if missing or unparseable.
        /// </summary>
        public static AudioClip GetAudioClipFromAssembly(System.Reflection.Assembly asm, string resourceName, bool isCompressed = false)
        {
            if (asm == null || string.IsNullOrEmpty(resourceName)) return null;
            try
            {
                using (var s = asm.GetManifestResourceStream(resourceName))
                {
                    if (s != null) return GetAudioClipFromStream(s, resourceName, isCompressed);
                }
            }
            catch { }
            return AudioClip.Create(resourceName ?? "dsu_asm_clip", 4410, 1, 44100, false);
        }

        /// <summary>
        /// Copies <paramref name="stream"/> to memory and decodes WAV audio via
        /// <see cref="SilksongMobileAPI.AssetHelperBridge.TryParseWavBytesToAudioClip"/>, returning a silent placeholder on failure.
        /// </summary>
        public static AudioClip GetAudioClipFromStream(System.IO.Stream stream, string clipName, bool isCompressed = false)
        {
            if (stream == null) return null;
            try
            {
                using (var ms = new System.IO.MemoryStream())
                {
                    stream.CopyTo(ms);
                    var clip = SilksongMobileAPI.AssetHelperBridge.TryParseWavBytesToAudioClip(ms.ToArray(), clipName ?? "dsu_clip");
                    if (clip != null) return clip;
                }
            }
            catch { }
            return AudioClip.Create(clipName ?? "dsu_clip", 4410, 1, 44100, false);
        }
    }
}

// ============================================================================
// DanielSteginkUtils.Helpers: Needolin audio, enemy damage/query, and tool shims
// ============================================================================
namespace DanielSteginkUtils.Helpers
{
    /// <summary>
    /// Shims DanielSteginkUtils Needolin audio helpers by locating the hero's "Silk Specials" FSM
    /// and tracking a fallback default AudioClip reference.
    /// </summary>
    public static class Needolin
    {
        // Cached default clip assigned via SetNewDefaultClip or SetNewAudioClip.
        private static AudioClip _defaultClip;
        /// <summary>
        /// Looks up the "Silk Specials" PlayMakerFSM attached to <see cref="HeroController.instance"/>,
        /// returning null if the hero is unavailable or lookup fails.
        /// </summary>
        public static PlayMakerFSM NeedolinFsm
        {
            get
            {
                try
                {
                    if (HeroController.instance != null)
                        return FSMUtility.LocateMyFSM(HeroController.instance.gameObject, "Silk Specials");
                }
                catch { }
                return null;
            }
        }
        /// <summary>Gets the cached default Needolin AudioClip.</summary>
        public static AudioClip DefaultClip => _defaultClip;
        /// <summary>Stores a new default Needolin AudioClip reference.</summary>
        public static void SetNewDefaultClip(AudioClip clip) { _defaultClip = clip; }
        /// <summary>Updates the cached Needolin AudioClip if <paramref name="clip"/> is non-null (FSM/pitch parameters are ignored on mobile).</summary>
        public static void SetNewAudioClip(AudioClip clip, PlayMakerFSM fsm = null, bool resetPitch = true) { if (clip != null) _defaultClip = clip; }
        /// <summary>No-op shim for resetting the Needolin FSM audio clip on mobile.</summary>
        public static void ResetAudioClip(PlayMakerFSM fsm = null, bool useDefault = true, bool resetPitch = true) { }
    }

    /// <summary>
    /// Shims enemy damage helper calls by delegating directly to <see cref="HealthManager.ApplyExtraDamage"/>.
    /// </summary>
    public static class DamageEnemy
    {
        /// <summary>
        /// Deals positive damage to a living <paramref name="enemy"/> via <see cref="HealthManager.ApplyExtraDamage"/>;
        /// <paramref name="attackType"/> and <paramref name="ignoreInvincible"/> are accepted for signature compatibility.
        /// </summary>
        public static void DealDamage(HealthManager enemy, int damage, AttackTypes attackType = AttackTypes.Generic, bool ignoreInvincible = false)
        {
            if (enemy == null || enemy.isDead || damage <= 0) return;
            try { enemy.ApplyExtraDamage(damage); } catch { }
        }
    }

    /// <summary>
    /// Shims enemy discovery queries against active scene <see cref="HealthManager"/> instances.
    /// </summary>
    public static class GetEnemy
    {
        /// <summary>
        /// Returns all active, living <see cref="HealthManager"/> objects, filtered by distance to the hero
        /// whenever <paramref name="maxRange"/> is below 900.
        /// </summary>
        public static System.Collections.Generic.List<HealthManager> GetEnemies(float maxRange = 999f)
        {
            var list = new System.Collections.Generic.List<HealthManager>();
            try
            {
                var all = UnityEngine.Object.FindObjectsOfType<HealthManager>();
                var hc = HeroController.instance;
                for (int i = 0; i < all.Length; i++)
                {
                    var hm = all[i];
                    if (hm == null || hm.isDead || !hm.gameObject.activeInHierarchy) continue;
                    // Apply radial range check only when a finite range (< 900) is requested and hero exists.
                    if (hc != null && maxRange < 900f && Vector2.Distance(hc.transform.position, hm.transform.position) > maxRange)
                        continue;
                    list.Add(hm);
                }
            }
            catch { }
            return list;
        }
    }

    /// <summary>
    /// Shims equipped-tool queries using <see cref="ToolItemManager.GetAllTools"/>.
    /// </summary>
    public static class GetTools
    {
        /// <summary>
        /// Collects all non-null <see cref="ToolItem"/> entries currently marked as <c>IsEquipped</c>.
        /// </summary>
        public static System.Collections.Generic.List<ToolItem> GetEquippedTools()
        {
            var list = new System.Collections.Generic.List<ToolItem>();
            try
            {
                var all = ToolItemManager.GetAllTools();
                if (all != null)
                {
                    foreach (var t in all)
                    {
                        if (t != null && t.IsEquipped) list.Add(t);
                    }
                }
            }
            catch { }
            return list;
        }
    }
}

namespace DanielSteginkUtils.Utilities
{
    /// <summary>
    /// Provides component manipulation helpers shimming <c>DanielSteginkUtils.Utilities.Components</c>.
    /// </summary>
    public static class Components
    {
        /// <summary>Finds and destroys component <typeparamref name="T"/> on <paramref name="go"/> if present.</summary>
        public static void RemoveComponent<T>(GameObject go) where T : Component
        {
            if (go == null) return;
            var c = go.GetComponent<T>();
            if (c != null) UnityEngine.Object.Destroy(c);
        }
    }
}

// ============================================================================
// BepInExUtils.*: Source-generator attribute, logging, proxy, and extension shims
// ============================================================================
namespace BepInExUtils.Interfaces
{
    /// <summary>Marker interface shimming <c>BepInExUtils.Interfaces.IBepInUtils</c>.</summary>
    public interface IBepInUtils { }
}

namespace BepInExUtils.Attributes
{
    /// <summary>Attribute shim storing plugin GUID, display name, and version metadata for BepInExUtils.</summary>
    [AttributeUsage(AttributeTargets.Class)]
    public class BepInUtilsAttribute : Attribute
    {
        /// <summary>Gets the plugin GUID.</summary>
        public string GUID { get; }
        public string Name { get; }
        /// <summary>Gets the plugin version string.</summary>
        public string Version { get; }
        /// <summary>Initializes the BepInExUtils plugin metadata attribute.</summary>
        public BepInUtilsAttribute(string guid, string name, string version) { GUID = guid; Name = name; Version = version; }
    }

    /// <summary>Marker attribute shim indicating BepInExUtils generated access extensions.</summary>
    [AttributeUsage(AttributeTargets.Class)]
    public class AccessExtensionsAttribute : Attribute { }

    /// <summary>Compile-time/source-gen attribute shim declaring a private field accessor of type <typeparamref name="T"/>.</summary>
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
    public class AccessFieldAttribute<T> : Attribute
    {
        /// <summary>Initializes the field accessor attribute metadata.</summary>
        public AccessFieldAttribute(string name, string fieldName = "", T defaultValue = default, string typeName = "") { }
    }

    /// <summary>Compile-time/source-gen attribute shim declaring a singleton/instance accessor of type <typeparamref name="T"/>.</summary>
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
    public class AccessInstanceAttribute<T> : Attribute
    {
        /// <summary>Initializes the instance accessor attribute metadata.</summary>
        public AccessInstanceAttribute(string name, string typeName = "") { }
    }

    /// <summary>Compile-time/source-gen attribute shim declaring a method accessor wrapper.</summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
    public class AccessMethodAttribute : Attribute
    {
        /// <summary>Initializes the method accessor attribute metadata.</summary>
        public AccessMethodAttribute(string name, string methodName = "", string typeName = "") { }
    }

    /// <summary>Declarative BepInExUtils config-binding attribute shim for entry type <typeparamref name="T"/>.</summary>
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
    public class ConfigBindAttribute<T> : Attribute
    {
        /// <summary>Initializes a ranged config-binding attribute declaration.</summary>
        public ConfigBindAttribute(string key, string section, T defaultValue, string description, T minValue = default, T maxValue = default) { }
        /// <summary>Initializes an unranged config-binding attribute declaration.</summary>
        public ConfigBindAttribute(string key, string section, T defaultValue, string description) { }
    }
}

namespace BepInExUtils.Logging
{
    /// <summary>
    /// Logging shim forwarding Info/Warn/Error messages to <see cref="SilksongMobileAPI.SilksongMobileAPIPlugin"/> diagnostic logs.
    /// </summary>
    public class Logger
    {
        private readonly string _name;
        /// <summary>Creates a named logger shim defaulting to <c>"BepInExUtils"</c>.</summary>
        public Logger(string name = "BepInExUtils") { _name = name ?? "BepInExUtils"; }
        /// <summary>Logs an informational message prefixed with the logger name.</summary>
        public void Info(object msg) => SilksongMobileAPI.SilksongMobileAPIPlugin.LogDiagnosticInfo($"[{_name}] {msg}");
        /// <summary>No-op debug log stub to keep mobile diagnostics quiet.</summary>
        public void Debug(object msg) { }
        /// <summary>Logs a warning message prefixed with the logger name.</summary>
        public void Warn(object msg) => SilksongMobileAPI.SilksongMobileAPIPlugin.LogDiagnosticWarn($"[{_name}] {msg}");
        /// <summary>Logs an error message prefixed with the logger name.</summary>
        public void Error(object msg) => SilksongMobileAPI.SilksongMobileAPIPlugin.LogDiagnosticError($"[{_name}] {msg}");
    }
}

namespace BepInExUtils.Proxy
{
    /// <summary>
    /// Base proxy wrapper shim storing an underlying native/target object instance.
    /// </summary>
    public class ClassProxy
    {
        /// <summary>Gets or sets the wrapped target instance.</summary>
        public object Native { get; protected set; }
        /// <summary>Initializes a proxy by type name without an instance.</summary>
        public ClassProxy(string typeName) { }
        /// <summary>Initializes a proxy wrapping an existing object instance.</summary>
        public ClassProxy(object native, string typeName = "") { Native = native; }
    }
}

namespace BepInExUtils.Extensions
{
    /// <summary>
    /// Reflection-based extension shims for invoking methods and getting/setting fields or properties on objects or <see cref="Type"/> targets.
    /// </summary>
    public static class ObjectExtensions
    {
        /// <summary>
        /// Invokes <paramref name="methodName"/> via <see cref="HarmonyLib.AccessTools.Method"/> on <paramref name="obj"/>
        /// (treating <paramref name="obj"/> as a static target if it is a <see cref="Type"/>).
        /// </summary>
        public static object MethodInvoke(this object obj, string methodName, params object[] args)
        {
            if (obj == null || string.IsNullOrEmpty(methodName)) return null;
            try
            {
                var t = obj as Type ?? obj.GetType();
                var mi = HarmonyLib.AccessTools.Method(t, methodName);
                return mi?.Invoke(obj is Type ? null : obj, args);
            }
            catch { return null; }
        }

        /// <summary>
        /// Reads field or property <paramref name="name"/> via <see cref="HarmonyLib.AccessTools"/>, returning <c>default(T)</c> if missing or mismatched.
        /// </summary>
        public static T GetFieldValue<T>(this object obj, string name)
        {
            if (obj == null || string.IsNullOrEmpty(name)) return default;
            try
            {
                var t = obj as Type ?? obj.GetType();
                // Try field lookup first, then fall back to property lookup.
                var f = HarmonyLib.AccessTools.Field(t, name);
                if (f != null)
                {
                    var val = SilksongMobileAPI.HarmonyBridge.FieldGetValueSafe(f, obj is Type ? null : obj);
                    if (val is T typed) return typed;
                }
                var p = HarmonyLib.AccessTools.Property(t, name);
                if (p != null)
                {
                    var val = p.GetValue(obj is Type ? null : obj, null);
                    if (val is T typed) return typed;
                }
            }
            catch { }
            return default;
        }

        /// <summary>
        /// Writes field or writable property <paramref name="name"/> via <see cref="HarmonyLib.AccessTools"/> on an object or static <see cref="Type"/>.
        /// </summary>
        public static void SetFieldValue<T>(this object obj, string name, T value)
        {
            if (obj == null || string.IsNullOrEmpty(name)) return;
            try
            {
                var t = obj as Type ?? obj.GetType();
                var f = HarmonyLib.AccessTools.Field(t, name);
                if (f != null)
                {
                    SilksongMobileAPI.HarmonyBridge.FieldSetValueSafe(f, obj is Type ? null : obj, value);
                    return;
                }
                var p = HarmonyLib.AccessTools.Property(t, name);
                if (p != null && p.CanWrite)
                {
                    p.SetValue(obj is Type ? null : obj, value, null);
                }
            }
            catch { }
        }
    }
}
namespace BepInExUtils.Extensions
{
    /// <summary>Scene-hierarchy naming extensions for <see cref="GameObject"/>.</summary>
    public static class GameObjectExtensions
    {
        /// <summary>Walks parent transforms upward to construct a slash-separated hierarchy path (or <c>"&lt;null&gt;"</c>).</summary>
        public static string FullName(this GameObject go)
        {
            if (go == null) return "<null>";
            string path = go.name;
            Transform t = go.transform.parent;
            while (t != null) { path = t.name + "/" + path; t = t.parent; }
            return path;
        }
    }

    /// <summary>Scene-hierarchy naming extensions for <see cref="MonoBehaviour"/>.</summary>
    public static class MonoBehaviourExtensions
    {
        /// <summary>Returns the full GameObject hierarchy path of <paramref name="mb"/>, or <c>"&lt;null&gt;"</c>.</summary>
        public static string FullName(this MonoBehaviour mb) => mb != null && mb.gameObject != null ? mb.gameObject.FullName() : "<null>";
    }

    /// <summary>Scene-hierarchy naming extensions for <see cref="Transform"/>.</summary>
    public static class TransformExtensions
    {
        /// <summary>Returns the full GameObject hierarchy path of <paramref name="tr"/>, or <c>"&lt;null&gt;"</c>.</summary>
        public static string FullName(this Transform tr) => tr != null && tr.gameObject != null ? tr.gameObject.FullName() : "<null>";
    }

    /// <summary>Safe indexing extensions for <see cref="System.Collections.Generic.IList{T}"/>.</summary>
    public static class ListExtensions
    {
        /// <summary>Returns the element at <paramref name="index"/>, or <paramref name="defaultValue"/> when <paramref name="list"/> is null or out of bounds.</summary>
        public static T GetValueOrDefault<T>(this System.Collections.Generic.IList<T> list, int index, T defaultValue = default)
        {
            if (list == null || index < 0 || index >= list.Count) return defaultValue;
            return list[index];
        }
    }

    /// <summary>Separate static holder exposing <c>MethodInvoke</c> for Cecil-redirected call sites targeting this shim type.</summary>
    public static class ObjectExtensionsMethodShim
    {
        /// <summary>Invokes <paramref name="methodName"/> reflectively on <paramref name="obj"/> (or static <see cref="Type"/>) via <see cref="HarmonyLib.AccessTools.Method"/>.</summary>
        public static object MethodInvoke(this object obj, string methodName, params object[] args)
        {
            if (obj == null || string.IsNullOrEmpty(methodName)) return null;
            try
            {
                var t = obj as Type ?? obj.GetType();
                var mi = HarmonyLib.AccessTools.Method(t, methodName);
                return mi?.Invoke(obj is Type ? null : obj, args);
            }
            catch { return null; }
        }
    }
}

// ============================================================================
// HarmonyLib.Tools & BepInEx.Bootstrap auxiliary shims
// ============================================================================
namespace HarmonyLib.Tools
{
    /// <summary>Shims <c>HarmonyLib.Tools.HarmonyFileLog</c> configuration properties.</summary>
    public static class HarmonyFileLog
    {
        /// <summary>Gets or sets whether Harmony file logging is flagged as enabled.</summary>
        public static bool Enabled { get; set; }
        /// <summary>Gets or sets the configured Harmony log file path.</summary>
        public static string FileWriterPath { get; set; } = "";
    }
}

namespace BepInEx.Bootstrap
{
    /// <summary>Shims <c>BepInEx.Bootstrap.TypeLoader</c> static fields referenced by mod preloaders.</summary>
    public static class TypeLoader
    {
        /// <summary>Placeholder Cecil ReaderParameters field expected by BepInEx bootstrap utilities.</summary>
        public static object ReaderParameters;
    }
}

// ============================================================================
// GenericVariableExtension: PlayMaker FSM variable lookup helpers
// ============================================================================
namespace GenericVariableExtension
{
    /// <summary>Extension shims providing typed <c>GetVariable&lt;T&gt;</c> lookups on PlayMaker FSMs.</summary>
    public static class VariableExtensionsGeneric
    {
        /// <summary>Retrieves a named PlayMaker variable from <paramref name="fsm"/> cast to <typeparamref name="T"/>, or null if absent.</summary>
        public static T GetVariable<T>(this HutongGames.PlayMaker.Fsm fsm, string name) where T : HutongGames.PlayMaker.NamedVariable
        {
            if (fsm == null || fsm.Variables == null || string.IsNullOrEmpty(name)) return null;
            try { return fsm.Variables.GetVariable(name) as T; } catch { return null; }
        }

        /// <summary>Retrieves a named PlayMaker variable from <paramref name="fsm"/>'s inner <c>Fsm</c> cast to <typeparamref name="T"/>.</summary>
        public static T GetVariable<T>(this PlayMakerFSM fsm, string name) where T : HutongGames.PlayMaker.NamedVariable
        {
            return fsm != null && fsm.Fsm != null ? GetVariable<T>(fsm.Fsm, name) : null;
        }
    }
}

// ============================================================================
// System.IO.Enumeration: .NET Core filesystem enumeration polyfills
// ============================================================================
namespace System.IO.Enumeration
{
    /// <summary>
    /// Polyfill struct representing a single file or directory entry during enumeration.
    /// </summary>
    public struct FileSystemEntry
    {
        internal string _fullPath;
        internal bool _isDirectory;
        internal long _length;
        internal DateTimeOffset _lastWriteTimeUtc;

        /// <summary>Gets whether the entry represents a directory.</summary>
        public bool IsDirectory => _isDirectory;
        /// <summary>Gets the file length in bytes (0 for directories).</summary>
        public long Length => _length;
        /// <summary>Gets the entry's last-write timestamp in UTC.</summary>
        public DateTimeOffset LastWriteTimeUtc => _lastWriteTimeUtc;
        /// <summary>Returns the full path of the filesystem entry.</summary>
        public string ToFullPath() => _fullPath ?? "";
    }

    /// <summary>
    /// Polyfill enumerable wrapping <see cref="System.IO.Directory.GetFileSystemEntries(string, string, SearchOption)"/>
    /// for runtimes lacking <c>System.IO.Enumeration.FileSystemEnumerable&lt;TResult&gt;</c>.
    /// </summary>
    public class FileSystemEnumerable<TResult> : System.Collections.Generic.IEnumerable<TResult>
    {
        /// <summary>Predicate delegate used to filter or skip filesystem entries.</summary>
        public delegate bool FindPredicate(ref FileSystemEntry entry);
        /// <summary>Projection delegate transforming a matched <see cref="FileSystemEntry"/> into <typeparamref name="TResult"/>.</summary>
        public delegate TResult FindTransform(ref FileSystemEntry entry);

        private readonly string _directory;
        private readonly FindTransform _transform;
        private readonly System.IO.EnumerationOptions _options;

        /// <summary>Gets or sets the inclusion filter invoked before transforming each entry.</summary>
        public FindPredicate ShouldIncludePredicate { get; set; }
        /// <summary>Gets or sets the recursion predicate (recursion is governed by <see cref="System.IO.EnumerationOptions.RecurseSubdirectories"/> in this shim).</summary>
        public FindPredicate ShouldRecursePredicate { get; set; }

        /// <summary>Initializes an enumerable over <paramref name="directory"/> with the supplied entry transform and options.</summary>
        public FileSystemEnumerable(string directory, FindTransform transform, System.IO.EnumerationOptions options = null)
        {
            _directory = directory;
            _transform = transform;
            _options = options;
        }

        /// <summary>
        /// Materializes matching filesystem entries into a list using <c>Directory.GetFileSystemEntries</c> and returns its enumerator.
        /// </summary>
        public System.Collections.Generic.IEnumerator<TResult> GetEnumerator()
        {
            var results = new System.Collections.Generic.List<TResult>();
            if (!string.IsNullOrEmpty(_directory) && System.IO.Directory.Exists(_directory) && _transform != null)
            {
                try
                {
                    var opt = (_options != null && _options.RecurseSubdirectories)
                        ? System.IO.SearchOption.AllDirectories
                        : System.IO.SearchOption.TopDirectoryOnly;
                    foreach (var p in System.IO.Directory.GetFileSystemEntries(_directory, "*", opt))
                    {
                        bool isDir = System.IO.Directory.Exists(p);
                        long len = 0;
                        DateTimeOffset wt = new DateTimeOffset(DateTime.UtcNow);
                        try
                        {
                            // Populate file length and UTC timestamp individually so permission/stat errors on one entry don't abort enumeration.
                            if (isDir) wt = System.IO.Directory.GetLastWriteTimeUtc(p);
                            else
                            {
                                var fi = new System.IO.FileInfo(p);
                                len = fi.Length;
                                wt = fi.LastWriteTimeUtc;
                            }
                        }
                        catch { }
                        var entry = new FileSystemEntry { _fullPath = p, _isDirectory = isDir, _length = len, _lastWriteTimeUtc = wt };
                        if (ShouldIncludePredicate == null || ShouldIncludePredicate(ref entry))
                            results.Add(_transform(ref entry));
                    }
                }
                catch { }
            }
            return results.GetEnumerator();
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}

// ============================================================================
// Microsoft.CSharp.RuntimeBinder: Dynamic binder stub types for IL2CPP/AOT
// ============================================================================
namespace Microsoft.CSharp.RuntimeBinder
{
    /// <summary>Stub flags describing C# dynamic call-site arguments.</summary>
    [Flags]
    public enum CSharpArgumentInfoFlags { None = 0, UseCompileTimeType = 1, Constant = 2, NamedArgument = 4, IsRef = 8, IsOut = 16, IsStaticType = 32 }
    /// <summary>Stub flags describing C# dynamic binder operations.</summary>
    [Flags]
    public enum CSharpBinderFlags { None = 0, CheckedContext = 1, InvokeSimpleName = 2, InvokeSpecialName = 4, BinaryOperationLogical = 8, ConvertExplicit = 16, ConvertArrayIndex = 32, ResultIndexed = 64, ValueFromCompoundAssignment = 128, ResultDiscarded = 256 }

    /// <summary>Stub argument descriptor for C# dynamic call sites.</summary>
    public sealed class CSharpArgumentInfo
    {
        /// <summary>Returns a dummy <see cref="CSharpArgumentInfo"/> instance.</summary>
        public static CSharpArgumentInfo Create(CSharpArgumentInfoFlags flags, string name) => new CSharpArgumentInfo();
    }

    /// <summary>No-op dynamic binder stub returning null CallSiteBinders so assemblies compiled with <c>dynamic</c> can load under AOT.</summary>
    public static class Binder
    {
        /// <summary>Stub returning null for dynamic member-get binders.</summary>
        public static System.Runtime.CompilerServices.CallSiteBinder GetMember(CSharpBinderFlags flags, string name, Type context, System.Collections.Generic.IEnumerable<CSharpArgumentInfo> argumentInfo) => null;
        /// <summary>Stub returning null for dynamic member-set binders.</summary>
        public static System.Runtime.CompilerServices.CallSiteBinder SetMember(CSharpBinderFlags flags, string name, Type context, System.Collections.Generic.IEnumerable<CSharpArgumentInfo> argumentInfo) => null;
        public static System.Runtime.CompilerServices.CallSiteBinder InvokeMember(CSharpBinderFlags flags, string name, System.Collections.Generic.IEnumerable<Type> typeArguments, Type context, System.Collections.Generic.IEnumerable<CSharpArgumentInfo> argumentInfo) => null;
        /// <summary>Stub returning null for dynamic conversion binders.</summary>
        public static System.Runtime.CompilerServices.CallSiteBinder Convert(CSharpBinderFlags flags, Type type, Type context) => null;
    }
}

// ============================================================================
// DebugMod.Hitbox: Hitbox renderer stub
// ============================================================================
namespace DebugMod.Hitbox
{
    /// <summary>No-op <see cref="MonoBehaviour"/> stub for DebugMod's <c>HitboxRender</c> component.</summary>
    public class HitboxRender : MonoBehaviour
    {
        /// <summary>No-op shim for updating hitbox rendering on <paramref name="go"/>.</summary>
        public void UpdateHitbox(GameObject go) { }
    }
}

// ============================================================================
// CanvasUtil: Legacy Hollow Knight / Silksong uGUI canvas & text helper shims
// ============================================================================
namespace CanvasUtil
{
    /// <summary>
    /// Layout descriptor encapsulating <see cref="RectTransform"/> anchor, pivot, position, and size values.
    /// </summary>
    public struct RectData
    {
        /// <summary>Normalized minimum anchor.</summary>
        public Vector2 AnchorMin;
        /// <summary>Normalized maximum anchor.</summary>
        public Vector2 AnchorMax;
        /// <summary>Normalized pivot point.</summary>
        public Vector2 AnchorPivot;
        /// <summary>Anchored offset position.</summary>
        public Vector2 AnchorPosition;
        /// <summary>Rect size delta.</summary>
        public Vector2 RectSizeDelta;

        /// <summary>Initializes centered anchors and pivot (0.5, 0.5) with the given size and anchored position.</summary>
        public RectData(Vector2 sizeDelta, Vector2 anchorPosition)
            : this(sizeDelta, anchorPosition, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f)) { }

        /// <summary>Initializes all layout vectors explicitly.</summary>
        public RectData(Vector2 sizeDelta, Vector2 anchorPosition, Vector2 min, Vector2 max, Vector2 pivot)
        {
            RectSizeDelta = sizeDelta;
            AnchorPosition = anchorPosition;
            AnchorMin = min;
            AnchorMax = max;
            AnchorPivot = pivot;
        }
    }

    /// <summary>Font resolution shim for CanvasUtil UI panels.</summary>
    public static class Fonts
    {
        /// <summary>Returns IRIS's fallback font via <see cref="SilksongMobileAPI.HarmonyBridge.GetFallbackFont"/> or Unity's built-in Arial font.</summary>
        public static Font GetFont(string fontName = null)
        {
            return SilksongMobileAPI.HarmonyBridge.GetFallbackFont() ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
        }
    }

    /// <summary>
    /// Helper shims for constructing persistent uGUI canvases and text panels.
    /// </summary>
    public static class CanvasUtil
    {
        /// <summary>
        /// Creates a <c>DontDestroyOnLoad</c> <see cref="Canvas"/> (sortingOrder 500) configured with a
        /// <see cref="UnityEngine.UI.CanvasScaler"/> (falling back to 1920x1080) and <see cref="UnityEngine.UI.GraphicRaycaster"/>.
        /// </summary>
        public static GameObject CreateCanvas(RenderMode renderMode, Vector2 referencePixelsPerUnit, string name = "CanvasUtilCanvas")
        {
            var go = new GameObject(string.IsNullOrEmpty(name) ? "CanvasUtilCanvas" : name);
            UnityEngine.Object.DontDestroyOnLoad(go);
            var c = go.AddComponent<Canvas>();
            c.renderMode = renderMode;
            c.sortingOrder = 500;
            var scaler = go.AddComponent<UnityEngine.UI.CanvasScaler>();
            scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
            // Guard against zero/degenerate reference dimensions passed by callers.
            scaler.referenceResolution = referencePixelsPerUnit.sqrMagnitude > 1f ? referencePixelsPerUnit : new Vector2(1920f, 1080f);
            go.AddComponent<UnityEngine.UI.GraphicRaycaster>();
            return go;
        }

        /// <summary>
        /// Creates a white <see cref="UnityEngine.UI.Text"/> child GameObject positioned according to <paramref name="rectData"/>.
        /// </summary>
        public static GameObject CreateTextPanel(GameObject parent, string text, int fontSize, TextAnchor textAnchor, RectData rectData, Font font = null)
        {
            var go = new GameObject("CanvasUtilText", typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Text));
            if (parent != null) go.transform.SetParent(parent.transform, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rectData.AnchorMin;
            rt.anchorMax = rectData.AnchorMax;
            rt.pivot = rectData.AnchorPivot;
            rt.anchoredPosition = rectData.AnchorPosition;
            rt.sizeDelta = rectData.RectSizeDelta;
            var t = go.GetComponent<UnityEngine.UI.Text>();
            t.text = text ?? "";
            t.fontSize = fontSize > 0 ? fontSize : 20;
            t.alignment = textAnchor;
            t.font = font ?? Fonts.GetFont();
            t.color = Color.white;
            return go;
        }
    }
}

// ============================================================================
// UnityEngine.UIElements: UI Toolkit enumerable helper polyfill
// ============================================================================
namespace UnityEngine.UIElements
{
    /// <summary>Extension shim providing <c>GetCount&lt;T&gt;</c> missing on older/stripped UIElements builds.</summary>
    public static class IEnumerableExtensions
    {
        /// <summary>Returns element count using <see cref="ICollection{T}.Count"/> when available, or enumerating otherwise.</summary>
        public static int GetCount<T>(this System.Collections.Generic.IEnumerable<T> collection)
        {
            if (collection == null) return 0;
            if (collection is System.Collections.Generic.ICollection<T> col) return col.Count;
            int n = 0;
            foreach (var _ in collection) n++;
            return n;
        }
    }
}

// ============================================================================
// WishUtil: Custom Silksong quest/wish API stubs
// ============================================================================
namespace WishUtil
{
    /// <summary>No-op stub representing a custom quest registered via WishUtil.</summary>
    public class CustomQuest
    {
        public string Name { get; set; }
        /// <summary>Initializes an empty custom quest stub.</summary>
        public CustomQuest() { }
        /// <summary>Initializes a custom quest stub storing only <paramref name="name"/>.</summary>
        public CustomQuest(string name, object questType = null, object displayName = null, object description = null, params object[] extra)
        {
            Name = name;
        }
        /// <summary>No-op stub for accepting the custom quest.</summary>
        public void Accept() { }
        /// <summary>No-op stub for updating the custom quest state.</summary>
        public void Update() { }
    }

    /// <summary>Stub factory for custom quest type objects.</summary>
    public static class GetQuestType
    {
        /// <summary>Returns null; custom quest type construction is stubbed out.</summary>
        public static object BuildCustomType(string name, Sprite icon = null, Color color = default) => null;
    }

    /// <summary>Stub quest registry for WishUtil.</summary>
    public static class QuestData
    {
        /// <summary>No-op stub for registering a <see cref="CustomQuest"/>.</summary>
        public static void AddQuest(CustomQuest quest) { }
    }
}

// ============================================================================
// System.Collections.Generic / System: .NET Core standard library polyfills
// ============================================================================
namespace System.Collections.Generic
{
    /// <summary>Polyfill dictionary extension methods (<c>GetValueOrDefault</c>, <c>TryAdd</c>, <c>Remove</c>) from .NET Core.</summary>
    public static class CollectionExtensions
    {
        /// <summary>Gets the value for <paramref name="key"/> or <c>default(TValue)</c> if absent.</summary>
        public static TValue GetValueOrDefault<TKey, TValue>(this IReadOnlyDictionary<TKey, TValue> dictionary, TKey key)
        {
            return GetValueOrDefault(dictionary, key, default(TValue));
        }

        /// <summary>Gets the value for <paramref name="key"/> or <paramref name="defaultValue"/> if absent.</summary>
        public static TValue GetValueOrDefault<TKey, TValue>(this IReadOnlyDictionary<TKey, TValue> dictionary, TKey key, TValue defaultValue)
        {
            if (dictionary == null) throw new ArgumentNullException(nameof(dictionary));
            return dictionary.TryGetValue(key, out TValue value) ? value : defaultValue;
        }

        /// <summary>Adds <paramref name="key"/> and <paramref name="value"/> if the key does not already exist; returns whether added.</summary>
        public static bool TryAdd<TKey, TValue>(this IDictionary<TKey, TValue> dictionary, TKey key, TValue value)
        {
            if (dictionary == null) throw new ArgumentNullException(nameof(dictionary));
            if (dictionary.ContainsKey(key)) return false;
            dictionary.Add(key, value);
            return true;
        }

        /// <summary>Removes <paramref name="key"/> and outputs its removed value if found.</summary>
        public static bool Remove<TKey, TValue>(this IDictionary<TKey, TValue> dictionary, TKey key, out TValue value)
        {
            if (dictionary == null) throw new ArgumentNullException(nameof(dictionary));
            if (dictionary.TryGetValue(key, out value))
            {
                dictionary.Remove(key);
                return true;
            }
            value = default(TValue);
            return false;
        }
    }
}

namespace System
{
    /// <summary>Single-precision <see cref="MathF"/> polyfill delegating to <see cref="Math"/> for .NET Standard 2.0 compatibility.</summary>
    public static class MathF
    {
        /// <summary>Single-precision approximation of pi.</summary>
        public const float PI = 3.14159274f;
        /// <summary>Single-precision approximation of Euler's number e.</summary>
        public const float E = 2.71828175f;
        /// <summary>Returns the absolute value of <paramref name="x"/>.</summary>
        public static float Abs(float x) => Math.Abs(x);
        /// <summary>Returns the smaller of two floats.</summary>
        public static float Min(float x, float y) => Math.Min(x, y);
        /// <summary>Returns the larger of two floats.</summary>
        public static float Max(float x, float y) => Math.Max(x, y);
        /// <summary>Clamps <paramref name="value"/> to the inclusive range [<paramref name="min"/>, <paramref name="max"/>].</summary>
        public static float Clamp(float value, float min, float max) => value < min ? min : (value > max ? max : value);
        /// <summary>Returns the largest integral float less than or equal to <paramref name="x"/>.</summary>
        public static float Floor(float x) => (float)Math.Floor(x);
        /// <summary>Returns the smallest integral float greater than or equal to <paramref name="x"/>.</summary>
        public static float Ceiling(float x) => (float)Math.Ceiling(x);
        /// <summary>Rounds <paramref name="x"/> to the nearest integral value.</summary>
        public static float Round(float x) => (float)Math.Round(x);
        /// <summary>Rounds <paramref name="x"/> to <paramref name="digits"/> fractional digits.</summary>
        public static float Round(float x, int digits) => (float)Math.Round(x, digits);
        /// <summary>Rounds <paramref name="x"/> using the specified <see cref="MidpointRounding"/> mode.</summary>
        public static float Round(float x, MidpointRounding mode) => (float)Math.Round(x, mode);
        /// <summary>Calculates the integral part of <paramref name="x"/>.</summary>
        public static float Truncate(float x) => (float)Math.Truncate(x);
        /// <summary>Returns the square root of <paramref name="x"/>.</summary>
        public static float Sqrt(float x) => (float)Math.Sqrt(x);
        /// <summary>Returns <paramref name="x"/> raised to power <paramref name="y"/>.</summary>
        public static float Pow(float x, float y) => (float)Math.Pow(x, y);
        /// <summary>Returns the sine of <paramref name="x"/> (radians).</summary>
        public static float Sin(float x) => (float)Math.Sin(x);
        /// <summary>Returns the cosine of <paramref name="x"/> (radians).</summary>
        public static float Cos(float x) => (float)Math.Cos(x);
        /// <summary>Returns the tangent of <paramref name="x"/> (radians).</summary>
        public static float Tan(float x) => (float)Math.Tan(x);
        /// <summary>Returns the arcsine of <paramref name="x"/>.</summary>
        public static float Asin(float x) => (float)Math.Asin(x);
        /// <summary>Returns the arccosine of <paramref name="x"/>.</summary>
        public static float Acos(float x) => (float)Math.Acos(x);
        /// <summary>Returns the arctangent of <paramref name="x"/>.</summary>
        public static float Atan(float x) => (float)Math.Atan(x);
        /// <summary>Returns the angle whose tangent is <paramref name="y"/>/<paramref name="x"/>.</summary>
        public static float Atan2(float y, float x) => (float)Math.Atan2(y, x);
        /// <summary>Returns e raised to power <paramref name="x"/>.</summary>
        public static float Exp(float x) => (float)Math.Exp(x);
        /// <summary>Returns the natural logarithm of <paramref name="x"/>.</summary>
        public static float Log(float x) => (float)Math.Log(x);
        /// <summary>Returns the logarithm of <paramref name="x"/> in base <paramref name="y"/>.</summary>
        public static float Log(float x, float y) => (float)Math.Log(x, y);
        /// <summary>Returns the base-10 logarithm of <paramref name="x"/>.</summary>
        public static float Log10(float x) => (float)Math.Log10(x);
        /// <summary>Returns -1, 0, or 1 indicating the sign of <paramref name="x"/>.</summary>
        public static int Sign(float x) => Math.Sign(x);
    }
}

namespace System
{
    /// <summary>
    /// <see cref="HashCode"/> accumulator polyfill combining values with a 397-multiplier XOR hash.
    /// </summary>
    public struct HashCode
    {
        private int _hash;
        /// <summary>Mixes <paramref name="value"/>'s hash code into the running accumulator.</summary>
        public void Add<T>(T value)
        {
            unchecked { _hash = (_hash * 397) ^ (value != null ? value.GetHashCode() : 0); }
        }
        /// <summary>Returns the accumulated hash code.</summary>
        public int ToHashCode() => _hash;
        /// <summary>Computes a combined hash code for 1 value.</summary>
        public static int Combine<T1>(T1 v1) => v1 != null ? v1.GetHashCode() : 0;
        /// <summary>Computes a combined hash code for 2 values.</summary>
        public static int Combine<T1, T2>(T1 v1, T2 v2) { unchecked { return ((v1 != null ? v1.GetHashCode() : 0) * 397) ^ (v2 != null ? v2.GetHashCode() : 0); } }
        /// <summary>Computes a combined hash code for 3 values.</summary>
        public static int Combine<T1, T2, T3>(T1 v1, T2 v2, T3 v3) { unchecked { return (Combine(v1, v2) * 397) ^ (v3 != null ? v3.GetHashCode() : 0); } }
        /// <summary>Computes a combined hash code for 4 values.</summary>
        public static int Combine<T1, T2, T3, T4>(T1 v1, T2 v2, T3 v3, T4 v4) { unchecked { return (Combine(v1, v2, v3) * 397) ^ (v4 != null ? v4.GetHashCode() : 0); } }
        /// <summary>Computes a combined hash code for 5 values.</summary>
        public static int Combine<T1, T2, T3, T4, T5>(T1 v1, T2 v2, T3 v3, T4 v4, T5 v5) { unchecked { return (Combine(v1, v2, v3, v4) * 397) ^ (v5 != null ? v5.GetHashCode() : 0); } }
        /// <summary>Computes a combined hash code for 6 values.</summary>
        public static int Combine<T1, T2, T3, T4, T5, T6>(T1 v1, T2 v2, T3 v3, T4 v4, T5 v5, T6 v6) { unchecked { return (Combine(v1, v2, v3, v4, v5) * 397) ^ (v6 != null ? v6.GetHashCode() : 0); } }
        /// <summary>Computes a combined hash code for 7 values.</summary>
        public static int Combine<T1, T2, T3, T4, T5, T6, T7>(T1 v1, T2 v2, T3 v3, T4 v4, T5 v5, T6 v6, T7 v7) { unchecked { return (Combine(v1, v2, v3, v4, v5, v6) * 397) ^ (v7 != null ? v7.GetHashCode() : 0); } }
        /// <summary>Computes a combined hash code for 8 values.</summary>
        public static int Combine<T1, T2, T3, T4, T5, T6, T7, T8>(T1 v1, T2 v2, T3 v3, T4 v4, T5 v5, T6 v6, T7 v7, T8 v8) { unchecked { return (Combine(v1, v2, v3, v4, v5, v6, v7) * 397) ^ (v8 != null ? v8.GetHashCode() : 0); } }
    }
}

namespace HutongGames.PlayMaker.Actions
{
    /// <summary>
    /// PlayMaker <see cref="FsmStateAction"/> shim implementing a layer-8 upward 2D raycast for super-jump ceiling/gate checks.
    /// </summary>
    public class SuperJumpRaycast : FsmStateAction
    {
        /// <summary>Target GameObject whose position serves as the ray origin.</summary>
        public FsmOwnerDefault FromGameObject;
        /// <summary>Optional local/world offset added to the origin.</summary>
        public FsmVector2 FromPosition;
        /// <summary>Raycast direction vector (defaults to <c>Vector2.up</c>).</summary>
        public FsmVector2 Direction;
        /// <summary>Coordinate space declared for inspector compatibility.</summary>
        public Space Space;
        /// <summary>Maximum raycast distance (defaults to 100).</summary>
        public FsmFloat Distance;
        /// <summary>Output flag indicating whether a layer-8 collider was hit.</summary>
        public FsmBool StoreDidHit;
        /// <summary>Output GameObject of the hit collider.</summary>
        public FsmGameObject StoreHitObject;
        /// <summary>Output world-space impact point.</summary>
        public FsmVector2 StoreHitPoint;
        /// <summary>Output distance to hit (or full <see cref="Distance"/> when nothing was hit).</summary>
        public FsmFloat StoreDistance;
        /// <summary>Output flag reserved for spike detection (always set to false by this shim).</summary>
        public FsmBool StoreHitSpikes;
        /// <summary>Output flag set true when the hit collider carries a <see cref="TransitionPoint"/> component.</summary>
        public FsmBool StoreIsTransitionGate;

        /// <summary>Resets all FSM parameters and outputs to default values.</summary>
        public override void Reset()
        {
            FromGameObject = null;
            FromPosition = new FsmVector2 { UseVariable = true };
            Direction = new FsmVector2 { Value = Vector2.up };
            Space = Space.World;
            Distance = 100f;
            StoreDidHit = null;
            StoreHitObject = null;
            StoreHitPoint = null;
            StoreDistance = null;
            StoreHitSpikes = null;
            StoreIsTransitionGate = null;
        }

        /// <summary>Executes the layer-8 2D raycast, populates all non-null FSM outputs, and completes the action.</summary>
        public override void OnEnter()
        {
            try
            {
                var go = Fsm?.GetOwnerDefaultTarget(FromGameObject);
                Vector2 origin = go != null ? (Vector2)go.transform.position : Vector2.zero;
                if (FromPosition != null && !FromPosition.IsNone) origin += FromPosition.Value;
                Vector2 dir = Direction != null && !Direction.IsNone ? Direction.Value : Vector2.up;
                float dist = Distance != null && !Distance.IsNone ? Distance.Value : 100f;
                // Cast exclusively against Unity layer 8 (terrain/geometry) used by Hollow Knight / Silksong physics.
                var hit = Physics2D.Raycast(origin, dir, dist, 1 << 8);
                if (StoreDidHit != null) StoreDidHit.Value = hit.collider != null;
                if (StoreHitObject != null) StoreHitObject.Value = hit.collider != null ? hit.collider.gameObject : null;
                if (StoreHitPoint != null) StoreHitPoint.Value = hit.point;
                if (StoreDistance != null) StoreDistance.Value = hit.collider != null ? hit.distance : dist;
                if (StoreHitSpikes != null) StoreHitSpikes.Value = false;
                if (StoreIsTransitionGate != null) StoreIsTransitionGate.Value = hit.collider != null && hit.collider.GetComponent<TransitionPoint>() != null;
            }
            catch { }
            Finish();
        }
    }
}

// ============================================================================
// InControl, TMPro.SpriteAssetUtilities, and SkongGamemodes shims
// ============================================================================
namespace InControl
{
    /// <summary>Enum shim matching InControl's duplicate-binding rejection reasons.</summary>
    public enum BindingSourceRejectionType
    {
        None = 0,
        DuplicateBindingOnAction = 1,
        DuplicateBindingOnActionSet = 2
    }

    /// <summary>Enum shim classifying InControl input hardware categories.</summary>
    public enum InputDeviceClass
    {
        Unknown = 0,
        Keyboard = 1,
        Mouse = 2,
        Controller = 3,
        Remote = 4,
        FlightStick = 5,
        TouchScreen = 6
    }
}

namespace TMPro.SpriteAssetUtilities
{
    /// <summary>
    /// Serializable data-model shims matching TexturePacker JSON array metadata used by TextMeshPro sprite importers.
    /// </summary>
    public class TexturePacker_JsonArray
    {
        /// <summary>Rectangle coordinates within the sprite atlas.</summary>
        [Serializable] public struct SpriteFrame { public float x, y, w, h; }
        /// <summary>Two-dimensional sprite/atlas pixel dimensions.</summary>
        [Serializable] public struct SpriteSize { public float w, h; }
        /// <summary>Per-sprite frame metadata entry.</summary>
        [Serializable] public struct Frame { public string filename; public SpriteFrame frame; public bool rotated; public bool trimmed; public SpriteFrame spriteSourceSize; public SpriteSize sourceSize; public Vector2 pivot; }
        /// <summary>Atlas-level TexturePacker header metadata.</summary>
        [Serializable] public struct Meta { public string app; public string version; public string image; public string format; public SpriteSize size; public float scale; public string smartupdate; }
        /// <summary>Root deserialization container holding frames and atlas metadata.</summary>
        [Serializable] public class SpriteDataObject { public System.Collections.Generic.List<Frame> frames = new System.Collections.Generic.List<Frame>(); public Meta meta; }
    }
}

namespace SkongGamemodes
{
    /// <summary>Stub data container representing a SkongGamemodes mode entry.</summary>
    public class GameModeData
    {
        public string Name { get; set; }
        /// <summary>Gets or sets whether the game mode is enabled.</summary>
        public bool Enabled { get; set; }
    }

    /// <summary>No-op singleton manager shim for <c>SkongGamemodes</c>.</summary>
    public class GameModeManager : IDisposable
    {
        /// <summary>Gets the singleton manager instance.</summary>
        public static GameModeManager Instance { get; } = new GameModeManager();
        /// <summary>No-op initialization stub.</summary>
        public void Init() { }
        public void Dispose() { }
    }

    /// <summary>Singleton plugin shim exposing <see cref="GameModeManager.Instance"/>.</summary>
    public class GameModeManagerPlugin
    {
        /// <summary>Gets the singleton plugin stub instance.</summary>
        public static GameModeManagerPlugin Instance { get; } = new GameModeManagerPlugin();
        /// <summary>Gets the shared <see cref="GameModeManager"/> instance.</summary>
        public GameModeManager Manager => GameModeManager.Instance;
    }
}

