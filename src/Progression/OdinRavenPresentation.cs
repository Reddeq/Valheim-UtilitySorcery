using System;
using System.Linq;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace ReddeqsUtilitySorcery.Progression
{
    // Private clone only. The native raven controller begins in a hidden
    // state until its appearance trigger is fired. Guard the selected body
    // after animation evaluation, without enabling tutorial icons or FX.
    internal sealed class OdinRavenPresentation : MonoBehaviour
    {
        private Renderer[] bodies = Array.Empty<Renderer>();
        private Animator[] animators = Array.Empty<Animator>();
        private bool[] introduced = Array.Empty<bool>();
        private bool reportedRepair;
        private bool flying, flightFailed;
        private Animator flightAnimator;
        private AnimationClip flightClip;
        private PlayableGraph flightGraph;
        private AnimationClipPlayable flightPlayable;
        private float flightTime;

        internal static int FlightClipScore(string name)
        {
            if (string.IsNullOrEmpty(name)) return -1;
            var n = name.ToLowerInvariant();
            if (n.Contains("teleport") || n.Contains("land") || n.Contains("takeoff")
                || n.Contains("take_off") || n.Contains("flyaway") || n.Contains("fly_away")
                || n.Contains("flyout") || n.Contains("fly_out") || n.Contains("death")) return -1;
            if (n.Contains("flight") || n.Contains("flying") || n.Contains("fly")) return 3;
            if (n.Contains("flap")) return 2;
            if (n.Contains("glide")) return 1;
            return -1;
        }

        internal void SetFlying(bool value)
        {
            if (flying == value) return;
            flying = value;
            flightTime = 0f;
            if (!flying) StopFlight(true);
        }

        private void FindFlight()
        {
            foreach (var animator in animators)
            {
                if (!animator || !animator.runtimeAnimatorController) continue;
                var clips = animator.runtimeAnimatorController.animationClips;
                var clip = clips.Where(c => c && c.length > 0f && FlightClipScore(c.name) >= 0)
                    .OrderByDescending(c => FlightClipScore(c.name)).ThenByDescending(c => c.isLooping)
                    .FirstOrDefault();
                Debug.Log("[AwakeningPath] Raven native clips: "
                    + string.Join(", ", clips.Where(c => c).Select(c => c.name)));
                Debug.Log("[AwakeningPath] Raven native parameters: "
                    + string.Join(", ", animator.parameters.Select(p => p.name + ":" + p.type)));
                if (clip && (!flightClip || FlightClipScore(clip.name) > FlightClipScore(flightClip.name)))
                { flightAnimator = animator; flightClip = clip; }
            }
        }

        private void TickFlight()
        {
            if (!flying || flightFailed || !flightAnimator || !flightClip
                || !flightAnimator.isActiveAndEnabled || !flightAnimator.isInitialized) return;
            try
            {
                if (!flightGraph.IsValid())
                {
                    flightGraph = PlayableGraph.Create("Private Hugin flight");
                    flightGraph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                    flightPlayable = AnimationClipPlayable.Create(flightGraph, flightClip);
                    flightPlayable.SetApplyFootIK(false);
                    flightPlayable.SetApplyPlayableIK(false);
                    var output = AnimationPlayableOutput.Create(flightGraph, "Native flight clip", flightAnimator);
                    output.SetSourcePlayable(flightPlayable);
                    flightGraph.Play();
                    Debug.Log("[AwakeningPath] Raven flight clip: " + flightClip.name);
                }
                var pos = transform.position;
                var rot = transform.rotation;
                var scale = transform.localScale;
                try
                {
                    flightTime += Time.deltaTime;
                    flightPlayable.SetTime(Mathf.Repeat(flightTime, flightClip.length));
                    flightGraph.Evaluate(0f);
                }
                finally
                {
                    transform.SetPositionAndRotation(pos, rot);
                    transform.localScale = scale;
                }
            }
            catch (Exception error)
            {
                flightFailed = true;
                StopFlight(true);
                Debug.LogWarning("[AwakeningPath] Raven flight clip unavailable: " + error.Message);
            }
        }

        private void StopFlight(bool restore)
        {
            if (!flightGraph.IsValid()) return;
            flightGraph.Destroy();
            flightGraph = default;
            if (restore && flightAnimator && flightAnimator.isActiveAndEnabled
                && flightAnimator.runtimeAnimatorController)
            {
                // Re-enter the visible native controller state after releasing
                // the temporary flight graph; keep the original rig/controller.
                flightAnimator.Rebind();
                for (int i = 0; i < animators.Length; i++)
                    if (animators[i] == flightAnimator) introduced[i] = false;
            }
        }

        private void OnDisable() => StopFlight(false);
        private void OnDestroy() => StopFlight(false);

        internal void Initialize(Renderer[] selected)
        {
            bodies = selected;
            animators = GetComponentsInChildren<Animator>(true)
                .Where(a => a && a.runtimeAnimatorController
                    && bodies.Any(b => b && (b.transform == a.transform || b.transform.IsChildOf(a.transform))))
                .ToArray();
            introduced = new bool[animators.Length];
            FindFlight();
            if (!flightClip) Debug.LogWarning("[AwakeningPath] No native looping flight clip found; trying native flight parameters.");
        }

        internal Renderer Body => bodies.FirstOrDefault(b => b && b.gameObject.activeInHierarchy)
            ?? bodies.FirstOrDefault(b => b);

        private void Update()
        {
            for (int i = 0; i < animators.Length; i++)
            {
                var animator = animators[i];
                if (introduced[i] || !animator || !animator.isActiveAndEnabled || !animator.isInitialized) continue;
                introduced[i] = true;
                var parameters = animator.parameters;
                var appearance = parameters.FirstOrDefault(p =>
                    p.type == AnimatorControllerParameterType.Trigger && p.name == "teleportin");
                if (appearance != null)
                {
                    animator.SetTrigger(appearance.nameHash);
                    Debug.Log("[AwakeningPath] Native raven appearance trigger: teleportin");
                }
                else Debug.LogWarning("[AwakeningPath] Native raven has no teleportin trigger; parameters="
                    + string.Join(", ", parameters.Select(p => p.name + ":" + p.type)));
            }
        }

        private void LateUpdate()
        {
            TickFlight();
            // Animation curves can deactivate a nested mesh even when the
            // renderer itself is enabled. Repair only the selected body paths.
            foreach (var renderer in bodies)
            {
                if (!renderer) continue;
                if (!renderer.gameObject.activeInHierarchy || !renderer.enabled || renderer.forceRenderingOff)
                {
                    if (!reportedRepair)
                    {
                        reportedRepair = true;
                        Debug.Log("[AwakeningPath] Restoring private raven body after animation: " + renderer.name);
                    }
                    for (var t = renderer.transform; t && t != transform; t = t.parent)
                        if (!t.gameObject.activeSelf) t.gameObject.SetActive(true);
                    renderer.enabled = true;
                    renderer.forceRenderingOff = false;
                }
            }
        }
    }
}
