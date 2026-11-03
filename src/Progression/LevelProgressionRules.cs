using System;
using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Progression
{
    internal enum UpgradeKind { Capacity, Regeneration, Ability, Modifier }
    internal readonly struct UpgradeQuote
    {
        internal readonly int Level, Limit;
        internal readonly long Cost;
        internal readonly bool CanPurchase;
        internal UpgradeQuote(int level, int limit, long cost, bool canPurchase)
        { Level = level; Limit = limit; Cost = cost; CanPurchase = canPurchase; }
    }
    internal sealed class LevelProgressionRules
    {
        internal readonly ConfigEntry<bool> TestEconomyEnabled;
        internal readonly ConfigEntry<int> TestBaseCost, TestCostStep, MarkLimit, AbilityLimit, ModifierLimit;
        internal LevelProgressionRules(ConfigFile file)
        {
            const string section = SorceryConfigSections.ProgressionTestEconomy;
            TestEconomyEnabled = ConfigBindings.Server(file, section, "Enabled", true,
                "TEMPORARY TEST ECONOMY. Prices and level limits are provisional, not final balance. No fragment income is added.");
            ConfigEntry<int> Number(string key, int value, int min, int max, string help) =>
                ConfigBindings.Server(file, section, key, value, new ConfigDescription(help, new AcceptableValueRange<int>(min, max)));
            TestBaseCost = Number("BaseUpgradeCost", 10, 1, 1000000, "Temporary fragment price at level one.");
            TestCostStep = Number("UpgradeCostStep", 5, 0, 1000000, "Temporary additional price per previously acquired level.");
            MarkLimit = Number("MaximumMarkLevel", 1000, 1, 100000, "Temporary technical limit of the shared Mark level.");
            AbilityLimit = Number("MaximumAbilityLevel", 100, 1, 1000, "Temporary technical ability limit; Telekinesis physics stays at its base values.");
            ModifierLimit = Number("MaximumModifierLevel", 100, 1, 1000, "Temporary technical modifier limit; Air Shift remains level one.");
        }
        internal UpgradeQuote Quote(PlayerSorceryData data, UpgradeKind kind, string ability = null, string modifier = null)
        {
            var learned = ability == null ? null : SorceryProgression.FindAbility(data, ability);
            var mod = modifier == null ? null : data.learnedModifiers.Find(m => m.abilityId == ability && m.id == modifier);
            var level = kind == UpgradeKind.Capacity || kind == UpgradeKind.Regeneration ? SorceryProgression.MarkLevel(data)
                : kind == UpgradeKind.Ability ? learned?.level ?? 0 : mod?.level ?? 0;
            var limit = kind == UpgradeKind.Capacity || kind == UpgradeKind.Regeneration ? MarkLimit.Value
                : kind == UpgradeKind.Ability ? AbilityLimit.Value : modifier == ModifierIds.AirShift ? 1 : ModifierLimit.Value;
            var cost = (long)TestBaseCost.Value + (long)TestCostStep.Value * Math.Max(0, level - 1);
            var allowed = TestEconomyEnabled.Value && data.version == PlayerSorceryData.CurrentVersion && data.FirstAwakeningCompleted
                && level >= 1 && level < limit && data.fragments >= cost && (kind != UpgradeKind.Modifier || learned != null);
            return new UpgradeQuote(level, limit, cost, allowed);
        }
        internal bool Purchase(PlayerSorceryData data, UpgradeKind kind, string ability, string modifier, int expectedLevel)
        {
            var quote = Quote(data, kind, ability, modifier);
            if (!quote.CanPurchase || quote.Level != expectedLevel) return false;
            // Check overflow before touching the balance. The caller commits one copied JSON document.
            var learned = ability == null ? null : SorceryProgression.FindAbility(data, ability);
            var mod = modifier == null ? null : data.learnedModifiers.Find(m => m.abilityId == ability && m.id == modifier);
            var spent = kind == UpgradeKind.Capacity ? data.capacityFragmentsSpent : kind == UpgradeKind.Regeneration ? data.regenFragmentsSpent
                : kind == UpgradeKind.Ability ? learned.fragmentsSpent : mod.fragmentsSpent;
            if (spent > long.MaxValue - quote.Cost) return false;
            switch (kind)
            {
                case UpgradeKind.Capacity: data.capacityUpgrades++; data.capacityFragmentsSpent += quote.Cost; break;
                case UpgradeKind.Regeneration: data.regenUpgrades++; data.regenFragmentsSpent += quote.Cost; break;
                case UpgradeKind.Ability: learned.level++; learned.fragmentsSpent += quote.Cost; break;
                case UpgradeKind.Modifier: mod.level++; mod.fragmentsSpent += quote.Cost; break;
                default: return false;
            }
            data.fragments -= quote.Cost;
            return true;
        }
        internal bool SelectPower(PlayerSorceryData data, string ability, string modifier, int power)
        {
            var learned = SorceryProgression.FindAbility(data, ability);
            var mod = modifier == null ? null : data.learnedModifiers.Find(m => m.abilityId == ability && m.id == modifier);
            if (modifier == null)
            {
                if (learned == null || power < 1 || power > Math.Min(AbilityLimit.Value, learned.level) || learned.power == power) return false;
                learned.power = power;
            }
            else
            {
                if (learned == null || mod == null || power < 1 || power > Math.Min(modifier == ModifierIds.AirShift ? 1 : ModifierLimit.Value, mod.level)
                    || mod.power == power) return false;
                mod.power = power;
            }
            return true;
        }
    }
}
