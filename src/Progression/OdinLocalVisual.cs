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
        internal static GameObject OdinPrefab() => PrefabManager.Instance.GetPrefab("odin")
            ?? PrefabManager.Cache.GetPrefab<GameObject>("odin");

        internal static GameObject RavenPrefab()
        {
            var workbench = PrefabManager.Instance.GetPrefab("piece_workbench");
            if (workbench)
                foreach (var guide in workbench.GetComponentsInChildren<GuidePoint>(true))
                {
                    var field = AccessTools.Field(guide.GetType(), "m_ravenPrefab");
                    var value = field?.GetValue(guide);
                    if (value is GameObject prefab && prefab) return prefab;
                    if (value is Component component && component) return component.gameObject;
                }
            foreach (var name in new[] { "Raven", "Ravens", "Hugin" })
            {
                var prefab = PrefabManager.Cache.GetPrefab<GameObject>(name);
                if (prefab && prefab.GetComponentInChildren<Raven>(true)) return prefab;
            }
            // Read only: a loaded native tutorial prefab/model may not be in ZNetScene.
            foreach (var raven in Resources.FindObjectsOfTypeAll<Raven>())
                if (raven && !raven.gameObject.scene.IsValid()) return raven.gameObject;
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
                        if (renderer.enabled && VisibleUnder(source.transform, original)) visible++;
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
                        if (skin.enabled && VisibleUnder(source.transform, original)) visible++;
                    }
                }
                if (visible == 0) { UnityEngine.Object.Destroy(root); return null; }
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

        // Sample only the animation data on our inert render hierarchy.
        // Never attach the native Animator controller or its state behaviours.
        internal static AnimationClip FindClip(GameObject prefab, string fragment)
        {
            if (!prefab) return null;
            var animator = prefab.GetComponentInChildren<Animator>(true);
            if (!animator || !animator.runtimeAnimatorController || animator.transform != prefab.transform) return null;
            return animator.runtimeAnimatorController.animationClips.FirstOrDefault(c =>
                c && c.name.IndexOf(fragment, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        internal static void Pose(GameObject visual, AnimationClip clip, float elapsed)
        {
            if (!visual || !clip || clip.length <= 0) return;
            var position = visual.transform.position;
            var rotation = visual.transform.rotation;
            clip.SampleAnimation(visual, Mathf.Repeat(elapsed, clip.length));
            visual.transform.SetPositionAndRotation(position, rotation);
        }
    }
}
