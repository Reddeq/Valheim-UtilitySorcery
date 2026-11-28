using System;
using System.Collections.Generic;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Anomalies
{
    internal sealed class ExplorationTracker
    {
        private readonly Dictionary<Vector2i, float> visited = new Dictionary<Vector2i, float>();
        private Vector3 previous, origin;
        private bool started;
        internal float Distance { get; private set; }
        internal float Required { get; private set; }
        internal void Reset(Vector3 position, float required)
        {
            previous = origin = position; started = true; Required = required;
            Distance = 0f; visited.Clear();
        }
        internal void Sample(Vector3 position, float elapsed, bool eligible)
        {
            if (!started) { Reset(position, Required); return; }
            var old = previous; previous = position;
            float distance = OdinCircleSelection.Distance(old, position);
            // Reject discontinuities and stale samples; never credit teleportation.
            if (!eligible || elapsed <= 0f || elapsed > 3f || distance < .05f || distance > 12f * elapsed + .5f) return;
            var cell = new Vector2i(Mathf.FloorToInt(position.x / 25f), Mathf.FloorToInt(position.z / 25f));
            visited.TryGetValue(cell, out var credit);
            float add = Mathf.Min(distance, Mathf.Max(0f, 25f - credit));
            if (add <= 0f) return;
            visited[cell] = credit + add;
            Distance += add;
        }
        internal bool Ready(Vector3 position, float displacement) => started && Distance >= Required
            && OdinCircleSelection.Distance(origin, position) >= displacement;
    }

    internal enum AnomalyKind { Hidden = 1, Spatial = 2 }
    internal static class AnomalyRegistry
    {
        // Learned abilities, not equipped slots, determine the eligible type.
        internal const int Clairvoyance = 1, Shift = 2, Telekinesis = 4;
        internal static bool Supports(AnomalyKind kind, int learned) =>
            kind == AnomalyKind.Hidden ? (learned & Clairvoyance) != 0
            : kind == AnomalyKind.Spatial && (learned & Shift) != 0;
        internal static bool SupportsAny(int learned) => Supports(AnomalyKind.Hidden,learned) || Supports(AnomalyKind.Spatial,learned);
        internal static AnomalyKind Select(int learned,bool spatialRoll) =>
            Supports(AnomalyKind.Spatial,learned) && (spatialRoll || !Supports(AnomalyKind.Hidden,learned))
                ? AnomalyKind.Spatial : AnomalyKind.Hidden;
        internal static int Learned(PlayerSorceryData data)
        {
            if (data == null) return 0;
            int bits = 0;
            if (SorceryProgression.FindAbility(data, AbilityIds.Clairvoyance) != null) bits |= Clairvoyance;
            if (SorceryProgression.FindAbility(data, AbilityIds.Shift) != null) bits |= Shift;
            if (SorceryProgression.FindAbility(data, AbilityIds.Telekinesis) != null) bits |= Telekinesis;
            return bits;
        }
    }

    internal enum AnomalyRewardKind { Ability, Modifier, Knowledge, Slot }
    internal readonly struct AnomalyReward
    {
        internal readonly AnomalyRewardKind Kind;
        internal readonly string Ability, Modifier;
        internal readonly int Amount;
        internal AnomalyReward(AnomalyRewardKind kind, string ability = null, string modifier = null, int amount = 0)
        { Kind = kind; Ability = ability; Modifier = modifier; Amount = amount; }
    }

    internal static class AnomalyRewardService
    {
        // Future creatures/other progression can opt out of this catalog explicitly.
        private static readonly (string Ability, string Modifier)[] Modifiers = {
            (AbilityIds.Shift, ModifierIds.AirShift), (AbilityIds.Shift, ModifierIds.ActiveDefensiveShift),
            (AbilityIds.Shift, ModifierIds.PassiveDefensiveShift), (AbilityIds.Shift, ModifierIds.OffensiveShift),
            (AbilityIds.Telekinesis, ModifierIds.Impulse), (AbilityIds.Telekinesis, ModifierIds.Recall),
            (AbilityIds.Telekinesis, ModifierIds.QuickThrow), (AbilityIds.Telekinesis, ModifierIds.Suspension),
            (AbilityIds.Telekinesis, ModifierIds.Push), (AbilityIds.Telekinesis, ModifierIds.Pull)
        };
        // A fixed percentile table. Unavailable categories become knowledge
        // rather than inflating the remaining rare unlock probabilities.
        internal static AnomalyRewardKind RollKind(int roll,bool ability,bool slot,bool modifier)
        {
            if(roll<10)return ability?AnomalyRewardKind.Ability:AnomalyRewardKind.Knowledge;
            if(roll<15)return slot?AnomalyRewardKind.Slot:AnomalyRewardKind.Knowledge;
            if(roll<25)return modifier?AnomalyRewardKind.Modifier:AnomalyRewardKind.Knowledge;
            return AnomalyRewardKind.Knowledge;
        }
        internal static AnomalyReward Choose(PlayerSorceryData data, int seed)
        {
            var random = new System.Random(seed);
            var abilities = new List<string>();
            foreach (var id in new[] { AbilityIds.Shift, AbilityIds.Telekinesis })
                if (SorceryProgression.FindAbility(data, id) == null) abilities.Add(id);
            var modifiers = new List<(string Ability, string Modifier)>();
            foreach (var entry in Modifiers)
                if (SorceryProgression.FindAbility(data, entry.Ability) != null
                    && !SorceryProgression.ModifierLearned(data, entry.Ability, entry.Modifier)) modifiers.Add(entry);
            if (data.anomaliesCompleted == 0 && abilities.Count > 0)
                return new AnomalyReward(AnomalyRewardKind.Ability, abilities[random.Next(abilities.Count)]);
            switch(RollKind(random.Next(100),abilities.Count>0,
                data.slots.Count<SorceryProgression.MaximumSlots,modifiers.Count>0))
            {
                case AnomalyRewardKind.Ability:
                    return new AnomalyReward(AnomalyRewardKind.Ability,abilities[random.Next(abilities.Count)]);
                case AnomalyRewardKind.Slot:
                    return new AnomalyReward(AnomalyRewardKind.Slot,amount:data.slots.Count+1);
                case AnomalyRewardKind.Modifier:
                    var entry=modifiers[random.Next(modifiers.Count)];
                    return new AnomalyReward(AnomalyRewardKind.Modifier,entry.Ability,entry.Modifier);
            }
            return new AnomalyReward(AnomalyRewardKind.Knowledge, amount: random.Next(5, 11));
        }
        internal static bool Apply(PlayerSorceryData data, string receipt, int seed, out AnomalyReward reward)
        {
            reward = default;
            if (!SorceryProgression.HasPermanentMark(data) || string.IsNullOrEmpty(receipt)
                || receipt == data.lastAnomalyReceipt || data.anomaliesCompleted == long.MaxValue) return false;
            reward = Choose(data, seed);
            bool success;
            switch (reward.Kind)
            {
                case AnomalyRewardKind.Ability: success = SorceryProgression.Learn(data, reward.Ability); break;
                case AnomalyRewardKind.Modifier: success = SorceryProgression.LearnModifier(data, reward.Ability, reward.Modifier); break;
                case AnomalyRewardKind.Slot: success = SorceryProgression.AddSlot(data); break;
                default:
                    success = data.fragments <= long.MaxValue - reward.Amount;
                    if (success) data.fragments += reward.Amount;
                    break;
            }
            if (!success) return false;
            data.lastAnomalyReceipt = receipt;
            data.anomaliesCompleted++;
            return true;
        }
    }
}
