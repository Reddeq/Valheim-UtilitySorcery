using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Creatures
{
    internal static class RunicBearIds
    {
        internal const string Cave = "BearCave", NativeSleeping = "Bjorn_sleeping";
        internal const string Slam = "bjorn_slam";
    }

    internal sealed class RunicBearConfig
    {
        internal readonly ConfigEntry<bool> Enabled, StoneRingEnabled, PassiveVFXEnabled;
        internal readonly ConfigEntry<bool> SlowEnabled, SlowVFXEnabled;
        internal readonly ConfigEntry<float> SlowPercent;
        internal readonly ConfigEntry<float> SpawnChance, MinDistance, MaxDistance, Cooldown, CastTime, Radius, Damage, Speed, MaxFlightTime;
        internal readonly ConfigEntry<int> Count;
        internal readonly ConfigEntry<bool> AmbientSoundEnabled;
        internal readonly ConfigEntry<float> AmbientSoundDistance, AmbientSoundVolume, RingSoundVolume;
        internal RunicBearConfig(ConfigFile file)
        {
            Enabled = ConfigBindings.Server(file, SorceryConfigSections.RunicBear, "Enabled", true, "Enable replacement of natural Black Forest Bjorn spawns; existing creatures are retained.");
            StoneRingEnabled = ConfigBindings.Server(file, SorceryConfigSections.RunicBear, "StoneRingEnabled", true, "Enable the additional combat attack.");
            PassiveVFXEnabled = ConfigBindings.Server(file, SorceryConfigSections.RunicBear, "PassiveVfxEnabled", true, "Enable subtle cyan particles.");
            SlowEnabled = ConfigBindings.Server(file, SorceryConfigSections.RunicBear, "StoneRingSlowEnabled", true, "Bind only the ring target during the cast/flight. Disabling also removes active bindings.");
            SlowPercent = Number(file, "StoneRingSlowPercent", 90, 0, 99);
            SlowVFXEnabled = ConfigBindings.Server(file, SorceryConfigSections.RunicBear, "StoneRingSlowVfxEnabled", true, "Show cyan foot particles/glow on bound players.");
            AmbientSoundEnabled = file.Bind(SorceryConfigSections.RunicBearVisual, "AmbientSoundEnabled", true, "Local continuous spatial bear ambience.");
            AmbientSoundDistance = file.Bind(SorceryConfigSections.RunicBearVisual, "AmbientSoundDistance", 30f,
                new ConfigDescription("Local ambient audible range in metres.", new AcceptableValueRange<float>(1, 100)));
            AmbientSoundVolume = file.Bind(SorceryConfigSections.RunicBearVisual, "AmbientSoundVolume", 0.35f,
                new ConfigDescription("Local ambient volume.", new AcceptableValueRange<float>(0, 1)));
            RingSoundVolume = file.Bind(SorceryConfigSections.RunicBearVisual, "RingSoundVolume", 0.4f,
                new ConfigDescription("Local ring preparation and impulse volume.", new AcceptableValueRange<float>(0, 1)));
            SpawnChance = Number(file, "SpawnChance", 25, 0, 100);
            MinDistance = Number(file, "StoneRingMinDistance", 5, 0, 50);
            MaxDistance = Number(file, "StoneRingMaxDistance", 20, 1, 50);
            Cooldown = Number(file, "StoneRingCooldown", 25, 1, 300);
            CastTime = Number(file, "StoneRingCastTime", 1, 0.5f, 10);
            Count = ConfigBindings.Server(file, SorceryConfigSections.RunicBear, "StoneRingStoneCount", 6, new ConfigDescription("Maximum stones per volley.", new AcceptableValueRange<int>(1, 12)));
            Radius = Number(file, "StoneRingRadius", 3, 1, 10);
            Damage = Number(file, "StoneRingDamage", 35, 0, 200);
            Speed = Number(file, "StoneRingProjectileSpeed", 12, 1, 50);
            MaxFlightTime = Number(file, "StoneRingMaxFlightTime", 3, 0.1f, 10);
        }
        internal bool ValidDistances => Finite(MinDistance.Value) && Finite(MaxDistance.Value) && MaxDistance.Value > MinDistance.Value;
        internal bool ValidAttack => ValidDistances && Finite(Cooldown.Value) && Finite(CastTime.Value) && Finite(Radius.Value)
            && Finite(Damage.Value) && Finite(Speed.Value) && Finite(MaxFlightTime.Value);
        internal static bool Finite(float n) => !float.IsNaN(n) && !float.IsInfinity(n);
        private static ConfigEntry<float> Number(ConfigFile file, string key, float value, float min, float max) =>
            ConfigBindings.Server(file, SorceryConfigSections.RunicBear, key, value, new ConfigDescription("Server-authoritative balance; applies to the next attack/spawn.", new AcceptableValueRange<float>(min, max)));
    }
}
