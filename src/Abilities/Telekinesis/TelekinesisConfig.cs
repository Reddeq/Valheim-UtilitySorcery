using ReddeqsUtilitySorcery.Core;
using BepInEx.Configuration;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal sealed class TelekinesisConfig
    {
        internal readonly ConfigEntry<bool> Enabled;
        internal readonly ConfigEntry<bool> ExperimentalLivingRagdoll;
        internal readonly ConfigEntry<bool> NetworkDebugLogging;
        internal readonly ConfigEntry<float> NetworkTimeout;
        internal readonly ConfigEntry<float> WeaponMinimumDamage,AmmoDamageMultiplier,MiscBaseDamage,MiscMassDamageScale,MiscMaximumDamage,QuickDamageMultiplier;
        internal readonly ConfigEntry<string> AllowedResourcePrefabs;
        internal readonly ConfigEntry<float> XPPerSecond, MaximumHoldXPPerSession;
        internal readonly ConfigEntry<float> VerticalHoldMaximumGain, VerticalHoldFullGainDegrees;
        internal readonly ConfigEntry<float> MinimumHoldDistance, ScrollDistanceStep, BaseControlForce,
            MassInfluence, MassReference, MaximumMovementSpeed,
            MaximumAcceleration, Damping, CargoMassMultiplier, PassengerMassMultiplier;
        internal readonly ConfigEntry<float> BaseThrowPower,
            ThrowMassInfluence, ThrowVelocityLimit, BaseDamageMultiplier,
            DamageMassExponent, MinimumImpactSpeed, MaximumImpactDamage, CharacterDamageMultiplier,
            StructureDamageMultiplier, ResourceDamageMultiplier, EquipmentDurabilityMultiplier,
            DurabilityLossMinimumPercent, DurabilityLossMaximumPercent, DurabilityLossPercentPerDamage,
            StackLossMinimumFraction, StackLossMaximumFraction, StackLossReferenceDamage, XPPerThrow,
            ProjectileLifetime, RepeatImpactInterval;

        internal TelekinesisConfig(ConfigFile file)
        {
            WeaponMinimumDamage=Bind(file,"WeaponMinimumDamage",40,0,10000,"Minimum native weapon damage before the Quick Throw bonus; original damage type ratios are retained.");
            AmmoDamageMultiplier=Bind(file,"AmmoDamageMultiplier",0.55f,0,10,"Native arrow/bolt damage multiplier; no bow or crossbow damage is added.");
            MiscBaseDamage=Bind(file,"MiscBaseDamage",5,0,1000,"Base blunt damage for non-offensive items and physical objects.");
            MiscMassDamageScale=Bind(file,"MiscMassDamageScale",3,0,100,"Blunt damage added per square root of unit mass.");
            MiscMaximumDamage=Bind(file,"MiscMaximumDamage",35,0,10000,"Maximum physical-model base damage before the Quick Throw bonus.");
            QuickDamageMultiplier=Bind(file,"QuickDamageMultiplier",1.25f,1,4,"Fixed Quick Throw damage multiplier, independent of power level.");
            Enabled = file.Bind(SorceryConfigSections.Telekinesis, "Enabled", true,
                new ConfigDescription("Enable Telekinesis captures.", null, new ConfigurationManagerAttributes { IsAdminOnly = true }));
            ExperimentalLivingRagdoll = file.Bind(SorceryConfigSections.Telekinesis, "ExperimentalLivingRagdoll", true,
                new ConfigDescription("Experimental living ragdoll for automatically discovered compatible hostile creature prefabs. Server authorizes; install the same branch build on all peers. Disable for original stagger and movement.", null, new ConfigurationManagerAttributes { IsAdminOnly = true }));
            NetworkTimeout = Bind(file, "NetworkTimeout", 8, 3, 30, "Seconds before an unresponsive network session is cancelled.");
            NetworkDebugLogging = file.Bind(SorceryConfigSections.Telekinesis, "NetworkDebugLogging", false,
                new ConfigDescription("Log network session transitions (not frame updates).", null, new ConfigurationManagerAttributes { IsAdminOnly = true }));
            AllowedResourcePrefabs = file.Bind(SorceryConfigSections.Telekinesis, "AllowedResourcePrefabs", "",
                new ConfigDescription("Optional comma-separated Destructible resource prefabs allowed in addition to ordinary wood/stone drops. Tool tier and ore restrictions still apply.", null, new ConfigurationManagerAttributes { IsAdminOnly = true }));
            XPPerSecond = Bind(file, "XpPerSecond", 0.1f, 0, 10, "Native skill XP per successful second, granted once on release.");
            MaximumHoldXPPerSession = Bind(file, "MaximumHoldXpPerSession", 3, 0, 100, "Maximum holding XP per session.");
            MinimumHoldDistance = Bind(file, "MinimumHoldDistance", 2, 0.5f, 20, "Minimum target distance; clamped to current range.");
            ScrollDistanceStep = Bind(file, "ScrollDistanceStep", 1, 0.1f, 10, "Metres per wheel step.");
            VerticalHoldMaximumGain = Bind(file, "VerticalHoldMaximumGain", 3, 1, 6, "Maximum relative pitch sensitivity multiplier for newly captured objects.");
            VerticalHoldFullGainDegrees = Bind(file, "VerticalHoldFullGainDegrees", 20, 1, 90, "Pitch change in degrees at which the maximum vertical hold sensitivity is reached.");
            BaseControlForce = Bind(file, "BaseControlForce", 12, 0.1f, 100, "Position gain at reference mass (acceleration per metre).");
            MassInfluence = Bind(file, "MassInfluence", 0.65f, 0.1f, 2, "Exponent reducing response as effective mass increases.");
            MassReference = Bind(file, "MassReference", 20, 0.1f, 1000, "Reference mass in kilograms.");
            MaximumMovementSpeed = Bind(file, "MaximumMovementSpeed", 11, 0.5f, 30, "Maximum commanded speed in m/s (no power progression). External impacts are braked with limited force.");
            MaximumAcceleration = Bind(file, "MaximumAcceleration", 27, 1, 100, "Maximum control acceleration at reference mass in m/s squared (no power progression). Gravity compensation is separate.");
            Damping = Bind(file, "Damping", 7, 0.1f, 50, "Linear velocity damping at reference mass. Never damps angular velocity.");
            CargoMassMultiplier = Bind(file, "CargoMassMultiplier", 1, 0.1f, 10, "Cargo weight contribution to effective transport mass.");
            PassengerMassMultiplier = Bind(file, "PassengerMassMultiplier", 1, 0.1f, 10, "Passenger body and carried inventory mass contribution.");
            BaseThrowPower = Bind(file, "BaseThrowPower", 25, 0.1f, 100, "Impulse velocity gain at reference mass in metres per second.");
            ThrowMassInfluence = Bind(file, "ThrowMassInfluence", 0.65f, 0.1f, 2, "Mass response exponent for throwing only.");
            ThrowVelocityLimit = Bind(file, "ThrowVelocityLimit", 40, 1, 100, "Maximum resulting speed from the launch impulse.");
            BaseDamageMultiplier = Bind(file, "BaseDamageMultiplier", 0.15f, 0, 10, "Legacy compatibility setting; unused by the current throw damage and launch expenditure model.");
            DamageMassExponent = Bind(file, "DamageMassExponent", 0.5f, 0, 1, "Legacy compatibility setting; unused by the current throw damage and launch expenditure model.");
            MinimumImpactSpeed = Bind(file, "MinimumImpactSpeed", 2, 0.1f, 30, "Minimum normal relative contact speed for damage.");
            MaximumImpactDamage = Bind(file, "MaximumImpactDamage", 250, 0, 10000, "Legacy compatibility setting; unused by the current throw damage and launch expenditure model.");
            CharacterDamageMultiplier = Bind(file, "CharacterDamageMultiplier", 1, 0, 10, "Damage multiplier against characters, including permitted PvP targets.");
            StructureDamageMultiplier = Bind(file, "StructureDamageMultiplier", 0.5f, 0, 10, "Damage multiplier against permitted structures.");
            ResourceDamageMultiplier = Bind(file, "ResourceDamageMultiplier", 1, 0, 10, "Damage multiplier against permitted natural targets.");
            EquipmentDurabilityMultiplier = Bind(file, "EquipmentDurabilityMultiplier", 1, 0, 10, "Legacy compatibility setting; unused by the current throw damage and launch expenditure model.");
            DurabilityLossMinimumPercent = Bind(file, "DurabilityLossMinimumPercent", 4, 0, 100, "Legacy compatibility setting; unused by the current throw damage and launch expenditure model.");
            DurabilityLossMaximumPercent = Bind(file, "DurabilityLossMaximumPercent", 25, 0, 100, "Legacy compatibility setting; unused by the current throw damage and launch expenditure model.");
            DurabilityLossPercentPerDamage = Bind(file, "DurabilityLossPercentPerDamage", 0.1f, 0, 10, "Legacy compatibility setting; unused by the current throw damage and launch expenditure model.");
            StackLossMinimumFraction = Bind(file, "StackLossMinimumFraction", 0.05f, 0, 1, "Legacy compatibility setting; unused by the current throw damage and launch expenditure model.");
            StackLossMaximumFraction = Bind(file, "StackLossMaximumFraction", 0.5f, 0, 1, "Legacy compatibility setting; unused by the current throw damage and launch expenditure model.");
            StackLossReferenceDamage = Bind(file, "StackLossReferenceDamage", 60, 0.1f, 10000, "Legacy compatibility setting; unused by the current throw damage and launch expenditure model.");
            XPPerThrow = Bind(file, "XpPerThrow", 0.5f, 0, 100, "Native skill XP per successful launch, including a miss.");
            ProjectileLifetime = Bind(file, "ProjectileLifetime", 10, 0.5f, 30, "Maximum seconds with additional projectile damage.");
            RepeatImpactInterval = Bind(file, "RepeatImpactInterval", 0.25f, 0.05f, 5, "Minimum separation time before a large projectile may hit the same non-character target again. Characters can be hit only once per throw.");
        }

        private static ConfigEntry<float> Bind(ConfigFile file, string key, float value, float min, float max, string description) =>
            file.Bind(SorceryConfigSections.Telekinesis, key, value, new ConfigDescription(description,
                new FiniteRange(min, max, value), new ConfigurationManagerAttributes { IsAdminOnly = true }));

        // AcceptableValueRange alone lets NaN through comparisons. Validate synced and local values alike.
        private sealed class FiniteRange : AcceptableValueRange<float>
        {
            private readonly float fallback;
            internal FiniteRange(float min, float max, float fallback) : base(min, max) { this.fallback = fallback; }
            public override object Clamp(object value) => value is float number && TelekinesisBalance.Finite(number)
                ? base.Clamp(number) : fallback;
            public override bool IsValid(object value) => value is float number && TelekinesisBalance.Finite(number) && base.IsValid(number);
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
