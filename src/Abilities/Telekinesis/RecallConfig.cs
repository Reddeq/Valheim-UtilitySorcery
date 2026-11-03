using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Core;
namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal sealed class RecallConfig
    {
        internal readonly ConfigEntry<bool> Enabled, EnableVfx, DebugLogging;
        internal readonly ConfigEntry<float> EitrReserve, ReturnDelay, ReturnSpeedAtSkill0, ReturnSpeedAtSkill100, SkillGain, CatchDistance;
        internal readonly ConfigEntry<int> UnlockCost;
        internal float Speed(float skill) => AbilityBalance.Calculate(AbilityIds.Telekinesis, ModifierIds.Recall, 1, skill).ReturnSpeed;
        internal RecallConfig(ConfigFile file)
        {
            var section = SorceryConfigSections.Recall;
            Enabled = ConfigBindings.Server(file, section, "Enabled", true, "Enable Recall.");
            EitrReserve = ConfigBindings.Server(file, section, "EitrReserve", 10f, new ConfigDescription("Maximum Eitr reserved after Passive Defensive Shift.", new AcceptableValueRange<float>(0, 1000)));
            UnlockCost = ConfigBindings.Server(file, section, "UnlockCost", 5, new ConfigDescription("Weightless Dust to learn Recall.", new AcceptableValueRange<int>(1, 100)));
            ReturnDelay = ConfigBindings.Server(file, section, "ReturnDelay", 0.5f, new ConfigDescription("Delay after the real item is dropped.", new AcceptableValueRange<float>(0, 10)));
            ReturnSpeedAtSkill0 = ConfigBindings.Server(file, section, "ReturnSpeedAtSkill0", 25f, new ConfigDescription("Return speed at Telekinesis skill 0 in metres per second.", new AcceptableValueRange<float>(1, 200)));
            ReturnSpeedAtSkill100 = ConfigBindings.Server(file, section, "ReturnSpeedAtSkill100", 50f, new ConfigDescription("Return speed at skill 100.", new AcceptableValueRange<float>(1, 200)));
            SkillGain = ConfigBindings.Server(file, section, "SkillGain", 1f, new ConfigDescription("Native Telekinesis XP after successful item recovery.", new AcceptableValueRange<float>(0, 100)));
            CatchDistance = ConfigBindings.Server(file, section, "CatchDistance", 1.5f, new ConfigDescription("Catch radius in metres.", new AcceptableValueRange<float>(0.2f, 3)));
            EnableVfx = file.Bind(section, "EnableVfx", true, "Show cyan return particles locally.");
            DebugLogging = file.Bind(section, "DebugLogging", false, "Log rejected Recall transactions.");
        }
    }
}
