using System;
using System.Collections.Generic;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Localization;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Progression
{
    // Owner-thread purchases commit balance, unlock and receipt in one copied save.
    internal sealed class ResourceProgressionService
    {
        internal sealed class Requirement
        {
            internal string Ability, Modifier;
            internal Func<PlayerSorceryData, bool> Prerequisite;
        }
        private readonly List<Requirement> requirements = new List<Requirement>();
        private readonly SorceryPersistence persistence;
        private readonly TranceAccessService access;
        private bool busy;
        private int lastFrame = -1;
        internal ResourceProgressionService(SorceryPersistence persistence, TranceAccessService access)
        {
            this.persistence = persistence; this.access = access;
            Register(new Requirement { Ability = AbilityIds.Shift, Modifier = ModifierIds.AirShift,
                Prerequisite = data => SorceryProgression.FindAbility(data, AbilityIds.Shift) != null });
        }
        internal void Register(Requirement requirement)
        {
            if (requirement == null || string.IsNullOrEmpty(requirement.Ability) || string.IsNullOrEmpty(requirement.Modifier)
                || requirements.Exists(r => r.Ability == requirement.Ability && r.Modifier == requirement.Modifier))
                throw new ArgumentException("Invalid or duplicate modifier requirement.");
            requirements.Add(requirement);
        }
        internal string ItemName(string ability, string modifier = null) => SorceryLocalizationKeys.Progression.FragmentName;
        internal bool Inspect(Player player, string ability, string modifier, out int required, out long owned, out bool prerequisites)
        {
            required = 0; owned = 0; prerequisites = false;
            var rule = requirements.Find(r => r.Ability == ability && r.Modifier == modifier);
            var data = player ? persistence.Snapshot(player) : null;
            if (rule == null || data == null) return false;
            required = SorceryProgressionEconomy.ModifierCost(data, ability); owned = data.fragments;
            prerequisites = data.FirstAwakeningCompleted && data.TranceUnlocked && access.CanOpenTrance(player)
                && !SorceryProgression.ModifierLearned(data, ability, modifier)
                && (rule.Prerequisite == null || rule.Prerequisite(data));
            return required > 0;
        }
        internal bool Purchase(Player player, string ability, string modifier = null)
        {
            if (busy || lastFrame == Time.frameCount || !access.CanOpenTrance(player)
                || !Inspect(player, ability, modifier, out _, out _, out bool prerequisites) || !prerequisites) return false;
            busy = true; lastFrame = Time.frameCount;
            try { return persistence.Update(player, data => SorceryProgressionEconomy.BuyModifier(data, ability, modifier)); }
            finally { busy = false; }
        }
    }
}
