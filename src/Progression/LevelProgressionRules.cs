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
                "Legacy setting retained for config compatibility; sorcery progression ignores this switch.");
            ConfigEntry<int> Number(string key, int value, int min, int max, string help) =>
                ConfigBindings.Server(file, section, key, value, new ConfigDescription(help, new AcceptableValueRange<int>(min, max)));
            TestBaseCost = Number("BaseUpgradeCost", 10, 1, 1000000, "Legacy setting, ignored. Mark upgrades cost 5 + 2 per previous upgrade of the same characteristic.");
            TestCostStep = Number("UpgradeCostStep", 5, 0, 1000000, "Legacy setting, ignored. Mark upgrades cost 5 + 2 per previous upgrade of the same characteristic.");
        }
        internal static long CharacteristicCost(int previousUpgrades) => 5L + 2L * Math.Max(0, previousUpgrades);

        // Ability and modifier power levels have been retired. Only the Mark is upgradeable.
        internal UpgradeQuote Quote(PlayerSorceryData data, UpgradeKind kind, string ability = null, string modifier = null)
        {
            if (data == null || ability != null || modifier != null ||
                kind != UpgradeKind.Capacity && kind != UpgradeKind.Regeneration) return default;
            var level = SorceryProgression.MarkLevel(data);
            // The total Mark level remains the purchase revision for stale UI
            // protection. Pricing is independent for each characteristic.
            int previousUpgrades = kind == UpgradeKind.Capacity ? data.capacityUpgrades : data.regenUpgrades;
            var cost = CharacteristicCost(previousUpgrades);
            var room = previousUpgrades >= 0 && previousUpgrades < int.MaxValue;
            var canPurchase = data.version == PlayerSorceryData.CurrentVersion
                && data.FirstAwakeningCompleted && room && level >= 0 && level < long.MaxValue
                && data.fragments >= cost;
            return new UpgradeQuote(level, null, cost, canPurchase);
        }
        internal bool Purchase(PlayerSorceryData data, UpgradeKind kind, string ability, string modifier, long expectedLevel)
        {
            var quote = Quote(data, kind, ability, modifier);
            if (!quote.CanPurchase || quote.Level != expectedLevel) return false;
            var spent = kind == UpgradeKind.Capacity ? data.capacityFragmentsSpent : data.regenFragmentsSpent;
            if (spent > long.MaxValue - quote.Cost) return false;
            if (kind == UpgradeKind.Capacity) { data.capacityUpgrades++; data.capacityFragmentsSpent += quote.Cost; }
            else { data.regenUpgrades++; data.regenFragmentsSpent += quote.Cost; }
            data.fragments -= quote.Cost;
            return true;
        }
        // Deprecated API for legacy callers; power is no longer an adjustable gameplay statistic.
        internal bool SelectPower(PlayerSorceryData data, string ability, string modifier, int power) => false;
    }
}
