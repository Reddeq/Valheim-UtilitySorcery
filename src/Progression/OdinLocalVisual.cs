using System;
using System.Linq;
using HarmonyLib;
using Jotunn.Managers;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Progression
{
    // Clone native presentation under an inactive parent. Remove all gameplay
    // components before activation; no native NPC Awake or ZDO registration.
    internal static class OdinLocalVisual
    {
        internal static GameObject OdinPrefab()
        {
            var prefab = PrefabManager.Instance.GetPrefab("odin");
            if (prefab) return prefab;
            return PrefabManager.Cache.GetPrefab<GameObject>("odin");
        }

        // Ravens contains both Hugin and Munin. Never use that entire container
        // as a model; pick the actual Hugin, including inactive scene instances.
        private static GameObject Hugin(GameObject source)
        {
            if (!source) return null;
            var raven = source.GetComponentsInChildren<Raven>(true)
                .FirstOrDefault(r => r && r.gameObject.name.StartsWith("Hugin", StringComparison.OrdinalIgnoreCase));
            if (!raven) raven = source.GetComponent<Raven>();
            return raven ? raven.gameObject : null;
        }

        internal static GameObject RavenPrefab()
        {
            foreach (var raven in Resources.FindObjectsOfTypeAll<Raven>())
                if (raven && raven.gameObject.name.StartsWith("Hugin", StringComparison.OrdinalIgnoreCase))
                    return raven.gameObject;
            foreach (var name in new[] { "Hugin", "Ravens", "Raven" })
            {
                var hugin = Hugin(PrefabManager.Cache.GetPrefab<GameObject>(name));
                if (hugin) return hugin;
            }
            var workbench = PrefabManager.Instance.GetPrefab("piece_workbench");
            if (workbench)
                foreach (var guide in workbench.GetComponentsInChildren<GuidePoint>(true))
                {
                    var value = AccessTools.Field(guide.GetType(), "m_ravenPrefab")?.GetValue(guide);
                    var hugin = Hugin(value is GameObject go ? go : (value as Component)?.gameObject);
                    if (hugin) return hugin;
                }
            return null;
        }

        internal static bool IsPresentation(Type type) =>
            type == typeof(Transform) || type == typeof(MeshFilter)
            || type == typeof(MeshRenderer) || type == typeof(SkinnedMeshRenderer)
            || type == typeof(Animator) || type == typeof(AudioSource)
            || type == typeof(ParticleSystem) || type == typeof(ParticleSystemRenderer)
            || type == typeof(Light) || type == typeof(LODGroup)
            || type == typeof(BillboardRenderer) || type == typeof(TrailRenderer)
            || type == typeof(LineRenderer);

        internal static GameObject Create(GameObject source, string name, Vector3 position, Quaternion rotation)
        {
            if (!source) return null;
            var stage = new GameObject("PrivateAwakeningInactive");
            stage.SetActive(false);
            GameObject clone = null;
            try
            {
                clone = UnityEngine.Object.Instantiate(source, stage.transform, false);
                clone.SetActive(false);
                clone.name = name;
                // Resolve native presentation references on the clone, never on
                // the live Hugin. Unity remaps references into the cloned tree.
                var raven = clone.GetComponent<Raven>();
                var visual = raven ? AccessTools.Field(raven.GetType(), "m_visual")?.GetValue(raven) as GameObject : null;
                var marker = raven ? AccessTools.Field(raven.GetType(), "m_exclamation")?.GetValue(raven) as GameObject : null;
                if (visual && visual.transform.IsChildOf(clone.transform)) visual.SetActive(true);
                if (marker && marker.transform.IsChildOf(clone.transform) && marker != visual) marker.SetActive(false);

                // DestroyImmediate is intentional on the isolated, inactive clone:
                // deferred destruction would let stripped components run Awake.
                // Repeat for RequireComponent dependencies, and fail closed.
                for (int pass = 0; pass < 4; pass++)
                {
                    var unwanted = clone.GetComponentsInChildren<Component>(true)
                        .Where(c => c && !IsPresentation(c.GetType())).ToArray();
                    if (unwanted.Length == 0) break;
                    foreach (var component in unwanted)
                        if (component) UnityEngine.Object.DestroyImmediate(component);
                }
                if (clone.GetComponentsInChildren<Component>(true).Any(c => !c || !IsPresentation(c.GetType())))
                    throw new InvalidOperationException("Private actor still contains non-presentation components.");

                foreach (var animator in clone.GetComponentsInChildren<Animator>(true))
                {
                    // Native controllers may contain executable behaviours. Fail
                    // closed instead of running game logic on a presentation copy.
                    if (animator.GetBehaviours<StateMachineBehaviour>().Length != 0)
                    {
                        animator.runtimeAnimatorController = null;
                        continue;
                    }
                    animator.applyRootMotion = false;
                    animator.fireEvents = false;
                    animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    animator.enabled = true;
                }
                foreach (var skin in clone.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    skin.updateWhenOffscreen = true;
                clone.transform.SetParent(null, false);
                clone.transform.SetPositionAndRotation(position, rotation);
                clone.SetActive(true);
                if (!clone.GetComponentsInChildren<Renderer>(false).Any(r => r.enabled))
                    throw new InvalidOperationException("Native private actor has no active renderer.");
                return clone;
            }
            catch
            {
                if (clone) { clone.SetActive(false); UnityEngine.Object.Destroy(clone); }
                throw;
            }
            finally { UnityEngine.Object.Destroy(stage); }
        }

        // Only use parameters that exist on the original controller. Never
        // change its shared asset. Drive native states through the local Animator.
        internal static void SetFlying(GameObject visual, bool flying)
        {
            if (!visual) return;
            foreach (var animator in visual.GetComponentsInChildren<Animator>(false))
            {
                if (!animator.runtimeAnimatorController) continue;
                foreach (var parameter in animator.parameters)
                {
                    if (parameter.type != AnimatorControllerParameterType.Bool) continue;
                    if (parameter.name.Equals("flying", StringComparison.OrdinalIgnoreCase)
                        || parameter.name.Equals("fly", StringComparison.OrdinalIgnoreCase))
                        animator.SetBool(parameter.nameHash, flying);
                    else if (parameter.name.Equals("away", StringComparison.OrdinalIgnoreCase))
                        animator.SetBool(parameter.nameHash, false);
                }
            }
        }

        internal static void Talk(GameObject visual)
        {
            if (!visual) return;
            foreach (var animator in visual.GetComponentsInChildren<Animator>(false))
                if (animator.runtimeAnimatorController)
                    foreach (var parameter in animator.parameters)
                        if (parameter.type == AnimatorControllerParameterType.Trigger && parameter.name == "talk")
                            animator.SetTrigger(parameter.nameHash);
        }
    }
}
