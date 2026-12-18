// ============================================================================
// CecilRuntimeRewriter.cs
// Runtime loader and reflection bridge for the embedded Mono.Cecil library and
// SilksongMobileAPI.CecilCore IL rewriting engine. Decompresses both assemblies
// from EmbeddedPayloads at startup and dispatches PC mod DLL rewriting, dynamic
// hook-pair generation, fast field-ref delegates, and unified FsmUtil synthesis.
// ============================================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using HarmonyLib;

namespace SilksongMobileAPI
{
    /// <summary>
    /// Lazily unpacks the embedded Mono.Cecil and CecilCore assemblies into the
    /// AppDomain and forwards runtime IL rewriting, hook generation, field-ref
    /// emission, and Silksong.FsmUtil synthesis calls to <c>CecilEngine</c>.
    /// </summary>
    public static class CecilRuntimeRewriter
    {
        // Guard flag ensuring the embedded GZip assemblies are decompressed and bound only once.
        private static bool _initialized;
        // Cached MethodInfo handles bound via reflection to SilksongMobileAPI.CecilCore.CecilEngine.
        private static MethodInfo _rewriteAssemblyBytesMethod;
        private static MethodInfo _emitDynamicHookPairMethod;
        private static MethodInfo _emitFieldRefMethod;
        private static MethodInfo _emitStaticFieldRefMethod;
        private static MethodInfo _synthesizeUnifiedFsmUtilMethod;

        /// <summary>
        /// Decompresses <see cref="EmbeddedPayloads.MonoCecilGZip"/> and
        /// <see cref="EmbeddedPayloads.CecilCoreGZip"/> on first use, loads both
        /// assemblies into the current AppDomain, and binds static entry points on
        /// <c>SilksongMobileAPI.CecilCore.CecilEngine</c>.
        /// </summary>
        public static void EnsureInitialized()
        {
            if (_initialized) return;

            try
            {
                // Load sanitized Mono.Cecil first because CecilCore depends on its types.
                byte[] cecilBytes = DecompressGZip(EmbeddedPayloads.MonoCecilGZip);
                var cecilAsm = Assembly.Load(cecilBytes);
                SilksongMobileAPIPlugin.LogDiagnosticInfo($"Loaded sanitized Mono.Cecil ({cecilBytes.Length} bytes) from in-memory GZip payload.");

                // Load the embedded IL rewriting engine compiled separately as CecilCore.
                byte[] coreBytes = DecompressGZip(EmbeddedPayloads.CecilCoreGZip);
                var coreAsm = Assembly.Load(coreBytes);
                SilksongMobileAPIPlugin.LogDiagnosticInfo($"Loaded SilksongMobileAPI.CecilCore ({coreBytes.Length} bytes) from in-memory GZip payload.");

                // Bind each public static entry point on CecilEngine without taking a compile-time reference.
                var engineType = coreAsm.GetType("SilksongMobileAPI.CecilCore.CecilEngine", false);
                if (engineType != null)
                {
                    _rewriteAssemblyBytesMethod = engineType.GetMethod("RewritePCModAssembly", BindingFlags.Static | BindingFlags.Public);
                    _emitDynamicHookPairMethod = engineType.GetMethod("EmitDynamicHookPair", BindingFlags.Static | BindingFlags.Public);
                    _emitFieldRefMethod = engineType.GetMethod("EmitFieldRefGetterMethod", BindingFlags.Static | BindingFlags.Public);
                    _emitStaticFieldRefMethod = engineType.GetMethod("EmitStaticFieldRefGetterMethod", BindingFlags.Static | BindingFlags.Public);
                    _synthesizeUnifiedFsmUtilMethod = engineType.GetMethod("SynthesizeUnifiedFsmUtilAssembly", BindingFlags.Static | BindingFlags.Public);
                    if (_rewriteAssemblyBytesMethod != null)
                    {
                        _initialized = true;
                        SilksongMobileAPIPlugin.LogDiagnosticInfo("Bound SilksongMobileAPI.CecilCore engine.");
                    }
                    else
                    {
                        SilksongMobileAPIPlugin.LogDiagnosticError("[CecilRuntimeRewriter] Bound CecilEngine type but RewritePCModAssembly method was not found.");
                    }
                }
            }
            catch (Exception ex)
            {
                SilksongMobileAPIPlugin.LogDiagnosticError($"[CecilRuntimeRewriter] Initialization failed: {ex}");
            }
        }

        /// <summary>
        /// Rewrites a desktop/PC BepInEx mod DLL in memory via <c>CecilEngine.RewritePCModAssembly</c>
        /// so missing .NET Standard 2.1, Harmony, MonoMod, and Unity 6 APIs redirect to IRIS bridges.
        /// Falls back to <paramref name="rawDllBytes"/> if rewriting fails or returns null.
        /// </summary>
        public static byte[] RewritePCModDll(byte[] rawDllBytes, string dllPath)
        {
            EnsureInitialized();
            if (_rewriteAssemblyBytesMethod == null || rawDllBytes == null) return rawDllBytes;

            try
            {
                // Invoke CecilEngine to apply all IL compatibility rewrites and disk caching.
                var res = _rewriteAssemblyBytesMethod.Invoke(null, new object[] { rawDllBytes, dllPath }) as byte[];
                return res ?? rawDllBytes;
            }
            catch (TargetInvocationException tie)
            {
                // Unwrap reflection TargetInvocationException so logs show the true Cecil failure.
                SilksongMobileAPIPlugin.LogDiagnosticError($"[CecilRuntimeRewriter] RewritePCModDll error for {Path.GetFileName(dllPath)}: {tie.InnerException ?? tie}");
                return rawDllBytes;
            }
            catch (Exception ex)
            {
                SilksongMobileAPIPlugin.LogDiagnosticError($"[CecilRuntimeRewriter] RewritePCModDll error for {Path.GetFileName(dllPath)}: {ex}");
                return rawDllBytes;
            }
        }

        /// <summary>
        /// Dynamically generates and loads an AOT/HybridCLR-compatible Harmony prefix/postfix
        /// hook method pair for <paramref name="targetMethod"/> bound to hook chain <paramref name="chainId"/>.
        /// Used as a fallback when <see cref="PrecompiledHookPool"/> has no matching signature slot.
        /// </summary>
        public static bool TryBuildDynamicHookPair(int chainId, MethodBase targetMethod, out MethodInfo prefixHook, out MethodInfo postfixHook)
        {
            prefixHook = null;
            postfixHook = null;
            EnsureInitialized();
            if (_emitDynamicHookPairMethod == null || targetMethod == null) return false;

            try
            {
                // Out parameters are passed in an object[] array and read back from indices 2 and 3.
                var args = new object[] { chainId, targetMethod, null, null };
                bool ok = (bool)_emitDynamicHookPairMethod.Invoke(null, args);
                if (ok)
                {
                    prefixHook = args[2] as MethodInfo;
                    postfixHook = args[3] as MethodInfo;
                    return prefixHook != null && postfixHook != null;
                }
            }
            catch (Exception ex)
            {
                var inner = (ex is TargetInvocationException tie && tie.InnerException != null) ? tie.InnerException : ex;
                SilksongMobileAPIPlugin.LogDiagnosticWarn($"[CecilRuntimeRewriter] TryBuildDynamicHookPair({targetMethod.DeclaringType?.Name}.{targetMethod.Name}) failed: {inner.Message}");
            }
            return false;
        }

        /// <summary>
        /// Builds a Harmony <see cref="FieldRef{T, F}"/> delegate that returns a managed <c>ref F</c>
        /// to instance field <paramref name="field"/> on <typeparamref name="T"/> via a Cecil-emitted helper assembly.
        /// </summary>
        public static bool TryBuildFieldRefDelegate<T, F>(FieldInfo field, out FieldRef<T, F> del)
        {
            del = null;
            EnsureInitialized();
            if (_emitFieldRefMethod == null || field == null) return false;

            try
            {
                var getterMi = _emitFieldRefMethod.Invoke(null, new object[] { typeof(T), typeof(F), field }) as MethodInfo;
                if (getterMi != null)
                {
                    del = (FieldRef<T, F>)Delegate.CreateDelegate(typeof(FieldRef<T, F>), getterMi);
                    return del != null;
                }
            }
            catch (System.Exception __apiEx_1) { SilksongMobileAPI.SilksongMobileAPIPlugin.LogApiCatch("CecilRuntimeRewriter", "L114", __apiEx_1); }
            return false;
        }

        /// <summary>
        /// Builds a Harmony <see cref="FieldRef{F}"/> delegate returning a managed <c>ref F</c>
        /// to static field <paramref name="field"/> via a Cecil-emitted helper assembly.
        /// </summary>
        public static bool TryBuildStaticFieldRefDelegate<F>(FieldInfo field, out FieldRef<F> del)
        {
            del = null;
            EnsureInitialized();
            if (_emitStaticFieldRefMethod == null || field == null) return false;

            try
            {
                var getterMi = _emitStaticFieldRefMethod.Invoke(null, new object[] { typeof(F), field }) as MethodInfo;
                if (getterMi != null)
                {
                    del = (FieldRef<F>)Delegate.CreateDelegate(typeof(FieldRef<F>), getterMi);
                    return del != null;
                }
            }
            catch (System.Exception __apiEx_2) { SilksongMobileAPI.SilksongMobileAPIPlugin.LogApiCatch("CecilRuntimeRewriter", "L133", __apiEx_2); }
            return false;
        }

        /// <summary>
        /// Decompresses an embedded GZip byte payload into raw assembly bytes.
        /// </summary>
        private static byte[] DecompressGZip(byte[] gzBytes)
        {
            using (var msIn = new MemoryStream(gzBytes, writable: false))
            using (var gz = new GZipStream(msIn, CompressionMode.Decompress))
            using (var msOut = new MemoryStream())
            {
                gz.CopyTo(msOut);
                return msOut.ToArray();
            }
        }

        /// <summary>
        /// Synthesizes and loads a unified <c>Silksong.FsmUtil</c> compatibility assembly into
        /// the AppDomain so mods compiled against either v0.3.17 or mobile-fork signatures resolve cleanly.
        /// </summary>
        public static void EnsureUnifiedFsmUtilLoaded(string mainApiDllPath)
        {
            EnsureInitialized();
            if (_synthesizeUnifiedFsmUtilMethod == null) return;
            try
            {
                var synthMi = _synthesizeUnifiedFsmUtilMethod;
                if (synthMi != null)
                {
                    byte[] fsmBytes = synthMi.Invoke(null, new object[] { mainApiDllPath }) as byte[];
                    if (fsmBytes != null && fsmBytes.Length > 64)
                    {
                        Assembly.Load(fsmBytes);
                        SilksongMobileAPIPlugin.LogDiagnosticInfo($"[UnifiedFsmUtil] Loaded unified Silksong.FsmUtil v0.3.17 + Mobile Fork assembly into AppDomain ({fsmBytes.Length} bytes).");
                    }
                }
            }
            catch (Exception ex)
            {
                SilksongMobileAPIPlugin.LogDiagnosticWarn($"[UnifiedFsmUtil] Load notice: {ex.Message}");
            }
        }
    }
}
