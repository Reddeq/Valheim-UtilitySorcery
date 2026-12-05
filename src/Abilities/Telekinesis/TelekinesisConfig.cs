using ReddeqsUtilitySorcery.Core;
using BepInEx.Configuration;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal sealed class TelekinesisConfig
    {
        internal readonly TuningValue<bool> Enabled = new TuningValue<bool>(true);
        internal readonly TuningValue<string> AllowedResourcePrefabs = new TuningValue<string>("");
        internal readonly ConfigEntry<bool> ExperimentalLivingRagdoll;
        internal readonly ConfigEntry<bool> NetworkDebugLogging;
        internal readonly TuningValue<float> WeaponMinimumDamage = new TuningValue<float>(40);
        internal readonly TuningValue<float> AmmoDamageMultiplier = new TuningValue<float>(0.55f);
        internal readonly TuningValue<float> MiscBaseDamage = new TuningValue<float>(5);
        internal readonly TuningValue<float> MiscMassDamageScale = new TuningValue<float>(3);
        internal readonly TuningValue<float> MiscMaximumDamage = new TuningValue<float>(35);
        internal readonly TuningValue<float> QuickDamageMultiplier = new TuningValue<float>(1.25f);
        internal readonly TuningValue<float> NetworkTimeout = new TuningValue<float>(8);
        internal readonly TuningValue<float> XPPerSecond = new TuningValue<float>(0.1f);
        internal readonly TuningValue<float> MaximumHoldXPPerSession = new TuningValue<float>(3);
        internal readonly TuningValue<float> MinimumHoldDistance = new TuningValue<float>(2);
        internal readonly TuningValue<float> ScrollDistanceStep = new TuningValue<float>(1);
        internal readonly TuningValue<float> VerticalHoldMaximumGain = new TuningValue<float>(3);
        internal readonly TuningValue<float> VerticalHoldFullGainDegrees = new TuningValue<float>(20);
        internal readonly TuningValue<float> BaseControlForce = new TuningValue<float>(12);
        internal readonly TuningValue<float> MassInfluence = new TuningValue<float>(0.65f);
        internal readonly TuningValue<float> MassReference = new TuningValue<float>(20);
        internal readonly TuningValue<float> MaximumMovementSpeed = new TuningValue<float>(11);
        internal readonly TuningValue<float> MaximumAcceleration = new TuningValue<float>(27);
        internal readonly TuningValue<float> Damping = new TuningValue<float>(7);
        internal readonly TuningValue<float> CargoMassMultiplier = new TuningValue<float>(1);
        internal readonly TuningValue<float> PassengerMassMultiplier = new TuningValue<float>(1);
        internal readonly TuningValue<float> BaseThrowPower = new TuningValue<float>(25);
        internal readonly TuningValue<float> ThrowMassInfluence = new TuningValue<float>(0.65f);
        internal readonly TuningValue<float> ThrowVelocityLimit = new TuningValue<float>(40);
        internal readonly TuningValue<float> MinimumImpactSpeed = new TuningValue<float>(2);
        internal readonly TuningValue<float> CharacterDamageMultiplier = new TuningValue<float>(1);
        internal readonly TuningValue<float> StructureDamageMultiplier = new TuningValue<float>(0.5f);
        internal readonly TuningValue<float> ResourceDamageMultiplier = new TuningValue<float>(1);
        internal readonly TuningValue<float> XPPerThrow = new TuningValue<float>(0.5f);
        internal readonly TuningValue<float> ProjectileLifetime = new TuningValue<float>(10);
        internal readonly TuningValue<float> RepeatImpactInterval = new TuningValue<float>(0.25f);

        internal TelekinesisConfig(ConfigFile file)
        {
            ExperimentalLivingRagdoll = ConfigBindings.Server(file, SorceryConfigSections.Compatibility, "ExperimentalLivingRagdoll", true,
                "Enable living ragdoll for compatible hostile creatures. Disable for compatibility; server-authoritative.");
            NetworkDebugLogging = file.Bind(SorceryConfigSections.Debug, "NetworkLogging", false,
                "Log local network session transitions, not frame updates.");
        }

        internal float Range(int power) => AbilityBalance.Calculate(AbilityIds.Telekinesis, null, power, 0).Range;
        internal float ControlSpeed(int power) => MaximumMovementSpeed.Value
            + AbilityBalance.Calculate(AbilityIds.Telekinesis, null, power, 0).ControlSpeedBonus;
        internal float ControlAcceleration(int power) => MaximumAcceleration.Value
            + AbilityBalance.Calculate(AbilityIds.Telekinesis, null, power, 0).ControlAccelerationBonus;
        // Selected power is legacy network state and never affects physics.
        internal float ThrowSpeedLimit(int power) => ThrowVelocityLimit.Value;
    }
}
