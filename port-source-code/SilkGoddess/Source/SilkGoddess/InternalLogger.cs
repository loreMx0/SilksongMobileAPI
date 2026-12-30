using BepInEx.Logging;
using UnityEngine;

namespace SilkGoddess;

internal static class InternalLogger
{
	internal static ManualLogSource? Logger;

	internal static void LogFine(string message)
	{
		ManualLogSource logger = Logger;
		if (logger != null)
		{
			logger.LogDebug((object)message);
		}
	}

	internal static void LogDebug(string message)
	{
		ManualLogSource logger = Logger;
		if (logger != null)
		{
			logger.LogInfo((object)message);
		}
		Debug.Log((object)message);
	}

	internal static void Log(string message)
	{
		ManualLogSource logger = Logger;
		if (logger != null)
		{
			logger.LogMessage((object)message);
		}
		Debug.Log((object)message);
	}

	internal static void LogWarn(string message)
	{
		ManualLogSource logger = Logger;
		if (logger != null)
		{
			logger.LogWarning((object)message);
		}
		Debug.LogWarning((object)message);
	}

	internal static void LogError(string message)
	{
		ManualLogSource logger = Logger;
		if (logger != null)
		{
			logger.LogError((object)message);
		}
		Debug.LogError((object)message);
	}

	internal static void LogFatal(string message)
	{
		ManualLogSource logger = Logger;
		if (logger != null)
		{
			logger.LogFatal((object)message);
		}
		Debug.LogError((object)message);
	}
}
