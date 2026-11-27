using System;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace ReddeqsUtilitySorcery.Progression
{
    // Owned by the private visual root. Only a single clip is evaluated;
    // no native controller, state-machine behaviours, events or root motion.
    internal sealed class OdinLocalAnimator : MonoBehaviour
    {
        private Animator animator;
        private AnimationClip current;
        private PlayableGraph graph;
        private AnimationClipPlayable playable;
        private bool failed;

        internal void Initialize(Animator target) => animator = target;

        internal void Pose(AnimationClip clip, float elapsed)
        {
            if (failed || !animator || !clip || clip.length <= 0f) return;
            var position = transform.position;
            var rotation = transform.rotation;
            var scale = transform.localScale;
            try
            {
                if (current != clip || !graph.IsValid())
                {
                    Release();
                    graph = PlayableGraph.Create("Private Odin clip");
                    graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                    playable = AnimationClipPlayable.Create(graph, clip);
                    playable.SetApplyFootIK(false);
                    playable.SetApplyPlayableIK(false);
                    var output = AnimationPlayableOutput.Create(graph, "Private visual", animator);
                    output.SetSourcePlayable(playable);
                    graph.Play();
                    current = clip;
                }
                playable.SetTime(Mathf.Repeat(elapsed, clip.length));
                graph.Evaluate(0f);
            }
            catch (Exception error)
            {
                failed = true;
                Release();
                Debug.LogWarning("[AwakeningPath] Private visual animation disabled: " + error.Message);
            }
            finally
            {
                transform.SetPositionAndRotation(position, rotation);
                transform.localScale = scale;
            }
        }

        private void Release()
        {
            if (graph.IsValid()) graph.Destroy();
            graph = default;
            current = null;
        }
        private void OnDisable() => Release();
        private void OnDestroy() => Release();
    }
}
