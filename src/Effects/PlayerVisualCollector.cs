using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using ReddeqsUtilitySorcery.Equipment;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Effects
{
    // Discover the actual equipped geometry, not just the root renderer of a
    // prefab. The visual-subtree fallback also covers nested modded equipment
    // and native slot field changes without scanning the entire player object.
    internal static class PlayerVisualCollector
    {
        private static readonly FieldInfo[] Slots = Array.ConvertAll(new[] {
            "m_helmetItemInstance", "m_hairItemInstance", "m_beardItemInstance", "m_chestItemInstances",
            "m_legItemInstances", "m_shoulderItemInstances", "m_utilityItemInstances", "m_trinketItemInstances",
            "m_leftItemInstance", "m_rightItemInstance", "m_leftBackItemInstance", "m_rightBackItemInstance"
        }, name => typeof(VisEquipment).GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic));

        private static readonly HashSet<string> Diagnostics = new HashSet<string>();

        // Bounded per mesh/reason diagnostics, not one message per phantom refresh.
        internal static void Report(Renderer source, string reason)
        {
            if (!source || Diagnostics.Count >= 128) return;
            var mesh = SourceMesh(source);
            string key = source.name + "/" + (mesh ? mesh.name : "no mesh") + ": " + reason;
            if (Diagnostics.Add(key)) AbilityEffectEvents.Log?.LogInfo("[ShiftVisual] " + key);
        }

        internal static bool Visible(Renderer source) => source && source.enabled
            && !source.forceRenderingOff && source.gameObject.activeInHierarchy;

        internal static Mesh SourceMesh(Renderer source)
        {
            if (source is SkinnedMeshRenderer skin) return skin.sharedMesh;
            if (source is MeshRenderer && source.TryGetComponent<MeshFilter>(out var filter)) return filter.sharedMesh;
            return null;
        }

        // Mesh-based particles and enchantment effects can be MeshRenderers,
        // too. Do not copy materials that are exclusively effect shaders.
        internal static bool IsEffectShaderName(string name) =>
            !string.IsNullOrEmpty(name) && (name.IndexOf("particle", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("trail", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("distortion", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("additive", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("decal", StringComparison.OrdinalIgnoreCase) >= 0);

        private static bool IsEffect(Renderer source)
        {
            var rim = SurfaceGlowSystem.Current?.RimShader;
            var materials = source.sharedMaterials;
            if (materials.Length == 0) return true;
            foreach (var material in materials)
                if (material && material.shader && material.shader != rim && !IsEffectShaderName(material.shader.name))
                    return false;
            return true;
        }

        private static bool OwnedVisual(Transform root, Transform child, Transform mark)
        {
            for (var node = child; node; node = node.parent)
            {
                if (node == mark || node.name == "Shift moving contour") return false;
                if (node == root) return true;
                // Do not copy an independently owned world item, creature or
                // networked attachment nested beneath the player's model.
                if (node.GetComponent<Character>() || node.GetComponent<ItemDrop>()
                    || node.GetComponent<ZNetView>()) return false;
            }
            return false;
        }

        private static int FirstVisibleLod(LOD[] lods)
        {
            for (int i = 0; i < lods.Length; i++)
                foreach (var renderer in lods[i].renderers)
                    if (Visible(renderer) && SourceMesh(renderer)) return i;
            return -1;
        }

        private static bool UsesActorRig(SkinnedMeshRenderer skin, Transform actor)
        {
            if (skin.rootBone && skin.rootBone.IsChildOf(actor)) return true;
            foreach (var bone in skin.bones)
                if (bone && bone.IsChildOf(actor)) return true;
            return false;
        }

        // Culling bounds on armor/cloth may be padded, in root-bone space, or
        // stale until its first render. Never use them to reject a rigged
        // garment: validate the actual baked vertices instead.
        internal static bool AcceptSourceBounds(bool rigged, float score)
            => rigged || (!float.IsNaN(score) && !float.IsInfinity(score));

        internal static void Collect(Player player, VisEquipment gear, SkinnedMeshRenderer body, List<Renderer> output)
        {
            output.Clear();
            if (!player || !gear || !Visible(body) || !body.sharedMesh) return;
            var mark = player.GetComponent<SorcerersMarkVisualController>()?.EffectAnchor;
            var roots = new List<Transform>();
            var rootSet = new HashSet<Transform>();
            void AddRoot(GameObject item)
            {
                if (item && item.activeInHierarchy && item.transform != player.transform
                    && item.transform.IsChildOf(player.transform) && rootSet.Add(item.transform))
                    roots.Add(item.transform);
            }

            // Explicit slots may live outside the body model's branch.
            foreach (var slot in Slots)
            {
                var value = slot?.GetValue(gear);
                if (value is GameObject item) AddRoot(item);
                else if (value is IEnumerable items)
                    foreach (var entry in items) if (entry is GameObject part) AddRoot(part);
            }

            // Same actor visual boundary used by the anomaly player echoes.
            // Never fall back to the full player hierarchy.
            var visual = body.transform;
            while (visual.parent && visual.parent != player.transform) visual = visual.parent;
            if (visual.parent == player.transform) AddRoot(visual.gameObject);

            // Compute exclusions across all roots before enumerating meshes:
            // a renderer in a nested slot may also belong to a parent LOD.
            var lower = new HashSet<Renderer>();
            var groups = new HashSet<LODGroup>();
            foreach (var root in roots)
                foreach (var group in root.GetComponentsInChildren<LODGroup>(true))
                {
                    if (!group || !groups.Add(group)) continue;
                    var lods = group.GetLODs();
                    if (lods.Length == 0) continue;
                    int selected = FirstVisibleLod(lods);
                    if (selected < 0) continue;
                    var first = new HashSet<Renderer>(lods[selected].renderers);
                    for (int i = 0; i < lods.Length; i++)
                        if (i != selected)
                            foreach (var renderer in lods[i].renderers)
                                if (renderer && !first.Contains(renderer)) lower.Add(renderer);
                }

            // Body first; retain the existing failure behavior if its pose
            // cannot be baked. Overlapping slot and visual roots are deduped.
            output.Add(body);
            var seen = new HashSet<Renderer> { body };
            foreach (var root in roots)
                foreach (var source in root.GetComponentsInChildren<Renderer>(false))
                {
                    if (!Visible(source) || seen.Contains(source)
                        || !OwnedVisual(root, source.transform, mark)) continue;
                    var mesh = SourceMesh(source);
                    if (!mesh || mesh.vertexCount == 0 || mesh.subMeshCount == 0) continue;
                    if (lower.Contains(source)) { Report(source, "excluded lower LOD"); continue; }
                    bool rigged = source is SkinnedMeshRenderer skin && UsesActorRig(skin, player.transform);
                    // An actual actor-bound skinned garment is stronger evidence
                    // of equipment than the original material's shader name.
                    // Our own shell is excluded structurally in OwnedVisual.
                    if (!rigged && IsEffect(source)) { Report(source, "excluded effect material"); continue; }
                    float score = rigged ? 0f : OdinSpectralPresence.PoseScore(source.bounds, source.bounds,
                        player.transform.position + Vector3.up);
                    if (!AcceptSourceBounds(rigged, score)) { Report(source, "excluded source bounds"); continue; }
                    if (seen.Add(source)) { output.Add(source); Report(source, "collected"); }
                }
        }

        // Unlike a player, a creature need not have VisEquipment or a humanoid
        // body mesh (deer, trolls, and modded creatures all use different rigs).
        internal static void CollectCreature(Character creature, Bounds bodyBounds, List<Renderer> output)
        {
            output.Clear();
            if (!creature) return;
            var actor = creature.transform;
            var lower = new HashSet<Renderer>();
            foreach (var group in actor.GetComponentsInChildren<LODGroup>(true))
            {
                if (!group || !OwnedVisual(actor, group.transform, null)) continue;
                var lods = group.GetLODs();
                var selected = FirstVisibleLod(lods);
                if (selected < 0) continue;
                var selectedRenderers = new HashSet<Renderer>(lods[selected].renderers);
                for (int i = 0; i < lods.Length; i++)
                    if (i != selected)
                        foreach (var renderer in lods[i].renderers)
                            if (renderer && !selectedRenderers.Contains(renderer)) lower.Add(renderer);
            }
            foreach (var source in actor.GetComponentsInChildren<Renderer>(false))
            {
                if (!Visible(source) || lower.Contains(source) || !OwnedVisual(actor, source.transform, null)) continue;
                var mesh = SourceMesh(source);
                if (!mesh || mesh.vertexCount == 0 || mesh.subMeshCount == 0) continue;
                bool rigged = source is SkinnedMeshRenderer skin && UsesActorRig(skin, actor);
                if (!rigged && IsEffect(source)) continue;
                // Rigged meshes can have stale animation bounds: validate their
                // actual baked pose separately. Never copy a foreign or vast
                // static renderer merely because it was nested below the actor.
                if (!(source is SkinnedMeshRenderer) && !ShiftPoseBaker.ValidCreaturePose(source.bounds, source.bounds, bodyBounds)) continue;
                output.Add(source);
            }
        }
    }
}
