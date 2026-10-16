using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Core;
namespace ReddeqsUtilitySorcery.Creatures
{
    internal sealed class RunicDeerConfig
    {
        internal readonly ConfigEntry<bool> Enabled;
        internal readonly ConfigEntry<float> SpawnChance, SpawnInterval, BlinkDistance, MeleeCooldown, ParticleIntensity, SoundDistance;
        internal readonly ConfigEntry<int> MaxSpawned, GroupSize;
        internal RunicDeerConfig(ConfigFile file)
        {
            const string s = "Runic Deer";
            Enabled = ConfigBindings.Server(file, s, "RunicDeerEnabled", true, "Enable natural Black Forest spawns. Does not remove existing deer.");
            SpawnChance = Number(file, "RunicDeerSpawnChance", 5, 0, 100, "Percent chance per native spawn attempt; provisional balance.");
            SpawnInterval = Number(file, "RunicDeerSpawnInterval", 600, 10, 3600, "Seconds between native spawn attempts.");
            MaxSpawned = ConfigBindings.Server(file, s, "RunicDeerMaxSpawned", 2, new ConfigDescription("Native nearby spawn cap.", new AcceptableValueRange<int>(1, 20)));
            GroupSize = ConfigBindings.Server(file, s, "RunicDeerGroupSize", 1, new ConfigDescription("Maximum natural group size; minimum is one.", new AcceptableValueRange<int>(1, 3)));
            BlinkDistance = Number(file, "RunicDeerBlinkDistance", 10, 1, 10, "Maximum actual displacement in metres.");
            MeleeCooldown = Number(file, "RunicDeerMeleeCooldown", 5, 0, 60, "Ordinary player melee Blink interval. Immunity never has a cooldown.");
            ParticleIntensity = file.Bind(s, "RunicDeerParticleIntensity", 1f, new ConfigDescription("Local passive particle intensity.", new AcceptableValueRange<float>(0, 3)));
            SoundDistance = file.Bind(s, "RunicDeerSoundDistance", 12f, new ConfigDescription("Local spatial sound range for future supplied audio.", new AcceptableValueRange<float>(1, 30)));
        }
        private static ConfigEntry<float> Number(ConfigFile file, string key, float value, float min, float max, string help) =>
            ConfigBindings.Server(file, "Runic Deer", key, value, new ConfigDescription(help, new AcceptableValueRange<float>(min, max)));
    }
}
