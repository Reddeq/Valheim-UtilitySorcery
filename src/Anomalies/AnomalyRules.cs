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

    internal static class AnomalyRewardService
    {
        // Only currently discoverable progression belongs in the choice pool.
        private static readonly string[] Abilities = { AbilityIds.Shift, AbilityIds.Telekinesis };
        private static readonly (string Ability, string Modifier)[] Modifiers = {
            (AbilityIds.Shift, ModifierIds.AirShift), (AbilityIds.Shift, ModifierIds.ActiveDefensiveShift),
            (AbilityIds.Shift, ModifierIds.PassiveDefensiveShift), (AbilityIds.Shift, ModifierIds.OffensiveShift),
            (AbilityIds.Telekinesis, ModifierIds.Impulse), (AbilityIds.Telekinesis, ModifierIds.Recall),
            (AbilityIds.Telekinesis, ModifierIds.QuickThrow), (AbilityIds.Telekinesis, ModifierIds.Suspension),
            (AbilityIds.Telekinesis, ModifierIds.Push), (AbilityIds.Telekinesis, ModifierIds.Pull),
            (AbilityIds.Clairvoyance, ModifierIds.Afterimage), (AbilityIds.Clairvoyance, ModifierIds.CatsEye)
        };

        internal static bool Eligible(PlayerSorceryData data, AnomalyOfferOption option)
        {
            if (!SorceryProgression.HasPermanentMark(data) || option == null) return false;
            if (option.modifier == null)
                return Array.IndexOf(Abilities, option.ability) >= 0
                    && SorceryProgression.FindAbility(data, option.ability) == null;
            return Array.Exists(Modifiers, entry => entry.Ability == option.ability && entry.Modifier == option.modifier)
                && SorceryProgression.FindAbility(data, option.ability) != null
                && !SorceryProgression.ModifierLearned(data, option.ability, option.modifier);
        }

        private static void Pick(List<AnomalyOfferOption> source, List<AnomalyOfferOption> target, System.Random random)
        {
            if (source.Count == 0) return;
            int index = random.Next(source.Count);
            target.Add(source[index]); source.RemoveAt(index);
        }

        // If both pools have eligible choices, offer one from each. Otherwise
        // draw up to two distinct options from the remaining catalog.
        internal static List<AnomalyOfferOption> Choose(PlayerSorceryData data, int seed)
        {
            var random = new System.Random(seed);
            var abilities = new List<AnomalyOfferOption>();
            var modifiers = new List<AnomalyOfferOption>();
            var result = new List<AnomalyOfferOption>(2);
            foreach (var id in Abilities)
            {
                var option = new AnomalyOfferOption { ability = id };
                if (Eligible(data, option)) abilities.Add(option);
            }
            foreach (var entry in Modifiers)
            {
                var option = new AnomalyOfferOption { ability = entry.Ability, modifier = entry.Modifier };
                if (Eligible(data, option)) modifiers.Add(option);
            }
            Pick(abilities, result, random);
            Pick(modifiers, result, random);
            if (result.Count < 2) Pick(abilities.Count > 0 ? abilities : modifiers, result, random);
            if (result.Count == 2 && random.Next(2) == 1) (result[0], result[1]) = (result[1], result[0]);
            return result;
        }

        internal static bool ValidOffer(AnomalyOfferState offer, string receipt)
        {
            if (offer == null || string.IsNullOrEmpty(receipt) || receipt.Length > 64 || offer.receipt != receipt
                || offer.options == null || offer.options.Count < 1 || offer.options.Count > 2
                || !OdinCircleSelection.Finite(new Vector3(offer.x, offer.y, offer.z))
                || !OdinCircleSelection.Finite(new Vector3(offer.rightX, 0, offer.rightZ))) return false;
            float norm = offer.rightX*offer.rightX + offer.rightZ*offer.rightZ;
            if (norm < .5f || norm > 1.5f) return false;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var option in offer.options)
                if (option == null || string.IsNullOrEmpty(option.ability) || option.ability.Length > 100
                    || option.modifier != null && (option.modifier.Length == 0 || option.modifier.Length > 100)
                    || !ids.Add(option.ability + "\n" + option.modifier)) return false;
            return true;
        }

        private static void Place(AnomalyOfferState offer, long world, Vector3 center, Vector3 right)
        {
            offer.world = world; offer.x = center.x; offer.y = center.y; offer.z = center.z;
            offer.rightX = right.x; offer.rightZ = right.z;
        }

        // Close exactly once; only record the offer and receipt. There is
        // always a hunt, but never direct currency or an immediate unlock.
        internal static bool Close(PlayerSorceryData data, string receipt, int seed, long world,
            Vector3 center, Vector3 right)
        {
            if (!SorceryProgression.HasPermanentMark(data) || string.IsNullOrEmpty(receipt) || receipt.Length > 64
                || receipt == data.lastAnomalyReceipt || data.pendingAnomalyOffer != null
                || data.anomaliesCompleted == long.MaxValue) return false;
            var options = Choose(data, seed);
            if (options.Count > 0)
            {
                var offer = new AnomalyOfferState { receipt = receipt, options = options };
                Place(offer, world, center, right);
                if (!ValidOffer(offer, receipt)) return false;
                data.pendingAnomalyOffer = offer;
            }
            data.lastAnomalyReceipt = receipt;
            data.anomaliesCompleted++;
            return true;
        }

        // Choice identity and eligibility are rechecked on the fresh character
        // save. Clear both options in the same commit that learns one.
        internal static bool Learn(PlayerSorceryData data, string receipt, int index, out AnomalyOfferOption option)
        {
            option = null;
            var offer = data?.pendingAnomalyOffer;
            if (!ValidOffer(offer, data?.lastAnomalyReceipt) || offer.receipt != receipt
                || index < 0 || index >= offer.options.Count) return false;
            var selected = offer.options[index];
            if (!Eligible(data, selected)) return false;
            bool learned = selected.modifier == null ? SorceryProgression.Learn(data, selected.ability)
                : SorceryProgression.LearnModifier(data, selected.ability, selected.modifier);
            if (!learned) return false;
            data.pendingAnomalyOffer = null;
            option = selected;
            return true;
        }

        internal static bool Relocate(PlayerSorceryData data, string receipt, long world, Vector3 center, Vector3 right)
        {
            var offer = data?.pendingAnomalyOffer;
            if (!ValidOffer(offer, data?.lastAnomalyReceipt) || offer.receipt != receipt) return false;
            Place(offer, world, center, right);
            return ValidOffer(offer, receipt);
        }

        internal static bool ClearUnavailable(PlayerSorceryData data, string receipt)
        {
            var offer = data?.pendingAnomalyOffer;
            if (!ValidOffer(offer, data?.lastAnomalyReceipt) || offer.receipt != receipt
                || offer.options.Exists(option => Eligible(data, option))) return false;
            data.pendingAnomalyOffer = null;
            return true;
        }
    }
}
