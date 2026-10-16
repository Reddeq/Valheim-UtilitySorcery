using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Abilities.Blink
{
    internal sealed class OffensiveShiftConfig
    {
        internal const string Id = "offensiveShift";
        internal const string Name = "$us_offensive_shift";
        internal const string Description = "$us_offensive_shift_description";
        internal ConfigEntry<bool> Enabled { get; }
        internal ConfigEntry<bool> TargetingEnabled { get; }
        internal ConfigEntry<int> UnlockCost { get; }
        internal ConfigEntry<float> BehindDistance { get; }
        internal OffensiveShiftConfig(ConfigFile file)
        {
            Enabled = ConfigBindings.Server(file, "Blink", "OffensiveShiftEnabled", true, new ConfigDescription("Enable the learned Offensive Shift modifier."));
            TargetingEnabled = ConfigBindings.Server(file, "Blink", "OffensiveShiftTargetingEnabled", true, new ConfigDescription("Use the character directly under the crosshair; otherwise use ordinary Shift."));
            UnlockCost = ConfigBindings.Server(file, "Blink", "OffensiveShiftUnlockCost", 5,
                new ConfigDescription("Shift Rune Hides consumed once to learn Offensive Shift.", new AcceptableValueRange<int>(1, 100)));
            BehindDistance = ConfigBindings.Server(file, "Blink", "OffensiveShiftBehindDistance", 1.5f,
                new ConfigDescription("Distance behind the rear collider boundary, not the character centre.", new AcceptableValueRange<float>(0.5f, 4)));
        }
    }
}
