using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;

namespace TouchButtonSkins
{
    // Touch Button Skins v1.2.0
    //
    // v1.2.0 changes:
    //   - Auto-resize: any PNG whose dimensions don't match the original
    //     sprite's visible pixel rect is resized before being applied. By
    //     default the aspect ratio is preserved and the image is centred on
    //     a transparent canvas (matching the old Python helper). Set
    //     PreserveAspect=false to stretch instead.
    //   - New config keys: AutoResize, PreserveAspect, LogResize.
    //
    // v1.1.0 changes:
    //   - Periodic re-scan every 10 seconds so HUD elements that load after
    //     the title screen (health bar, spool) are picked up automatically.
    //   - Re-scan triggered immediately when IncludeFilters changes.
    //   - Discovery short-circuits on the root ancestor name before building
    //     the full path string.
    //   - Animated targets are skipped by the LateUpdate guard.
    [BepInPlugin("com.btw.tribetower.touchbuttonskins", "Touch Button Skins", "1.2.0")]
    public class TouchButtonSkinsPlugin : BaseUnityPlugin
    {
        internal static ManualLogSource Log;
        private static TouchButtonSkinsPlugin Instance;

        // ---- config ----
        private static ConfigEntry<bool>   cfgEnabled;
        private static ConfigEntry<string> cfgActiveSkin;
        private static ConfigEntry<bool>   cfgDumpOriginals;
        private static ConfigEntry<bool>   cfgReloadConfig;
        private static ConfigEntry<string> cfgInclude;
        private static ConfigEntry<string> cfgExclude;
        private static ConfigEntry<bool>   cfgRescan;
        private static ConfigEntry<float>  cfgRescanInterval;
        private static ConfigEntry<bool>   cfgAutoResize;
        private static ConfigEntry<bool>   cfgPreserveAspect;
        private static ConfigEntry<bool>   cfgLogResize;

        // ---- folders ----
        private static string _modDir;
        private static string _skinsRoot;

        // ---- targets ----
        private static readonly List<SpriteRenderer> _targets = new List<SpriteRenderer>();
        private static readonly Dictionary<SpriteRenderer, Sprite>  _ourSprite  = new Dictionary<SpriteRenderer, Sprite>();
        private static readonly Dictionary<SpriteRenderer, Sprite>  _origSprite = new Dictionary<SpriteRenderer, Sprite>();
        private static readonly Dictionary<SpriteRenderer, string>  _keys       = new Dictionary<SpriteRenderer, string>();
        private static readonly HashSet<SpriteRenderer> _animated = new HashSet<SpriteRenderer>();

        private static string[] _include = new string[0];
        private static string[] _exclude = new string[0];
        private static string[] _includeRoots = new string[0];

        private static bool _initialized;

        private void Awake()
        {
            Instance = this;
            Log = Logger;
            try
            {
                _modDir = Path.GetDirectoryName(Info?.Location);
                if (string.IsNullOrEmpty(_modDir))
                    _modDir = Path.Combine(Paths.PluginPath, "TouchButtonSkins");
                _skinsRoot = Path.Combine(_modDir, "skins");

                if (!Directory.Exists(_skinsRoot)) Directory.CreateDirectory(_skinsRoot);
                if (!Directory.Exists(Path.Combine(_skinsRoot, "_originals")))
                    Directory.CreateDirectory(Path.Combine(_skinsRoot, "_originals"));

                cfgEnabled = Config.Bind("General", "Enabled", true,
                    "Master toggle.");

                cfgActiveSkin = Config.Bind("General", "ActiveSkin", "custom",
                    "Folder under skins/ to load PNGs from.");

                cfgDumpOriginals = Config.Bind("General", "DumpOriginals", true,
                    "Save the game's current sprites to skins/_originals/ on first sight.");

                cfgReloadConfig = Config.Bind("General", "ReloadConfig", true,
                    "Reload config every few seconds.");

                cfgRescan = Config.Bind("General", "Rescan", true,
                    "Periodically re-scan for new targets (HUD elements load after the menu).");

                cfgRescanInterval = Config.Bind("General", "RescanIntervalSeconds", 10f,
                    "How often to re-scan for new targets.");

                cfgAutoResize = Config.Bind("General", "AutoResize", true,
                    "Automatically resize custom PNGs to match the original sprite's " +
                    "visible pixel dimensions before applying them. Recommended: keeps " +
                    "custom buttons aligned with the originals regardless of the size " +
                    "you exported them at.");

                cfgPreserveAspect = Config.Bind("General", "PreserveAspect", true,
                    "When AutoResize is on, preserve the PNG's aspect ratio and centre " +
                    "it on a transparent canvas. Set false to stretch the PNG to fill " +
                    "the target size exactly.");

                cfgLogResize = Config.Bind("General", "LogResize", false,
                    "Log every resize operation (useful for debugging button sizing).");

                cfgInclude = Config.Bind("Targets", "IncludeFilters", "InControlManager",
                    "Comma-separated path substrings. Add 'Hud Canvas/Health' and " +
                    "'Hud Canvas/Thread/Spool' to skin the HUD.");

                cfgExclude = Config.Bind("Targets", "ExcludeFilters", "InControlManager/WaterMark",
                    "Comma-separated path substrings to skip.");

                RebuildFilters();

                Log.LogInfo("Touch Button Skins v1.2.0 loaded.");
                Log.LogInfo("  ActiveSkin='" + cfgActiveSkin.Value + "'");
                Log.LogInfo("  IncludeFilters='" + cfgInclude.Value + "'");
                Log.LogInfo("  AutoResize=" + cfgAutoResize.Value
                    + "  PreserveAspect=" + cfgPreserveAspect.Value);

                StartCoroutine(Guard(InitializeRoutine(), "InitializeRoutine"));
            }
            catch (Exception ex) { Log.LogError("Awake failed: " + ex); }
        }

        private static IEnumerator InitializeRoutine()
        {
            const float InitialWindow = 30f;
            float elapsed = 0f;
            while (elapsed < InitialWindow)
            {
                try { if (DiscoverTargets()) break; }
                catch (Exception ex) { Log.LogError("Discovery: " + ex); }
                yield return new WaitForSecondsRealtime(1f);
                elapsed += 1f;
            }

            if (_targets.Count == 0)
                Log.LogWarning("No targets found after " + InitialWindow + "s. Will keep re-scanning.");

            try { if (cfgDumpOriginals.Value) DumpOriginals(); }
            catch (Exception ex) { Log.LogError("Dump: " + ex); }
            try { ApplySkin(cfgActiveSkin.Value); }
            catch (Exception ex) { Log.LogError("ApplySkin: " + ex); }

            _initialized = true;

            string lastSkin = cfgActiveSkin.Value;
            string lastInclude = cfgInclude.Value;
            string lastExclude = cfgExclude.Value;
            float timeSinceScan = 0f;

            while (true)
            {
                float dt = Mathf.Min(1f, Mathf.Max(0.5f, cfgRescanInterval.Value));
                yield return new WaitForSecondsRealtime(dt);
                timeSinceScan += dt;

                if (cfgReloadConfig.Value)
                {
                    try { Instance.Config.Reload(); } catch { }
                    RebuildFilters();
                }

                bool filterChanged =
                    cfgInclude.Value != lastInclude || cfgExclude.Value != lastExclude;
                if (filterChanged)
                {
                    lastInclude = cfgInclude.Value;
                    lastExclude = cfgExclude.Value;
                    Log.LogInfo("Filters changed. Re-scanning.");
                    try { DiscoverTargets(); }
                    catch (Exception ex) { Log.LogError("Re-scan: " + ex); }
                    try { if (cfgDumpOriginals.Value) DumpOriginals(); } catch { }
                    try { ApplySkin(cfgActiveSkin.Value); }
                    catch (Exception ex) { Log.LogError("Apply: " + ex); }
                    timeSinceScan = 0f;
                }
                else if (cfgRescan.Value && timeSinceScan >= cfgRescanInterval.Value)
                {
                    timeSinceScan = 0f;
                    int before = _targets.Count;
                    try { DiscoverTargets(); }
                    catch (Exception ex) { Log.LogError("Re-scan: " + ex); }
                    if (_targets.Count != before)
                    {
                        Log.LogInfo("Re-scan found new targets: " + before + " -> " + _targets.Count);
                        try { if (cfgDumpOriginals.Value) DumpOriginals(); } catch { }
                        try { ApplySkin(cfgActiveSkin.Value); }
                        catch (Exception ex) { Log.LogError("Apply: " + ex); }
                    }
                }

                string now = cfgActiveSkin.Value;
                if (now != lastSkin)
                {
                    lastSkin = now;
                    try { ApplySkin(now); }
                    catch (Exception ex) { Log.LogError("Re-apply: " + ex); }
                }
            }
        }

        // ---------- discovery ----------

        private static bool DiscoverTargets()
        {
            var allSprites = Resources.FindObjectsOfTypeAll<SpriteRenderer>();
            int newTargets = 0;

            for (int i = 0; i < allSprites.Length; i++)
            {
                var sr = allSprites[i];
                if (sr == null) continue;
                var go = sr.gameObject;
                if (go == null) continue;

                if (!CouldMatchRoot(go)) continue;
                if (!IsSceneObject(go)) continue;

                string path = BuildPath(go);
                if (!ShouldTouch(path)) continue;
                if (_targets.Contains(sr)) continue;

                _targets.Add(sr);
                _origSprite[sr] = sr.sprite;
                _keys[sr] = ComputeKey(path);

                if (IsAnimated(go, path)) _animated.Add(sr);
                newTargets++;
            }

            return newTargets > 0;
        }

        private static bool IsAnimated(GameObject go, string path)
        {
            try { if (go.GetComponent<Animator>() != null) return true; } catch { }

            if (!string.IsNullOrEmpty(path)
                && path.IndexOf("Spool", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;

            try
            {
                var comps = go.GetComponents<Component>();
                for (int c = 0; c < comps.Length; c++)
                {
                    var comp = comps[c];
                    if (comp == null) continue;
                    string tn = comp.GetType().Name;
                    if (tn.EndsWith("SpriteAnimator", StringComparison.OrdinalIgnoreCase))
                        return true;
                    if (tn.IndexOf("Animator", StringComparison.OrdinalIgnoreCase) >= 0
                        && tn.IndexOf("AnimationControllerProxy", StringComparison.OrdinalIgnoreCase) < 0)
                        return true;
                }
            }
            catch { }

            return false;
        }

        private static void RebuildFilters()
        {
            _include = SplitCsv(cfgInclude.Value);
            _exclude = SplitCsv(cfgExclude.Value);

            var roots = new List<string>();
            for (int i = 0; i < _include.Length; i++)
            {
                string inc = _include[i];
                int slash = inc.IndexOf('/');
                string root = slash >= 0 ? inc.Substring(0, slash) : inc;
                if (root.Length > 0 && !roots.Contains(root)) roots.Add(root);
            }
            _includeRoots = roots.ToArray();
        }

        private static bool CouldMatchRoot(GameObject go)
        {
            if (_includeRoots.Length == 0) return true;
            var t = go.transform;
            while (t.parent != null) t = t.parent;
            string root = t.name;
            for (int i = 0; i < _includeRoots.Length; i++)
            {
                if (root.IndexOf(_includeRoots[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        private static string ComputeKey(string fullPath)
        {
            int slash = fullPath.IndexOf('/');
            string tail = slash >= 0 ? fullPath.Substring(slash + 1) : fullPath;
            return tail.Replace('/', '_');
        }

        private static string[] SplitCsv(string s)
        {
            if (string.IsNullOrEmpty(s)) return new string[0];
            var parts = s.Split(',');
            var list = new List<string>();
            for (int i = 0; i < parts.Length; i++)
            {
                var t = parts[i].Trim();
                if (t.Length > 0) list.Add(t);
            }
            return list.ToArray();
        }

        private static bool ShouldTouch(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;

            for (int i = 0; i < _exclude.Length; i++)
                if (path.IndexOf(_exclude[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return false;

            for (int i = 0; i < _include.Length; i++)
                if (path.IndexOf(_include[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;

            return false;
        }

        private static bool IsSceneObject(GameObject go)
        {
            try { return go.scene.IsValid(); }
            catch { return false; }
        }

        private static string BuildPath(GameObject go)
        {
            var sb = new StringBuilder(64);
            var t = go.transform;
            while (t != null)
            {
                if (sb.Length > 0) sb.Insert(0, '/');
                sb.Insert(0, t.name);
                t = t.parent;
            }
            return sb.ToString();
        }

        // ---------- dump ----------

        private static void DumpOriginals()
        {
            string dumpDir = Path.Combine(_skinsRoot, "_originals");
            Directory.CreateDirectory(dumpDir);

            int written = 0, skipped = 0, failed = 0;

            foreach (var kv in _origSprite)
            {
                var sr = kv.Key;
                var origSprite = kv.Value;
                if (sr == null) continue;

                string key = _keys.ContainsKey(sr) ? _keys[sr] : "unknown";
                string outPath = Path.Combine(dumpDir, key + ".png");
                if (File.Exists(outPath)) { skipped++; continue; }

                if (origSprite == null) { failed++; continue; }

                try
                {
                    byte[] png = ReadSpriteAsPng(origSprite);
                    if (png == null) { failed++; continue; }
                    File.WriteAllBytes(outPath, png);
                    Log.LogInfo("  dumped " + key + ".png  (" + png.Length + " bytes)");
                    written++;
                }
                catch (Exception ex)
                {
                    Log.LogWarning("  dump failed for " + key + ": " + ex.Message);
                    failed++;
                }
            }

            if (written > 0 || failed > 0)
                Log.LogInfo("Dump: " + written + " new, " + skipped
                    + " existed, " + failed + " failed. -> " + dumpDir);
        }

        private static byte[] ReadSpriteAsPng(Sprite sprite)
        {
            var tex = sprite.texture;
            if (tex == null) return null;

            Rect rect = sprite.textureRect;
            int w = Mathf.Max(1, Mathf.RoundToInt(rect.width));
            int h = Mathf.Max(1, Mathf.RoundToInt(rect.height));

            if (tex.isReadable)
            {
                var copy = new Texture2D(w, h, TextureFormat.RGBA32, false);
                try
                {
                    copy.ReadPixels(new Rect(rect.x, rect.y, w, h), 0, 0);
                    copy.Apply();
                    return copy.EncodeToPNG();
                }
                finally { UnityEngine.Object.Destroy(copy); }
            }

            RenderTexture rt = null;
            Texture2D readable = null;
            RenderTexture prev = RenderTexture.active;
            try
            {
                rt = RenderTexture.GetTemporary(tex.width, tex.height, 0,
                    RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                Graphics.Blit(tex, rt);
                RenderTexture.active = rt;

                readable = new Texture2D(tex.width, tex.height, TextureFormat.RGBA32, false);
                readable.ReadPixels(new Rect(0, 0, tex.width, tex.height), 0, 0);
                readable.Apply();

                var crop = new Texture2D(w, h, TextureFormat.RGBA32, false);
                try
                {
                    crop.SetPixels(readable.GetPixels(
                        Mathf.RoundToInt(rect.x), Mathf.RoundToInt(rect.y), w, h));
                    crop.Apply();
                    return crop.EncodeToPNG();
                }
                finally { UnityEngine.Object.Destroy(crop); }
            }
            finally
            {
                RenderTexture.active = prev;
                if (readable != null) UnityEngine.Object.Destroy(readable);
                if (rt != null) RenderTexture.ReleaseTemporary(rt);
            }
        }

        // ---------- apply ----------

        private static void ApplySkin(string skinName)
        {
            if (string.IsNullOrEmpty(skinName))
            {
                Log.LogInfo("ActiveSkin empty - leaving originals.");
                _ourSprite.Clear();
                return;
            }

            string skinDir = Path.Combine(_skinsRoot, skinName);
            if (!Directory.Exists(skinDir))
            {
                Log.LogWarning("Skin folder not found: " + skinDir);
                _ourSprite.Clear();
                return;
            }

            int applied = 0, missing = 0, failed = 0, resized = 0;

            foreach (var kv in _keys)
            {
                var sr = kv.Key;
                if (sr == null) continue;

                string key = kv.Value;
                string pngPath = Path.Combine(skinDir, key + ".png");

                if (!File.Exists(pngPath))
                {
                    missing++;
                    if (_ourSprite.ContainsKey(sr) && _origSprite.ContainsKey(sr))
                    {
                        sr.sprite = _origSprite[sr];
                        _ourSprite.Remove(sr);
                    }
                    continue;
                }

                try
                {
                    var original = _origSprite.ContainsKey(sr) ? _origSprite[sr] : null;
                    bool wasResized = false;
                    var newSprite = LoadSprite(pngPath, original, out wasResized);
                    if (newSprite == null) { failed++; continue; }
                    sr.sprite = newSprite;
                    _ourSprite[sr] = newSprite;
                    applied++;
                    if (wasResized) resized++;
                }
                catch (Exception ex)
                {
                    Log.LogWarning("  apply failed for " + key + ": " + ex.Message);
                    failed++;
                }
            }

            Log.LogInfo("Skin '" + skinName + "': " + applied + " applied ("
                + resized + " resized), " + missing + " missing, " + failed + " failed.");
        }

        private static Sprite LoadSprite(string pngPath, Sprite original, out bool wasResized)
        {
            wasResized = false;

            byte[] bytes;
            try { bytes = File.ReadAllBytes(pngPath); }
            catch (Exception ex) { Log.LogWarning("read failed: " + ex.Message); return null; }

            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            if (!tex.LoadImage(bytes))
            {
                Log.LogWarning("LoadImage failed for " + pngPath);
                UnityEngine.Object.Destroy(tex);
                return null;
            }
            tex.Apply(false, false);

            // ---- auto-resize ----
            if (cfgAutoResize.Value && original != null)
            {
                int targetW = Mathf.Max(1, Mathf.RoundToInt(original.rect.width));
                int targetH = Mathf.Max(1, Mathf.RoundToInt(original.rect.height));

                if (tex.width != targetW || tex.height != targetH)
                {
                    int oldW = tex.width, oldH = tex.height;
                    var resized = ResizeTexture(tex, targetW, targetH, cfgPreserveAspect.Value);

                    if (resized != null && resized != tex)
                    {
                        UnityEngine.Object.Destroy(tex);
                        tex = resized;
                        wasResized = true;

                        if (cfgLogResize.Value)
                            Log.LogInfo("  resized " + Path.GetFileName(pngPath)
                                + ": " + oldW + "x" + oldH
                                + " -> " + targetW + "x" + targetH
                                + (cfgPreserveAspect.Value ? " (aspect preserved)" : " (stretched)"));
                    }
                    else if (cfgLogResize.Value)
                    {
                        Log.LogInfo("  resize skipped for " + Path.GetFileName(pngPath));
                    }
                }
            }

            Vector2 pivot = new Vector2(0.5f, 0.5f);
            float ppu = 100f;
            if (original != null)
            {
                ppu = original.pixelsPerUnit;
                if (original.rect.width > 0f && original.rect.height > 0f)
                {
                    pivot = new Vector2(
                        original.pivot.x / original.rect.width,
                        original.pivot.y / original.rect.height);
                }
            }

            return Sprite.Create(
                tex,
                new Rect(0f, 0f, tex.width, tex.height),
                pivot, ppu, 0u, SpriteMeshType.FullRect);
        }

        // CPU-side resize. Bilinear sampling via GetPixelBilinear handles both
        // down- and up-scaling cleanly for button-sized images. When
        // preserveAspect is true the source is scaled to fit inside the target
        // and centred on a fully-transparent canvas, matching the behaviour of
        // resize_to_match.py.
        private static Texture2D ResizeTexture(Texture2D src, int targetW, int targetH, bool preserveAspect)
        {
            if (src == null) return null;
            if (targetW <= 0 || targetH <= 0) return src;
            if (src.width == targetW && src.height == targetH) return src;

            if (!src.isReadable)
            {
                Log.LogWarning("Resize: source texture not readable; skipping resize.");
                return src;
            }

            var dst = new Texture2D(targetW, targetH, TextureFormat.RGBA32, false);
            dst.wrapMode = TextureWrapMode.Clamp;
            dst.filterMode = FilterMode.Bilinear;

            var pixels = new Color32[targetW * targetH];
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = new Color32(0, 0, 0, 0);

            int drawW = targetW, drawH = targetH;
            int offsetX = 0, offsetY = 0;

            if (preserveAspect)
            {
                float s = Mathf.Min((float)targetW / src.width, (float)targetH / src.height);
                drawW = Mathf.Max(1, Mathf.RoundToInt(src.width * s));
                drawH = Mathf.Max(1, Mathf.RoundToInt(src.height * s));
                offsetX = (targetW - drawW) / 2;
                offsetY = (targetH - drawH) / 2;
            }

            for (int y = 0; y < drawH; y++)
            {
                float v = (y + 0.5f) / drawH;
                int rowBase = (offsetY + y) * targetW;
                for (int x = 0; x < drawW; x++)
                {
                    float u = (x + 0.5f) / drawW;
                    pixels[rowBase + offsetX + x] = src.GetPixelBilinear(u, v);
                }
            }

            dst.SetPixels32(pixels);
            dst.Apply(false, false);
            return dst;
        }

        // ---------- per-frame sprite guard ----------

        private void LateUpdate()
        {
            if (!_initialized) return;
            if (!cfgEnabled.Value) return;
            if (_ourSprite.Count == 0) return;

            try
            {
                foreach (var kv in _ourSprite)
                {
                    var sr = kv.Key;
                    if (sr == null) continue;
                    if (_animated.Contains(sr)) continue;
                    if (sr.sprite != kv.Value) sr.sprite = kv.Value;
                }
            }
            catch { }
        }

        private void OnDestroy()
        {
            try
            {
                foreach (var kv in _origSprite)
                    if (kv.Key != null) kv.Key.sprite = kv.Value;
            }
            catch { }
        }

        private static IEnumerator Guard(IEnumerator inner, string label)
        {
            while (true)
            {
                object cur;
                try { if (!inner.MoveNext()) break; cur = inner.Current; }
                catch (Exception ex) { Log.LogError(label + " failed: " + ex); break; }
                yield return cur;
            }
        }
    }
}
