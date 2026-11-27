using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Jotunn.Managers;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Progression
{
    // Never instantiate the native NPC prefab (not even inactive). Rebuild only
    // transform/render hierarchies. No gameplay component can run Awake or create a ZDO.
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

        internal static GameObject Create(GameObject source, string name, Vector3 position, Quaternion rotation)
        {
            if (!source) return null;
            var root = new GameObject(name);
            root.SetActive(false);
            try
            {
                var map = new Dictionary<Transform, Transform>();
                CopyHierarchy(source.transform, root.transform, map);
                int visible = 0;
                // The native Raven hides its model until it receives a tutorial.
                // Reveal only the model hierarchy; never copy its scripts or markers.
                var raven = source.GetComponent<Raven>();
                var nativeVisual = raven ? AccessTools.Field(raven.GetType(), "m_visual")?.GetValue(raven) : null;
                var visualTransform = nativeVisual is GameObject go ? go.transform : (nativeVisual as Component)?.transform;
                if (visualTransform && map.TryGetValue(visualTransform, out var model))
                    for (var t = model; t && t != root.transform; t = t.parent) t.gameObject.SetActive(true);
                foreach (var entry in map)
                {
                    var original = entry.Key;
                    var target = entry.Value.gameObject;
                    var mesh = original.GetComponent<MeshFilter>();
                    var renderer = original.GetComponent<MeshRenderer>();
                    if (mesh && mesh.sharedMesh && renderer)
                    {
                        target.AddComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
                        var copy = target.AddComponent<MeshRenderer>();
                        CopyRenderer(renderer, copy);
                        if (renderer.enabled && (VisibleUnder(source.transform, original)
                            || visualTransform && (original == visualTransform || original.IsChildOf(visualTransform))))
                        { RevealPath(target.transform, root.transform); visible++; }
                    }
                    var skin = original.GetComponent<SkinnedMeshRenderer>();
                    if (skin && skin.sharedMesh)
                    {
                        var bones = skin.bones;
                        if (bones.Any(b => b && !map.ContainsKey(b))) continue;
                        var copy = target.AddComponent<SkinnedMeshRenderer>();
                        copy.sharedMesh = skin.sharedMesh;
                        copy.bones = bones.Select(b => b ? map[b] : null).ToArray();
                        if (skin.rootBone && map.TryGetValue(skin.rootBone, out var bone)) copy.rootBone = bone;
                        copy.localBounds = skin.localBounds;
                        copy.updateWhenOffscreen = true;
                        CopyRenderer(skin, copy);
                        if (skin.enabled && (VisibleUnder(source.transform, original)
                            || visualTransform && (original == visualTransform || original.IsChildOf(visualTransform))))
                        { RevealPath(target.transform, root.transform); visible++; }
                    }
                }
                if (visible == 0) { UnityEngine.Object.Destroy(root); return null; }
                // Bind to the exact copied transform of the original Animator.
                // Do not guess its name or copy its runtime controller.
                var sourceAnimator = source.GetComponentInChildren<Animator>(true);
                if (sourceAnimator && map.TryGetValue(sourceAnimator.transform, out var animatorTransform))
                {
                    RevealPath(animatorTransform, root.transform);
                    var animator = animatorTransform.gameObject.AddComponent<Animator>();
                    animator.avatar = sourceAnimator.avatar;
                    animator.applyRootMotion = false;
                    animator.fireEvents = false;
                    animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    root.AddComponent<OdinLocalAnimator>().Initialize(animator);
                }
                root.transform.SetPositionAndRotation(position, rotation);
                root.SetActive(true);
                return root;
            }
            catch
            {
                UnityEngine.Object.Destroy(root);
                throw;
            }
        }

        private static void RevealPath(Transform child, Transform root)
        {
            for (var t = child; t && t != root; t = t.parent) t.gameObject.SetActive(true);
        }

        private static bool VisibleUnder(Transform root, Transform t)
        {
            while (t != root)
            {
                if (!t.gameObject.activeSelf) return false;
                t = t.parent;
            }
            return true;
        }

        private static void CopyHierarchy(Transform source, Transform target, Dictionary<Transform, Transform> map)
        {
            map.Add(source, target);
            target.localScale = source.localScale;
            target.gameObject.layer = source.gameObject.layer;
            for (int i = 0; i < source.childCount; i++)
            {
                var child = source.GetChild(i);
                var copy = new GameObject(child.name);
                copy.SetActive(child.gameObject.activeSelf);
                copy.transform.SetParent(target, false);
                copy.transform.localPosition = child.localPosition;
                copy.transform.localRotation = child.localRotation;
                CopyHierarchy(child, copy.transform, map);
            }
        }

        private static void CopyRenderer(Renderer source, Renderer target)
        {
            target.sharedMaterials = source.sharedMaterials;
            target.enabled = source.enabled;
            target.shadowCastingMode = source.shadowCastingMode;
            target.receiveShadows = source.receiveShadows;
            var properties = new MaterialPropertyBlock();
            source.GetPropertyBlock(properties);
            target.SetPropertyBlock(properties);
        }

        // Select only animation data for our inert render hierarchy.
        // Never attach the native Animator controller or its state behaviours.
        internal static AnimationClip FindClip(GameObject prefab, string fragment)
        {
            if (!prefab) return null;
            var animator = prefab.GetComponentInChildren<Animator>(true);
            if (!animator || !animator.runtimeAnimatorController) return null;
            return animator.runtimeAnimatorController.animationClips.FirstOrDefault(c =>
                c && c.name.IndexOf(fragment, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        internal static void Pose(GameObject visual, AnimationClip clip, float elapsed)
        {
            if (!visual || !clip) return;
            var animator = visual.GetComponent<OdinLocalAnimator>();
            if (animator) animator.Pose(clip, elapsed);
        }
    }
}
