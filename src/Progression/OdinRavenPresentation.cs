using System;
using System.Linq;
using UnityEngine;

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

        internal void Initialize(Renderer[] selected)
        {
            bodies = selected;
            animators = GetComponentsInChildren<Animator>(true)
                .Where(a => a && a.runtimeAnimatorController
                    && bodies.Any(b => b && (b.transform == a.transform || b.transform.IsChildOf(a.transform))))
                .ToArray();
            introduced = new bool[animators.Length];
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
