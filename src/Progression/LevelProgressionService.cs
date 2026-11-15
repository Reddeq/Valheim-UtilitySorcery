using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Progression
{
    internal sealed class LevelProgressionService
    {
        internal readonly LevelProgressionRules Rules;
        private readonly SorceryPersistence persistence;
        private readonly TranceAccessService access;
        private readonly ProgressionService progression;
        private readonly AbilityRegistry registry;
        private bool busy;
        private int lastFrame = -1;
        internal LevelProgressionService(LevelProgressionRules rules, SorceryPersistence persistence,
            TranceAccessService access, ProgressionService progression, AbilityRegistry registry)
        { Rules = rules; this.persistence = persistence; this.access = access; this.progression = progression; this.registry = registry; }
        private bool Valid(UpgradeKind kind, string ability, string modifier)
        {
            if (kind == UpgradeKind.Capacity || kind == UpgradeKind.Regeneration) return ability == null && modifier == null;
            if (!AbilityBalance.Supports(ability, modifier)) return false;
            if (!registry.TryGet(ability, out var definition)) return false;
            if (kind == UpgradeKind.Ability) return modifier == null;
            if (kind != UpgradeKind.Modifier) return false;
            foreach (var parameter in definition.Definition.Parameters) if (parameter.Id == modifier) return true;
            return false;
        }
        internal UpgradeQuote Quote(PlayerSorceryData data, UpgradeKind kind, string ability = null, string modifier = null) =>
            Valid(kind, ability, modifier) ? Rules.Quote(data, kind, ability, modifier) : default;
        internal bool Purchase(Player player, UpgradeKind kind, string ability, string modifier, long expectedLevel)
        {
            if (busy || lastFrame == Time.frameCount || !access.CanOpenTrance(player) || !Valid(kind, ability, modifier)) return false;
            busy = true; lastFrame = Time.frameCount;
            try { return persistence.Update(player, data => Rules.Purchase(data, kind, ability, modifier, expectedLevel)); }
            finally { busy = false; }
        }
        internal bool SelectPower(Player player, string ability, string modifier, int power) => access.CanOpenTrance(player)
            && Valid(modifier == null ? UpgradeKind.Ability : UpgradeKind.Modifier, ability, modifier)
            && persistence.Update(player, data => Rules.SelectPower(data, ability, modifier, power));
        internal bool BuySlot(Player player, int expectedCount)
        {
            if (busy || lastFrame == Time.frameCount || !access.CanOpenTrance(player)) return false;
            busy = true; lastFrame = Time.frameCount;
            try { return persistence.Update(player, data => DreamProgressionEconomy.BuySlot(data, expectedCount)); }
            finally { busy = false; }
        }
        internal bool GrantDebugFragments(Player player, long amount) => progression.CanDebug(player) && amount > 0 && amount <= 1000000
            && persistence.Update(player, data =>
            {
                if (data.fragments > long.MaxValue - amount) return false;
                data.fragments += amount; return true;
            });
    }
}
