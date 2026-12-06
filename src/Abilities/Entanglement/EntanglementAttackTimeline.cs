using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Entanglement
{
    // Native clips provide the impact time. Never guess a fixed hit percentage.
    internal sealed class EntanglementAttackTimeline
    {
        internal readonly AnimationClip Clip;
        internal readonly float HitAt;
        private readonly AnimationEvent[] speeds;
        private int speedIndex;
        private float speed = 1f;
        internal float Position { get; private set; }

        private EntanglementAttackTimeline(AnimationClip clip, float hit, AnimationEvent[] speeds)
        { Clip = clip; HitAt = hit; this.speeds = speeds; }

        private static RuntimeAnimatorController observedController;
        private static readonly Dictionary<string, AnimationClip> observed = new Dictionary<string, AnimationClip>(StringComparer.Ordinal);
        private static readonly HashSet<string> ambiguous = new HashSet<string>(StringComparer.Ordinal);

        // Learn from actual first-chain native hits, not from a guessed clip
        // suffix. This also handles controllers whose trigger and clip names
        // differ. One controller's observations never apply to another.
        internal static void Observe(Animator animator, Attack attack, int chain, BepInEx.Logging.ManualLogSource log)
        {
            if (!animator || !animator.runtimeAnimatorController || !EntanglementNativeMelee.MeleeType(attack)
                || chain != 0 || attack.m_attackRandomAnimations > 1) return;
            ResetController(animator.runtimeAnimatorController);
            var key = Trigger(attack);
            if (string.IsNullOrEmpty(key) || ambiguous.Contains(key) || observed.Count >= 128 && !observed.ContainsKey(key)) return;
            var candidates = new HashSet<AnimationClip>();
            for (int layer = 0; layer < animator.layerCount; layer++)
            {
                if (layer > 0 && animator.GetLayerWeight(layer) < .6f) continue;
                Collect(animator.GetCurrentAnimatorClipInfo(layer), animator.GetCurrentAnimatorStateInfo(layer), candidates);
                if (animator.IsInTransition(layer))
                    Collect(animator.GetNextAnimatorClipInfo(layer), animator.GetNextAnimatorStateInfo(layer), candidates);
            }
            if (candidates.Count != 1) return;
            var candidate = candidates.First();
            if (observed.TryGetValue(key, out var previous))
            {
                if (previous != candidate)
                {
                    observed.Remove(key);
                    if (ambiguous.Count < 128) ambiguous.Add(key);
                    log?.LogWarning("[Entanglement] Conflicting native clip observations for " + key);
                }
                return;
            }
            observed.Add(key, candidate);
            log?.LogInfo("[Entanglement] Observed native trigger " + key + " => " + candidate.name);
        }

        private static void Collect(AnimatorClipInfo[] clips, AnimatorStateInfo state, HashSet<AnimationClip> candidates)
        {
            foreach (var info in clips)
            {
                var clip = info.clip;
                if (!clip || clip.legacy || clip.isLooping || info.weight < .6f) continue;
                var hits = clip.events.Where(e => IsHit(e.functionName)).ToArray();
                if (hits.Length == 1 && Math.Abs(state.normalizedTime * clip.length - hits[0].time) <= .12f)
                    candidates.Add(clip);
            }
        }

        private static void ResetController(RuntimeAnimatorController controller)
        {
            if (observedController == controller) return;
            observedController = controller;
            observed.Clear(); ambiguous.Clear();
        }

        internal static void ClearObservations()
        {
            observedController = null; observed.Clear(); ambiguous.Clear();
        }

        internal static string Trigger(Attack attack) => attack.m_attackChainLevels > 1 || attack.m_attackRandomAnimations > 1
            ? attack.m_attackAnimation + "0" : attack.m_attackAnimation;

        internal static string Normalize(string name) => new string((name ?? "").Where(char.IsLetterOrDigit)
            .Select(char.ToLowerInvariant).ToArray());

        // Verified live on Valheim 1.0.32: native first-chain trigger names
        // are not the imported AnimationClip names. Require an exact clip
        // match and still validate its real hit event below.
        internal static string VerifiedClipName(string trigger)
        {
            switch (trigger)
            {
                case "swing_longsword0": return "Attack1";
                case "greatsword0": return "Greatsword BaseAttack (1)";
                default: return null;
            }
        }

        internal static bool IsHit(string name) => name == "Hit" || name == "OnAttackTrigger";

        internal static EntanglementAttackTimeline Resolve(Animator animator, Attack attack)
        {
            if (!animator || !animator.runtimeAnimatorController || !EntanglementNativeMelee.Supported(attack)) return null;
            ResetController(animator.runtimeAnimatorController);
            var key = Trigger(attack);
            var trigger = Normalize(key);
            if (trigger.Length == 0 || ambiguous.Contains(key)) return null;
            var verified = VerifiedClipName(key);
            var clips = animator.runtimeAnimatorController.animationClips.Where(c => c && !c.legacy && !c.isLooping
                && (verified != null ? string.Equals(c.name, verified, StringComparison.Ordinal)
                    : Normalize(c.name) == trigger)).Distinct().ToArray();
            AnimationClip clip;
            if (!observed.TryGetValue(key, out clip) || !clip)
            {
                if (clips.Length != 1) return null;
                clip = clips[0];
            }
            var events = clip.events.OrderBy(e => e.time).ToArray();
            var hits = events.Where(e => IsHit(e.functionName)).ToArray();
            // The one-strike receipt cannot represent a multi-event combo.
            if (hits.Length != 1 || hits[0].time < 0 || hits[0].time >= clip.length) return null;
            // Ignore nonpositive/nonfinite speed commands in the detached
            // prototype rather than rejecting an otherwise valid melee clip.
            // The visual timeline must keep progressing to its native hit.
            var speeds = events.Where(e => e.functionName == "Speed" && e.floatParameter > 0f
                && !float.IsNaN(e.floatParameter) && !float.IsInfinity(e.floatParameter)).ToArray();
            return new EntanglementAttackTimeline(clip, hits[0].time, speeds);
        }

        // One compact diagnostic per rejected cast, for live asset inspection.
        // Dedicated-server CI lacks the player's AnimatorController assets.
        internal static void LogCandidates(Animator animator, BepInEx.Logging.ManualLogSource log)
        {
            if (!animator || !animator.runtimeAnimatorController) return;
            var clips = animator.runtimeAnimatorController.animationClips.Where(c => c && !c.legacy)
                .Distinct().Where(c => c.events.Any(e => IsHit(e.functionName))).Take(120)
                .Select(c => c.name + " (" + string.Join(",", c.events.Where(e => IsHit(e.functionName))
                    .Select(e => e.time.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture))) + ")");
            log.LogInfo("[Entanglement] Native hit clips: " + string.Join("; ", clips));
        }

        internal float Advance(float seconds)
        {
            if (seconds <= 0 || float.IsNaN(seconds) || float.IsInfinity(seconds)) return Position;
            while (speedIndex < speeds.Length)
            {
                var next = speeds[speedIndex];
                var remaining = Math.Max(0f, next.time - Position) / speed;
                if (remaining > seconds) break;
                seconds -= remaining;
                Position = Math.Max(Position, next.time);
                speed = next.floatParameter;
                speedIndex++;
            }
            Position = Math.Min(Clip.length, Position + seconds * speed);
            return Position;
        }
    }
}
