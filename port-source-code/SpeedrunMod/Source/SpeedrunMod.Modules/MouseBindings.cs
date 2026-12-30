using JetBrains.Annotations;

namespace SpeedrunMod.Modules;

[UsedImplicitly]
public class MouseBindings : FauxMod
{
    public MouseBindings()
        : base(enabled: false)
    {
    }

    public override void Initialize()
    {
        // Safe no-op on Android mobile: hooking InputHandler.AddKeyBinding with desktop InControl MouseBindingSource
        // throws MissingMethodException inside InputHandler.Start() and disables Android touch controls!
    }

    public override void Unload()
    {
    }
}
