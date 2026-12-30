using JetBrains.Annotations;
using Modding;

namespace SpeedrunMod.Modules;

[UsedImplicitly]
public abstract class FauxMod
{
    public bool DefaultState { get; } = true;
    internal bool IsLoaded { get; set; }

    protected FauxMod()
    {
    }

    protected FauxMod(bool enabled)
    {
        DefaultState = enabled;
    }

    [PublicAPI]
    internal void Log(object obj)
    {
        Modding.Logger.Log($"[SpeedrunMod : {GetType().Name}] - {obj}");
    }

    public virtual void Initialize()
    {
    }

    public virtual void Unload()
    {
    }
}
