using BepInEx.Configuration;

namespace AeternalEverwatcher;

public static class Settings
{
    public static bool SAND_WAVE_TELEGRAPH = true;
    public static bool NORMAL_COMBAT = false;
    public static int NORMAL_HP = 900;
    public static int NORMAL_PHASE_2_QUOTA = 700;
    public static int NORMAL_PHASE_3_QUOTA = 400;
    public static bool ON_DAMAGE_FREEZE = false;
    public static bool DISABLE_WIND_EFFECTS = true;
    public static float SAND_EFFECTS_BRIGHTNESS = 1f;
    public static bool BOSS_AND_PLAYER_ABOVE_SAND = true;
    public static float PARRY_TIME_FREEZE = 5f;
    public static int PHASE_2_QUOTA = 25;
    public static int PHASE_3_QUOTA = 75;
    public static int END_FIGHT_QUOTA = 130;
    public static int DESPERATION_PHASE_LENGTH = 50;

    public static void SetupSettings(ConfigFile Config)
    {
        SAND_EFFECTS_BRIGHTNESS = Config.Bind(
            "Visual Effects",
            "Sand Effects Brightness",
            1f,
            "By default i raise the brightness of the sand effects, and then multiply that by this value."
        ).Value;
        var bossAboveSandEntry = Config.Bind(
            "Visual Effects",
            "Boss And Player Above Sand",
            true,
            "Turn this on if you want to put the boss and player above all sand effects."
        );
        SAND_WAVE_TELEGRAPH = Config.Bind(
            "Visual Effects",
            "Sand Wave Telegraph",
            true,
            "Turn on or off sand wave telegraphy."
        ).Value;
        var disableWindEntry = Config.Bind(
            "Visual Effects",
            "Disable Wind Effects",
            true,
            "Disables the wind effects in the background and foreground."
        );
        var parryFreezeEntry = Config.Bind(
            "Accessibility",
            "Parry Time Freeze",
            5f,
            "Use this to change the parry time freeze (-1 for default)."
        );
        var defaultsMigrated = Config.Bind(
            "Accessibility",
            "Defaults Migrated V2",
            false,
            "Internal one-time flag to apply updated default settings."
        );
        if (!defaultsMigrated.Value)
        {
            bossAboveSandEntry.Value = true;
            disableWindEntry.Value = true;
            if (parryFreezeEntry.Value < 0f) parryFreezeEntry.Value = 5f;
            defaultsMigrated.Value = true;
            try { Config.Save(); } catch { }
        }
        BOSS_AND_PLAYER_ABOVE_SAND = bossAboveSandEntry.Value;
        DISABLE_WIND_EFFECTS = disableWindEntry.Value;
        PARRY_TIME_FREEZE = parryFreezeEntry.Value;
        ON_DAMAGE_FREEZE = Config.Bind(
            "Accessibility",
            "On Damage Freeze",
            false,
            "Help keep rhythm when taking damage."
        ).Value;
        PHASE_2_QUOTA = Config.Bind(
            "Bossfight Settings",
            "Phase 2 Quota",
            25,
            "Quota of parries to trigger phase 2."
        ).Value;
        PHASE_3_QUOTA = Config.Bind(
            "Bossfight Settings",
            "Phase 3 Quota",
            75,
            "Quota of parries to trigger phase 3."
        ).Value;
        END_FIGHT_QUOTA = Config.Bind(
            "Bossfight Settings",
            "Fight End Quota",
            130,
            "Quota of parries to trigger the fight end."
        ).Value;
        DESPERATION_PHASE_LENGTH = Config.Bind(
            "Bossfight Settings",
            "Desperation Phase Length",
            50,
            "For each unit here, 2 coral spears spawn every 0.15 seconds."
        ).Value;
        NORMAL_COMBAT = Config.Bind(
            "Normal Combat Mode",
            "Normal Combat Mode",
            false,
            "Turns on/off normal combat (attack normally without needing parry quota)."
        ).Value;
        NORMAL_HP = Config.Bind(
            "Normal Combat Mode",
            "Normal Combat HP",
            900,
            "Sets the initial hp in normal combat mode."
        ).Value;
        NORMAL_PHASE_2_QUOTA = Config.Bind(
            "Normal Combat Mode",
            "Normal Combat Phase 2 HP",
            700,
            "Sets the Phase 2 transition hp in normal combat mode."
        ).Value;
        NORMAL_PHASE_3_QUOTA = Config.Bind(
            "Normal Combat Mode",
            "Normal Combat Phase 3 HP",
            400,
            "Sets the phase 3 transition hp in normal combat mode."
        ).Value;
    }
}
