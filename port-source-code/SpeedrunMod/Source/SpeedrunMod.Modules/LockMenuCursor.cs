using JetBrains.Annotations;

namespace SpeedrunMod.Modules;

[UsedImplicitly]
public class LockMenuCursor : FauxMod
{
    public LockMenuCursor()
        : base(enabled: false)
    {
    }

    public override void Initialize()
    {
        // Safe no-op on Android mobile touch screen
    }

    public override void Unload()
    {
    }
}
