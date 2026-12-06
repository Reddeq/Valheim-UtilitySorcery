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

        internal static string Trigger(Attack attack) => attack.m_attackChainLevels > 1 || attack.m_attackRandomAnimations > 1
            ? attack.m_attackAnimation + "0" : attack.m_attackAnimation;

        internal static string Normalize(string name) => new string((name ?? "").Where(char.IsLetterOrDigit)
            .Select(char.ToLowerInvariant).ToArray());

        internal static bool IsHit(string name) => name == "Hit" || name == "OnAttackTrigger";

        internal static EntanglementAttackTimeline Resolve(Animator animator, Attack attack)
        {
            if (!animator || !animator.runtimeAnimatorController || !EntanglementNativeMelee.Supported(attack)) return null;
            var trigger = Normalize(Trigger(attack));
            if (trigger.Length == 0) return null;
            var clips = animator.runtimeAnimatorController.animationClips.Where(c => c && !c.legacy && !c.isLooping
                && Normalize(c.name) == trigger).Distinct().ToArray();
            if (clips.Length != 1) return null;
            var clip = clips[0];
            var events = clip.events.OrderBy(e => e.time).ToArray();
            var hits = events.Where(e => IsHit(e.functionName)).ToArray();
            // The one-strike receipt cannot represent a multi-event combo.
            if (hits.Length != 1 || hits[0].time < 0 || hits[0].time >= clip.length) return null;
            var speeds = events.Where(e => e.functionName == "Speed").ToArray();
            if (speeds.Any(e => e.floatParameter <= 0f || float.IsNaN(e.floatParameter)
                || float.IsInfinity(e.floatParameter))) return null;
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
