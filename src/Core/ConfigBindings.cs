using BepInEx.Configuration;

namespace ReddeqsUtilitySorcery.Core
{
    internal static class ConfigBindings
    {
        internal static ConfigEntry<bool> DebugLogging(ConfigFile file) =>
            file.Bind(SorceryConfigSections.Debug, "EnableLogging", false,
                "Log cast, target and transaction diagnostics at Debug level; enable BepInEx Debug logging to see them.");

        internal static ConfigEntry<float> EffectsVolume(ConfigFile file) =>
            file.Bind(SorceryConfigSections.Accessibility, "EffectsVolume", 1f,
                new ConfigDescription("Local master volume for Utility Sorcery effects, 0 mutes them.", new FiniteConfigRange(0f, 1f, 1f)));

        internal static ConfigEntry<bool> ReduceScreenEffects(ConfigFile file) =>
            file.Bind(SorceryConfigSections.Accessibility, "ReduceScreenEffects", false,
                "Reduce local camera and screen effects without changing gameplay.");

        internal static TuningValue<float> ScaledVolume(ConfigFile file, float authoredVolume)
        {
            var master = EffectsVolume(file);
            return new TuningValue<float>(authoredVolume, value => value * master.Value);
        }

        internal static ConfigEntry<T> Server<T>(ConfigFile file, string section, string key, T value, string help) =>
            Server(file, section, key, value, new ConfigDescription(help));

        internal static ConfigEntry<T> Server<T>(ConfigFile file, string section, string key, T value, ConfigDescription description) =>
            file.Bind(section, key, value, new ConfigDescription(description.Description, description.AcceptableValues,
                new ConfigurationManagerAttributes { IsAdminOnly = true }));
    }
}
