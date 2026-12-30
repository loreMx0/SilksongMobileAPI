using System.Collections.Generic;

namespace PaleAutomaton;

public static class StateData
{
    private static readonly HashSet<string> parryableStates =
    [
        "Dive",
        "DashStab Dash",
        "Stab 1",
        "Stab 2",
        "Stab 3",
        "Stab 4",
        "Stab End",
        "Stab End 2",
        "Dash Slash 1",
        "Dash Slash 2",
        "Dash Slash End",
        "Rising Slash",
        "Rising Slash Followup",
        "Rapid Slash Dash",
        "RapidSlash",
        "CrossSlash 1",
        "CrossSlash 2",
    ];
    public static bool IsInParryableState()
    {
        if (PaleAutomatonPlugin.controlFsm == null) return false;
        var st = PaleAutomatonPlugin.controlFsm.ActiveStateName;
        if (parryableStates.Contains(st)) return true;
        if (PaleAutomatonPlugin.PHASE_2 && st == "Dash Slash Antic") return true;
        return false;
    }
}
