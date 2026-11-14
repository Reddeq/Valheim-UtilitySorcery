using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Core;
namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal sealed class RecallConfig
    {
        internal readonly ConfigEntry<bool> Enabled, EnableVfx, DebugLogging, InventoryQuickThrowRecallEnabled;
        internal readonly ConfigEntry<float> ReturnDelay, SkillGain, CatchDistance;
        internal readonly ConfigEntry<int> UnlockCost;
        internal RecallConfig(ConfigFile file)
        {
            var section = SorceryConfigSections.Recall;
            Enabled = ConfigBindings.Server(file, section, "Enabled", true, "Enable Recall.");
            InventoryQuickThrowRecallEnabled = ConfigBindings.Server(file, section, "InventoryQuickThrowRecallEnabled", true, "Allow Recall for unequipped equipment launched from the last inventory cell by Quick Throw.");
            UnlockCost = ConfigBindings.Server(file, section, "UnlockCost", 5, new ConfigDescription("Weightless Dust to learn Recall.", new AcceptableValueRange<int>(1, 100)));
            ReturnDelay = ConfigBindings.Server(file, section, "ReturnDelay", 0.5f, new ConfigDescription("Delay after the real item is dropped.", new AcceptableValueRange<float>(0, 10)));
            SkillGain = ConfigBindings.Server(file, section, "SkillGain", 1f, new ConfigDescription("Native Telekinesis XP after successful item recovery.", new AcceptableValueRange<float>(0, 100)));
            CatchDistance = ConfigBindings.Server(file, section, "CatchDistance", 1.5f, new ConfigDescription("Catch radius in metres.", new AcceptableValueRange<float>(0.2f, 3)));
            EnableVfx = file.Bind(section, "EnableVfx", true, "Show cyan return particles locally.");
            DebugLogging = file.Bind(section, "DebugLogging", false, "Log rejected Recall transactions.");
        }
    }
}
