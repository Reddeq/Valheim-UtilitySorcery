using System;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace ReddeqsUtilitySorcery.Dreams
{
    // A single audited clip, not an enemy state machine. No AI parameters, state
    // behaviours, animation-event receivers, root motion or IK callbacks are needed.
    internal sealed class DreamNpcIdle : MonoBehaviour
    {
        private Animator animator;
        private AnimationClip idle;
        private PlayableGraph graph;
        private AnimationClipPlayable clip;
        private Vector3 position, scale;
        private Quaternion rotation;
        private double time;
        internal static double LoopTime(double time, double duration)
        {
            if (double.IsNaN(time) || double.IsInfinity(time) || time < 0
                || double.IsNaN(duration) || double.IsInfinity(duration) || duration <= 0)
                throw new ArgumentOutOfRangeException(nameof(time));
            return time % duration;
        }
        internal void Initialize(Animator target, AnimationClip animation)
        {
            animator = target; idle = animation; Pin(); StartPlayback();
        }
        internal void Pin()
        { position = transform.localPosition; rotation = transform.localRotation; scale = transform.localScale; }
        private void StartPlayback()
        {
            if (!animator || !idle || graph.IsValid()) return;
            time = 0; LoopTime(time, idle.length);
            animator.runtimeAnimatorController = null;
            animator.applyRootMotion = false; animator.fireEvents = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; animator.enabled = true;
            try
            {
                graph = PlayableGraph.Create("Dream NPC idle"); graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                clip = AnimationClipPlayable.Create(graph, idle); clip.SetApplyFootIK(false); clip.SetApplyPlayableIK(false);
                var output = AnimationPlayableOutput.Create(graph, "Idle", animator); output.SetSourcePlayable(clip);
                graph.Play(); Sample();
            }
            catch { Release(); throw; }
        }
        private void Sample()
        {
            try { clip.SetTime(time); graph.Evaluate(0); }
            finally
            {
                // Generic clips may also bind the model root. Preserve its fitted
                // pose/scale as well as leaving the interaction anchor untouched.
                transform.localPosition = position; transform.localRotation = rotation; transform.localScale = scale;
            }
        }
        private void LateUpdate()
        {
            if (!graph.IsValid()) return;
            if (!animator || !idle) { Release(); return; }
            time = LoopTime(time + Time.deltaTime, idle.length); Sample();
        }
        private void OnEnable() => StartPlayback();
        private void OnDisable() => Release();
        private void OnDestroy() => Release();
        private void Release()
        {
            if (graph.IsValid()) graph.Destroy();
            graph = default;
            if (animator) animator.enabled = false;
        }
    }
}
