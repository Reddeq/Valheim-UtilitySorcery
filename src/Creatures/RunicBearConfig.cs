using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Creatures
{
    internal static class RunicBearIds
    {
        internal const string Bear = "US_RunicBear", Sleeping = "US_RunicBear_sleeping", Stone = "US_RunicBearStone";
        internal const string Cave = "BearCave", NativeSleeping = "Bjorn_sleeping";
        internal const string Slam = "bjorn_slam";
        internal const string Name = "$us_runic_bear", Help = "$us_bear_command_help", Denied = "$us_bear_command_denied", Result = "$us_bear_command_result";
        internal const string Roll = "us.runic_bear.roll.v1", Debug = "us.runic_bear.debug", State = "us.runic_bear.ring.v1", Cooldown = "us.runic_bear.ready";
        internal const string StateSerial = "us.runic_bear.ring.serial";
        internal const string StateRpc = "US_BearRingState", AckRpc = "US_BearRingAck", CommandRpc = "US_BearDebug", ReplyRpc = "US_BearDebugReply";
        internal const string StartSound = "runic_bear_cast_start", HoldSound = "runic_bear_cast_hold", LaunchSound = "runic_bear_launch", HitSound = "runic_bear_hit";
    }

    internal sealed class RunicBearConfig
    {
        internal readonly ConfigEntry<bool> Enabled, StoneRingEnabled, PassiveVFXEnabled;
        internal readonly ConfigEntry<bool> SlowEnabled, SlowVFXEnabled;
        internal readonly ConfigEntry<float> SlowPercent;
        internal readonly ConfigEntry<float> SpawnChance, MinDistance, MaxDistance, Cooldown, CastTime, Radius, Damage, Speed, MaxFlightTime;
        internal readonly ConfigEntry<int> Count;
        internal RunicBearConfig(ConfigFile file)
        {
            Enabled = ConfigBindings.Server(file, "RunicBear", "Enabled", true, "Enable replacement of new sleeping BearCave bears; existing creatures are retained.");
            StoneRingEnabled = ConfigBindings.Server(file, "RunicBear", "StoneRingEnabled", true, "Enable the additional combat attack.");
            PassiveVFXEnabled = ConfigBindings.Server(file, "RunicBear", "PassiveVFXEnabled", true, "Enable subtle cyan particles.");
            SlowEnabled = ConfigBindings.Server(file, "RunicBear", "StoneRingSlowEnabled", true, "Bind only the ring target during the cast/flight. Disabling also removes active bindings.");
            SlowPercent = Number(file, "StoneRingSlowPercent", 90, 0, 99);
            SlowVFXEnabled = ConfigBindings.Server(file, "RunicBear", "StoneRingSlowVFXEnabled", true, "Show cyan foot particles/glow on bound players.");
            SpawnChance = Number(file, "SpawnChance", 25, 0, 100);
            MinDistance = Number(file, "StoneRingMinDistance", 5, 0, 50);
            MaxDistance = Number(file, "StoneRingMaxDistance", 20, 1, 50);
            Cooldown = Number(file, "StoneRingCooldown", 25, 1, 300);
            CastTime = Number(file, "StoneRingCastTime", 1, 0.5f, 10);
            Count = ConfigBindings.Server(file, "RunicBear", "StoneRingStoneCount", 6, new ConfigDescription("Maximum stones per volley.", new AcceptableValueRange<int>(1, 12)));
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
            ConfigBindings.Server(file, "RunicBear", key, value, new ConfigDescription("Server-authoritative balance; applies to the next attack/spawn.", new AcceptableValueRange<float>(min, max)));
    }
}
