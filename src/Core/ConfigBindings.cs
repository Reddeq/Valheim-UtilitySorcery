using BepInEx.Configuration;

namespace ReddeqsUtilitySorcery.Core
{
    internal static class ConfigBindings
    {
        internal static ConfigEntry<T> Server<T>(ConfigFile file, string section, string key, T value, string help) =>
            Server(file, section, key, value, new ConfigDescription(help));

        internal static ConfigEntry<T> Server<T>(ConfigFile file, string section, string key, T value, ConfigDescription description) =>
            file.Bind(section, key, value, new ConfigDescription(description.Description, description.AcceptableValues,
                new ConfigurationManagerAttributes { IsAdminOnly = true }));
    }
}
