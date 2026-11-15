using System;
using System.Collections.Generic;
using BepInEx.Logging;
using Jotunn.Managers;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Effects;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReddeqsUtilitySorcery.Items
{
    // Applied to the registered item templates once. Their normal network-spawned
    // copies inherit the visuals; no RPC, local-player reference or frame loop is needed.
    internal sealed class EarlyProgressionItemVisuals : IDisposable
    {
        private readonly ManualLogSource log;
        private readonly SorceryEffectRegistry effects;
        private readonly List<UnityEngine.Object> resources = new List<UnityEngine.Object>();
        private readonly Dictionary<Texture, Texture2D> neutralTextures = new Dictionary<Texture, Texture2D>();
        private const string ClawModelPrefab = "WolfClaw";

        internal EarlyProgressionItemVisuals(ManualLogSource log, SorceryEffectRegistry effects)
        { this.log = log; this.effects = effects; }

        internal void Apply(GameObject prefab, string itemId)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null
                || (ZNet.instance && ZNet.instance.IsDedicated())) return;
            var shift = itemId == SorceryPrefabIds.Items.RunicAntler
                || itemId == SorceryPrefabIds.Items.TremblingNeckTail || itemId == SorceryPrefabIds.Items.DreamPotion;
            bool potion = itemId == SorceryPrefabIds.Items.DreamPotion;
            if (!shift && itemId != SorceryPrefabIds.Items.RunicClaw) return;
            try
            {
                var palette = effects.Resolve(shift ? AbilityIds.Shift : AbilityIds.Telekinesis);
                if (palette == null) throw new InvalidOperationException("Item visual palette is unavailable.");
                if (itemId == SorceryPrefabIds.Items.RunicClaw) ReplaceClawMesh(prefab);
                foreach (var renderer in prefab.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var originals = renderer.sharedMaterials;
                    var materials = new Material[originals.Length];
                    for (var i = 0; i < originals.Length; i++)
                    {
                        var source = originals[i];
                        if (!source || !source.HasProperty("_EmissionColor") || !source.HasProperty("_EmissionMap"))
                            throw new InvalidOperationException("Native item material does not support emission.");
                        var material = new Material(source) { name = itemId + "RunicMaterial" };
                        resources.Add(material);
                        material.EnableKeyword("_EMISSION");
                        // Keep the native surface texture; gentle emission provides self-illumination.
                        // The potion shares a coloured vanilla atlas. Neutralize only
                        // our copy so its red texels cannot cancel the violet tint.
                        var surface = potion ? NeutralTexture(source.mainTexture) : Texture2D.whiteTexture;
                        if (potion) material.mainTexture = surface;
                        material.SetTexture("_EmissionMap", surface);
                        material.SetColor("_EmissionColor", palette.Primary * (potion ? 0.18f : 0.22f));
                        if (material.HasProperty("_Color"))
                            material.SetColor("_Color", material.GetColor("_Color") * Color.Lerp(Color.white, palette.Primary, potion ? 1f : 0.12f));
                        materials[i] = material;
                    }
                    renderer.sharedMaterials = materials;
                }
                AddGlow(prefab, palette.Primary);
            }
            catch (Exception error)
            { log.LogWarning("World item visual could not be fully applied to " + itemId + "; gameplay is unaffected: " + error); }
        }

        internal static Color32 NeutralPixel(Color32 pixel)
        {
            byte light = (byte)((pixel.r * 77 + pixel.g * 150 + pixel.b * 29) >> 8);
            return new Color32(light, light, light, pixel.a);
        }
        private Texture2D NeutralTexture(Texture source)
        {
            if (!source) throw new InvalidOperationException("Native potion surface texture is unavailable.");
            if (neutralTextures.TryGetValue(source, out var cached)) return cached;
            var previous = RenderTexture.active;
            var temporary = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32);
            var texture = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false)
                { name = "DreamPotionNeutralSurface", filterMode = source.filterMode, wrapMode = source.wrapMode };
            resources.Add(texture);
            try
            {
                Graphics.Blit(source, temporary); RenderTexture.active = temporary;
                texture.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
                var pixels = texture.GetPixels32();
                for (int i = 0; i < pixels.Length; i++) pixels[i] = NeutralPixel(pixels[i]);
                texture.SetPixels32(pixels); texture.Apply(false, true);
            }
            finally { RenderTexture.active = previous; RenderTexture.ReleaseTemporary(temporary); }
            neutralTextures.Add(source, texture);
            return texture;
        }

        private static void ReplaceClawMesh(GameObject prefab)
        {
            var source = PrefabManager.Instance.GetPrefab(ClawModelPrefab);
            var sourceFilter = source ? source.GetComponentInChildren<MeshFilter>(true) : null;
            var target = prefab.GetComponentInChildren<MeshFilter>(true);
            var sourceRenderer = sourceFilter ? sourceFilter.GetComponent<MeshRenderer>() : null;
            var targetRenderer = target ? target.GetComponent<MeshRenderer>() : null;
            if (!sourceFilter || !sourceFilter.sharedMesh || !target || !target.sharedMesh || !sourceRenderer || !targetRenderer)
                throw new InvalidOperationException("Verified vanilla WolfClaw mesh is unavailable.");
            // Replace only the visual. Retain the saved item, weight, collider, floating
            // behaviour and pickup rules from the existing Runic Claw prefab.
            var previous = target.sharedMesh.bounds;
            var replacement = sourceFilter.sharedMesh.bounds;
            var scale = previous.size.magnitude / replacement.size.magnitude;
            var offset = previous.center - replacement.center * scale;
            target.transform.localPosition += target.transform.localRotation * Vector3.Scale(offset, target.transform.localScale);
            target.transform.localScale *= scale;
            target.sharedMesh = sourceFilter.sharedMesh;
            targetRenderer.sharedMaterials = sourceRenderer.sharedMaterials;
        }

        private static void AddGlow(GameObject prefab, Color color)
        {
            var renderer = prefab.GetComponentInChildren<MeshRenderer>(true);
            if (!renderer) return;
            var glow = new GameObject("RunicMaterialGlow");
            glow.transform.SetParent(prefab.transform, false);
            glow.transform.localPosition = prefab.transform.InverseTransformPoint(renderer.bounds.center);
            var light = glow.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.range = 0.65f;
            light.intensity = 0.25f;
            light.shadows = LightShadows.None;
            light.renderMode = LightRenderMode.Auto;
        }

        public void Dispose()
        {
            foreach (var resource in resources) if (resource) UnityEngine.Object.Destroy(resource);
            resources.Clear();
            neutralTextures.Clear();
        }
    }
}
