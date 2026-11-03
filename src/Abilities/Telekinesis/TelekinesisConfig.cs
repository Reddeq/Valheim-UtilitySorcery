using ReddeqsUtilitySorcery.Core;
using BepInEx.Configuration;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal sealed class TelekinesisConfig
    {
        internal readonly ConfigEntry<bool> Enabled;
        internal readonly ConfigEntry<bool> NetworkDebugLogging;
        internal readonly ConfigEntry<float> NetworkTimeout;
        internal readonly ConfigEntry<string> AllowedResourcePrefabs;
        internal readonly ConfigEntry<float> RangeAtSkill0, RangeAtSkill100, EitrPerSecondAtSkill0, EitrPerSecondAtSkill100;
        internal readonly ConfigEntry<float> XPPerSecond, MaximumHoldXPPerSession;
        internal readonly ConfigEntry<float> MinimumHoldDistance, ScrollDistanceStep, BaseControlForce,
            ControlForceMultiplierAtSkill100, MassInfluence, MassReference, MaximumMovementSpeed,
            MaximumAcceleration, Damping, CargoMassMultiplier, PassengerMassMultiplier;
        internal readonly ConfigEntry<float> ThrowEitrAtSkill0, ThrowEitrAtSkill100, BaseThrowPower,
            ThrowPowerAtSkill100, ThrowMassInfluence, ThrowVelocityLimit, BaseDamageMultiplier,
            DamageMassExponent, MinimumImpactSpeed, MaximumImpactDamage, CharacterDamageMultiplier,
            StructureDamageMultiplier, ResourceDamageMultiplier, EquipmentDurabilityMultiplier,
            DurabilityLossMinimumPercent, DurabilityLossMaximumPercent, DurabilityLossPercentPerDamage,
            StackLossMinimumFraction, StackLossMaximumFraction, StackLossReferenceDamage, XPPerThrow,
            ProjectileLifetime, RepeatImpactInterval;

        internal TelekinesisConfig(ConfigFile file)
        {
            Enabled = file.Bind(SorceryConfigSections.Telekinesis, "Enabled", true,
                new ConfigDescription("Enable Telekinesis captures.", null, new ConfigurationManagerAttributes { IsAdminOnly = true }));
            NetworkTimeout = Bind(file, "NetworkTimeout", 8, 3, 30, "Seconds before an unresponsive network session is cancelled.");
            NetworkDebugLogging = file.Bind(SorceryConfigSections.Telekinesis, "NetworkDebugLogging", false,
                new ConfigDescription("Log network session transitions (not frame updates).", null, new ConfigurationManagerAttributes { IsAdminOnly = true }));
            AllowedResourcePrefabs = file.Bind(SorceryConfigSections.Telekinesis, "AllowedResourcePrefabs", "",
                new ConfigDescription("Optional comma-separated Destructible resource prefabs allowed in addition to ordinary wood/stone drops. Tool tier and ore restrictions still apply.", null, new ConfigurationManagerAttributes { IsAdminOnly = true }));
            RangeAtSkill0 = Bind(file, "RangeAtSkill0", 15, 2, 100, "Capture/hold range in metres at skill 0.");
            RangeAtSkill100 = Bind(file, "RangeAtSkill100", 30, 2, 100, "Capture/hold range in metres at skill 100.");
            EitrPerSecondAtSkill0 = Bind(file, "EitrPerSecondAtSkill0", 5, 0, 100, "Eitr/second at skill 0; respects the world Eitr multiplier.");
            EitrPerSecondAtSkill100 = Bind(file, "EitrPerSecondAtSkill100", 1, 0, 100, "Eitr/second at skill 100.");
            XPPerSecond = Bind(file, "XpPerSecond", 0.1f, 0, 10, "Native skill XP per successful second, granted once on release.");
            MaximumHoldXPPerSession = Bind(file, "MaximumHoldXpPerSession", 3, 0, 100, "Maximum holding XP per session.");
            MinimumHoldDistance = Bind(file, "MinimumHoldDistance", 2, 0.5f, 20, "Minimum target distance; clamped to current range.");
            ScrollDistanceStep = Bind(file, "ScrollDistanceStep", 1, 0.1f, 10, "Metres per wheel step.");
            BaseControlForce = Bind(file, "BaseControlForce", 12, 0.1f, 100, "Position gain at reference mass (acceleration per metre).");
            ControlForceMultiplierAtSkill100 = Bind(file, "ControlForceMultiplierAtSkill100", 2, 1, 10, "Skill 100 control and braking multiplier.");
            MassInfluence = Bind(file, "MassInfluence", 0.65f, 0.1f, 2, "Exponent reducing response as effective mass increases.");
            MassReference = Bind(file, "MassReference", 20, 0.1f, 1000, "Reference mass in kilograms.");
            MaximumMovementSpeed = Bind(file, "MaximumMovementSpeed", 10, 0.5f, 30, "Maximum commanded speed; external impacts are braked with limited force.");
            MaximumAcceleration = Bind(file, "MaximumAcceleration", 25, 1, 100, "Maximum control acceleration at reference mass; gravity compensation is separate.");
            Damping = Bind(file, "Damping", 7, 0.1f, 50, "Linear velocity damping at reference mass. Never damps angular velocity.");
            CargoMassMultiplier = Bind(file, "CargoMassMultiplier", 1, 0.1f, 10, "Cargo weight contribution to effective transport mass.");
            PassengerMassMultiplier = Bind(file, "PassengerMassMultiplier", 1, 0.1f, 10, "Passenger body and carried inventory mass contribution.");
            ThrowEitrAtSkill0 = Bind(file, "ThrowEitrAtSkill0", 10, 0, 1000, "Eitr per successful launch at skill 0.");
            ThrowEitrAtSkill100 = Bind(file, "ThrowEitrAtSkill100", 5, 0, 1000, "Eitr per successful launch at skill 100.");
            BaseThrowPower = Bind(file, "BaseThrowPower", 18, 0.1f, 100, "Level-zero impulse velocity gain at reference mass in metres per second.");
            ThrowPowerAtSkill100 = Bind(file, "ThrowPowerAtSkill100", 30, 0.1f, 100, "Impulse velocity gain at reference mass, skill 100.");
            ThrowMassInfluence = Bind(file, "ThrowMassInfluence", 0.65f, 0.1f, 2, "Mass response exponent for throwing only.");
            ThrowVelocityLimit = Bind(file, "ThrowVelocityLimit", 30, 1, 100, "Maximum resulting speed from the launch impulse.");
            BaseDamageMultiplier = Bind(file, "BaseDamageMultiplier", 0.15f, 0, 10, "Base damage = multiplier * mass^exponent * normal impact speed^2.");
            DamageMassExponent = Bind(file, "DamageMassExponent", 0.5f, 0, 1, "Diminishing returns from projectile mass.");
            MinimumImpactSpeed = Bind(file, "MinimumImpactSpeed", 2, 0.1f, 30, "Minimum normal relative contact speed for damage.");
            MaximumImpactDamage = Bind(file, "MaximumImpactDamage", 250, 0, 10000, "Damage cap, also applied after target category multipliers.");
            CharacterDamageMultiplier = Bind(file, "CharacterDamageMultiplier", 1, 0, 10, "Damage multiplier against characters, including permitted PvP targets.");
            StructureDamageMultiplier = Bind(file, "StructureDamageMultiplier", 0.5f, 0, 10, "Damage multiplier against permitted structures.");
            ResourceDamageMultiplier = Bind(file, "ResourceDamageMultiplier", 1, 0, 10, "Damage multiplier against permitted natural targets.");
            EquipmentDurabilityMultiplier = Bind(file, "EquipmentDurabilityMultiplier", 1, 0, 10, "Equipment wear multiplier after a confirmed damaging impact.");
            DurabilityLossMinimumPercent = Bind(file, "DurabilityLossMinimumPercent", 4, 0, 100, "Base durability loss percent.");
            DurabilityLossMaximumPercent = Bind(file, "DurabilityLossMaximumPercent", 25, 0, 100, "Maximum durability loss percent before the wear multiplier.");
            DurabilityLossPercentPerDamage = Bind(file, "DurabilityLossPercentPerDamage", 0.1f, 0, 10, "Additional durability loss percentage points per base damage.");
            StackLossMinimumFraction = Bind(file, "StackLossMinimumFraction", 0.05f, 0, 1, "Minimum fraction of a stack lost on confirmed damage.");
            StackLossMaximumFraction = Bind(file, "StackLossMaximumFraction", 0.5f, 0, 1, "Maximum fraction of a stack lost on confirmed damage.");
            StackLossReferenceDamage = Bind(file, "StackLossReferenceDamage", 60, 0.1f, 10000, "Pre-resistance damage reaching the maximum stack loss fraction.");
            XPPerThrow = Bind(file, "XpPerThrow", 0.5f, 0, 100, "Native skill XP per successful launch, including a miss.");
            ProjectileLifetime = Bind(file, "ProjectileLifetime", 10, 0.5f, 30, "Maximum seconds with additional projectile damage.");
            RepeatImpactInterval = Bind(file, "RepeatImpactInterval", 0.25f, 0.05f, 5, "Minimum separation time before a large projectile may hit the same target again.");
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

        internal float ThrowCost(float skill) => AbilityBalance.Calculate(AbilityIds.Telekinesis, null, 1, skill).Cost;
        internal float Range(int power) => AbilityBalance.Calculate(AbilityIds.Telekinesis, null, power, 0).Range;
        // Preserve the level-zero cap while allowing the approved +1 impulse per level.
        internal float ThrowSpeedLimit(int power) => ThrowVelocityLimit.Value + power;
        internal float Cost(float skill) => AbilityBalance.Calculate(AbilityIds.Telekinesis, null, 1, skill).Drain;
    }
}
