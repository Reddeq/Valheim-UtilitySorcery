using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal sealed class ImpulseConfig
    {
        internal readonly ConfigEntry<bool> Enabled, DebugLogging;
        internal readonly ConfigEntry<float> EitrCostAtSkill0, EitrCostAtSkill100, VelocityAtSkill0, VelocityAtSkill100, DamageAtSkill0, DamageAtSkill100, SkillGain;
        internal readonly ConfigEntry<int> UnlockCost;

        internal float Cost(float skill) => AbilityBalance.Calculate(AbilityIds.Telekinesis, ModifierIds.Impulse, 1, skill).Cost;
        internal float Velocity(float skill) => 1 + AbilityBalance.Calculate(AbilityIds.Telekinesis, ModifierIds.Impulse, 1, skill).VelocityBonusPercent / 100;
        internal float DamageMultiplier(float skill) => 1 + AbilityBalance.Calculate(AbilityIds.Telekinesis, ModifierIds.Impulse, 1, skill).DamageBonusPercent / 100;
        private static ConfigEntry<float> Balance(ConfigFile file, string key, float value, float max) =>
            ConfigBindings.Server(file, SorceryConfigSections.Impulse, key, value,
                new ConfigDescription("Telekinesis balance: skill endpoints interpolate linearly; SkillGain is native XP per committed enhancement.", new AcceptableValueRange<float>(0, max)));

        internal ImpulseConfig(ConfigFile file)
        {
            var section = SorceryConfigSections.Impulse;
            Enabled = ConfigBindings.Server(file, section, "Enabled", true, "Enable the learned Telekinesis Impulse modifier.");
            EitrCostAtSkill0 = Balance(file, "EitrCostAtSkill0", 10, 1000);
            EitrCostAtSkill100 = Balance(file, "EitrCostAtSkill100", 5, 1000);
            VelocityAtSkill0 = Balance(file, "VelocityAtSkill0", 1.5f, 10);
            VelocityAtSkill100 = Balance(file, "VelocityAtSkill100", 1.75f, 10);
            DamageAtSkill0 = Balance(file, "DamageAtSkill0", 1.2f, 10);
            DamageAtSkill100 = Balance(file, "DamageAtSkill100", 1.5f, 10);
            SkillGain = Balance(file, "SkillGain", 1, 100);
            UnlockCost = ConfigBindings.Server(file, section, "UnlockCost", 5,
                new ConfigDescription("Weightless Dust consumed to learn Impulse.", new AcceptableValueRange<int>(1, 100)));
            DebugLogging = file.Bind(section, "DebugLogging", false, "Log Impulse classification and transaction failures locally; no player popups.");
        }
    }
}
