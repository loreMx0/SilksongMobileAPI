using JetBrains.Annotations;
using Modding;
using UnityEngine;

namespace SpeedrunMod.Modules;

[UsedImplicitly]
public class Dev : FauxMod
{
    [SerializeToSetting]
    public static bool LogUnityErrors = true;

    [SerializeToSetting]
    public static bool EnableStacktrace = true;

    private static readonly Modding.ILogger UnityLogger = new SimpleLogger("UNITY");

    public override void Initialize()
    {
        if (EnableStacktrace)
        {
            Application.SetStackTraceLogType(LogType.Exception, StackTraceLogType.Full);
        }
        if (LogUnityErrors)
        {
            Application.logMessageReceived += HandleLog;
        }
    }

    public override void Unload()
    {
        Application.logMessageReceived -= HandleLog;
    }

    private static void HandleLog(string condition, string stacktrace, LogType type)
    {
        if (type == LogType.Exception)
        {
            UnityLogger.LogError(condition);
            UnityLogger.LogError(stacktrace);
        }
    }
}
