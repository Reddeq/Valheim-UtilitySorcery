using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Abilities.Shift
{
    internal sealed class OffensiveShiftConfig
    {
        internal ConfigEntry<bool> Enabled { get; }
        internal ConfigEntry<bool> TargetingEnabled { get; }
        internal ConfigEntry<int> UnlockCost { get; }
        internal ConfigEntry<float> BehindDistance { get; }
        internal ConfigEntry<float> BuffDuration { get; }
        internal ConfigEntry<float> AimHoldSeconds { get; }
        internal ConfigEntry<float> AimAssistAngle { get; }
        internal ConfigEntry<bool> AutoAttack { get; }
        internal ConfigEntry<bool> AttackMagnetism { get; }

        internal OffensiveShiftConfig(ConfigFile file)
        {
            BuffDuration = ConfigBindings.Server(file, SorceryConfigSections.Shift, "OffensiveShiftBuffDuration", 3f,
                new ConfigDescription("Seconds to use one melee attack after a successful rear teleport.", new AcceptableValueRange<float>(0.1f, 30)));
            Enabled = ConfigBindings.Server(file, SorceryConfigSections.Shift, "OffensiveShiftEnabled", true, new ConfigDescription("Enable the learned Offensive Shift modifier."));
            TargetingEnabled = ConfigBindings.Server(file, SorceryConfigSections.Shift, "OffensiveShiftTargetingEnabled", true, new ConfigDescription("Use the character directly under the crosshair; otherwise use ordinary Shift."));
            UnlockCost = ConfigBindings.Server(file, SorceryConfigSections.Shift, "OffensiveShiftUnlockCost", 5,
                new ConfigDescription("Trembling Dust consumed once to learn Offensive Shift.", new AcceptableValueRange<int>(1, 100)));
            BehindDistance = ConfigBindings.Server(file, SorceryConfigSections.Shift, "OffensiveShiftBehindDistance", 0.6f,
                new ConfigDescription("Distance behind the rear collider boundary, not the character centre.", new AcceptableValueRange<float>(0.5f, 4)));
            AimHoldSeconds = ConfigBindings.Server(file, SorceryConfigSections.Shift, "OffensiveShiftAimHoldSeconds", 0.25f,
                new ConfigDescription("Seconds the ability key must be held before rear-teleport aiming begins. A shorter tap always casts ordinary Shift.", new AcceptableValueRange<float>(0.1f, 1.5f)));
            AimAssistAngle = ConfigBindings.Server(file, SorceryConfigSections.Shift, "OffensiveShiftAimAssistAngle", 1.5f,
                new ConfigDescription("Cone half-angle in degrees for aim assist while holding. The centre ray keeps priority; 0 disables assist.", new AcceptableValueRange<float>(0f, 5f)));
            AutoAttack = ConfigBindings.Server(file, SorceryConfigSections.Shift, "OffensiveShiftAutoAttack", true,
                new ConfigDescription("Automatically swing the equipped melee weapon at the target after a successful rear teleport."));
            AttackMagnetism = ConfigBindings.Server(file, SorceryConfigSections.Shift, "OffensiveShiftAttackMagnetism", true,
                new ConfigDescription("While the automatic offensive-shift attack winds up, gently pull the local player toward a moving target so it stays within melee reach until the hit lands. Interrupted by movement input, jump, dodge, block, stagger, or losing the target. Only the local owner moves; vanilla transform sync replicates it."));
        }
    }
}
