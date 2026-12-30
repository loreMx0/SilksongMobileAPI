using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Modding;
using SpeedrunMod.Modules;

namespace SpeedrunMod;

public class SpeedrunMod : Mod, ITogglableMod, IMod, ILogger, IGlobalSettings<Settings>
{
    private readonly List<FauxMod> _fauxMods = new List<FauxMod>();

    internal static Settings GlobalSettings { get; private set; } = new Settings();

    public SpeedrunMod()
        : base("SpeedrunMod")
    {
    }

    public override int LoadPriority()
    {
        return int.MaxValue;
    }

    public void OnLoadGlobal(Settings s)
    {
        GlobalSettings = s ?? GlobalSettings;
    }

    public Settings OnSaveGlobal()
    {
        return GlobalSettings;
    }

    public override void Initialize()
    {
        Unload();
        _fauxMods.Clear();

        foreach (Type item in from x in Settings.GetLoadableTypes(Assembly.GetAssembly(typeof(SpeedrunMod)))
            where x != null && x.IsSubclassOf(typeof(FauxMod)) && !x.IsAbstract
            select x)
        {
            try
            {
                FauxMod fauxMod = (FauxMod)Activator.CreateInstance(item);
                bool flag = item.GetMethod("Unload")?.DeclaringType == typeof(FauxMod);
                if (!GlobalSettings.EnabledModules.TryGetValue(item.Name, out var value))
                {
                    value = fauxMod.DefaultState;
                    GlobalSettings.EnabledModules.Add(item.Name, value);
                }
                if (flag)
                {
                    value = true;
                }
                if (value)
                {
                    fauxMod.Initialize();
                    fauxMod.IsLoaded = true;
                }
                _fauxMods.Add(fauxMod);
            }
            catch (Exception ex)
            {
                LogError($"Failed to initialize module {item.Name}: {ex}");
            }
        }
    }

    public void Unload()
    {
        foreach (FauxMod item in _fauxMods.Where((FauxMod x) => x.IsLoaded))
        {
            try
            {
                item.Unload();
                item.IsLoaded = false;
            }
            catch (Exception ex)
            {
                LogError($"Failed to unload module {item.GetType().Name}: {ex}");
            }
        }
    }

    public override string GetVersion()
    {
        return "0.2-mobile";
    }
}
