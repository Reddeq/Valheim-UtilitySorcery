using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Core;
namespace ReddeqsUtilitySorcery.Creatures
{
    internal sealed class RunicDeerConfig
    {
        internal readonly ConfigEntry<bool> Enabled;
        internal readonly ConfigEntry<float> SpawnChance, SpawnInterval, ShiftDistance, MeleeCooldown, ParticleIntensity, SoundDistance, SoundVolume;
        internal readonly ConfigEntry<int> MaxSpawned, GroupSize;
        internal RunicDeerConfig(ConfigFile file)
        {
            const string s = SorceryConfigSections.RunicDeer;
            Enabled = ConfigBindings.Server(file, s, "Enabled", true, "Enable natural Black Forest and Meadows spawns. Does not remove existing deer.");
            SpawnChance = Number(file, "SpawnChance", 5, 0, 100, "Percent chance per native spawn attempt; provisional balance.");
            SpawnInterval = Number(file, "SpawnInterval", 600, 10, 3600, "Seconds between native spawn attempts.");
            MaxSpawned = ConfigBindings.Server(file, s, "MaxSpawned", 2, new ConfigDescription("Native nearby spawn cap.", new AcceptableValueRange<int>(1, 20)));
            GroupSize = ConfigBindings.Server(file, s, "GroupSize", 1, new ConfigDescription("Maximum natural group size; minimum is one.", new AcceptableValueRange<int>(1, 3)));
            ShiftDistance = Number(file, "ShiftDistance", 10, 1, 10, "Maximum actual displacement in metres.");
            MeleeCooldown = Number(file, "MeleeCooldown", 5, 0, 60, "Ordinary player melee Shift interval. Immunity never has a cooldown.");
            ParticleIntensity = file.Bind(SorceryConfigSections.RunicDeerVisual, "ParticleIntensity", 1f, new ConfigDescription("Local passive particle intensity.", new AcceptableValueRange<float>(0, 3)));
            SoundDistance = file.Bind(SorceryConfigSections.RunicDeerVisual, "SoundDistance", 25f, new ConfigDescription("Audible range in metres for the continuous spatial deer ambience.", new AcceptableValueRange<float>(1, 30)));
            SoundVolume = file.Bind(SorceryConfigSections.RunicDeerVisual, "SoundVolume", 0.35f, new ConfigDescription("Local volume of the continuous spatial deer ambience; zero mutes it.", new AcceptableValueRange<float>(0, 1)));
        }
        private static ConfigEntry<float> Number(ConfigFile file, string key, float value, float min, float max, string help) =>
            ConfigBindings.Server(file, SorceryConfigSections.RunicDeer, key, value, new ConfigDescription(help, new AcceptableValueRange<float>(min, max)));
    }
}
