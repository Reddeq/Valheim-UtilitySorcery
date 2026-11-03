using System;
using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Progression
{
    internal enum UpgradeKind { Capacity, Regeneration, Ability, Modifier }
    internal readonly struct UpgradeQuote
    {
        internal readonly long Level;
        internal readonly long? Limit;
        internal readonly long Cost;
        internal readonly bool CanPurchase;
        internal bool AtLimit => Limit.HasValue && Level >= Limit.Value;
        internal UpgradeQuote(long level, long? limit, long cost, bool canPurchase)
        { Level = level; Limit = limit; Cost = cost; CanPurchase = canPurchase; }
    }
    internal sealed class LevelProgressionRules
    {
        internal readonly ConfigEntry<bool> TestEconomyEnabled;
        internal readonly ConfigEntry<int> TestBaseCost, TestCostStep;
        internal LevelProgressionRules(ConfigFile file)
        {
            const string section = SorceryConfigSections.ProgressionTestEconomy;
            TestEconomyEnabled = ConfigBindings.Server(file, section, "Enabled", true,
                "TEMPORARY TEST ECONOMY. Prices are provisional. No fragment income is added.");
            ConfigEntry<int> Number(string key, int value, int min, int max, string help) =>
                ConfigBindings.Server(file, section, key, value, new ConfigDescription(help, new AcceptableValueRange<int>(min, max)));
            TestBaseCost = Number("BaseUpgradeCost", 10, 1, 1000000, "Temporary fragment price for the first upgrade.");
            TestCostStep = Number("UpgradeCostStep", 5, 0, 1000000, "Temporary additional price per previously acquired level.");
        }
        internal UpgradeQuote Quote(PlayerSorceryData data, UpgradeKind kind, string ability = null, string modifier = null)
        {
            if (kind < UpgradeKind.Capacity || kind > UpgradeKind.Modifier) return default;
            var learned = ability == null ? null : SorceryProgression.FindAbility(data, ability);
            var mod = modifier == null ? null : data.learnedModifiers.Find(m => m.abilityId == ability && m.id == modifier);
            var mark = kind == UpgradeKind.Capacity || kind == UpgradeKind.Regeneration;
            var owned = mark ? SorceryProgression.HasPermanentMark(data) : learned != null && (kind == UpgradeKind.Ability || mod != null);
            var level = mark ? SorceryProgression.MarkLevel(data)
                : kind == UpgradeKind.Ability ? learned?.level ?? 0 : mod?.level ?? 0;
            long? limit = mark ? (long?)null : modifier == ModifierIds.AirShift ? 0 : SorceryProgression.MaximumElementLevel;
            var index = Math.Max(0, mark ? level - 1 : level);
            var priceValid = TestBaseCost.Value > 0 && TestCostStep.Value >= 0
                && (TestCostStep.Value == 0 || index <= (long.MaxValue - TestBaseCost.Value) / TestCostStep.Value);
            var cost = priceValid ? TestBaseCost.Value + (long)TestCostStep.Value * index : long.MaxValue;
            var room = kind == UpgradeKind.Capacity ? data.capacityUpgrades < int.MaxValue
                : kind != UpgradeKind.Regeneration || data.regenUpgrades < int.MaxValue;
            var allowed = TestEconomyEnabled.Value && data.version == PlayerSorceryData.CurrentVersion && data.FirstAwakeningCompleted
                && owned && level >= 0 && (!limit.HasValue || level < limit.Value) && room && priceValid && data.fragments >= cost;
            return new UpgradeQuote(level, limit, cost, allowed);
        }
        internal bool Purchase(PlayerSorceryData data, UpgradeKind kind, string ability, string modifier, long expectedLevel)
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
                if (learned == null || power < 0 || power > Math.Min(SorceryProgression.MaximumElementLevel, learned.level) || learned.power == power) return false;
                learned.power = power;
            }
            else
            {
                if (learned == null || mod == null || power < 0 || power > Math.Min(modifier == ModifierIds.AirShift ? 0 : SorceryProgression.MaximumElementLevel, mod.level)
                    || mod.power == power) return false;
                mod.power = power;
            }
            return true;
        }
    }
}
