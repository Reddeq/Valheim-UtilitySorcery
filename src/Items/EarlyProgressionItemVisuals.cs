using System;
using System.Collections.Generic;
using BepInEx.Logging;
using Jotunn.Managers;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Effects;
using ReddeqsUtilitySorcery.Equipment;
using ReddeqsUtilitySorcery.Progression;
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
        private readonly MarkRuneManager runes;
        private readonly List<UnityEngine.Object> resources = new List<UnityEngine.Object>();
        private const string ClawModelPrefab = "WolfClaw";

        internal EarlyProgressionItemVisuals(ManualLogSource log, SorceryEffectRegistry effects, MarkRuneManager runes)
        { this.log = log; this.effects = effects; this.runes = runes; }

        internal void Apply(GameObject prefab, string itemId)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null
                || (ZNet.instance && ZNet.instance.IsDedicated())) return;
            var blink = itemId == SorceryPrefabIds.Items.RunicAntler || itemId == SorceryPrefabIds.Items.BlinkRuneHide
                || itemId == SorceryPrefabIds.Items.RunicVenison;
            var hide = itemId == SorceryPrefabIds.Items.BlinkRuneHide || itemId == SorceryPrefabIds.Items.TelekinesisRuneHide;
            if (!blink && !hide && itemId != SorceryPrefabIds.Items.RunicClaw) return;
            try
            {
                var palette = effects.Resolve(blink ? ModConstants.BlinkId : TelekinesisIds.Ability);
                if (palette == null) throw new InvalidOperationException("Item visual palette is unavailable.");
                if (itemId == SorceryPrefabIds.Items.RunicClaw) ReplaceClawMesh(prefab);
                Color32[] glyph = null;
                if (hide)
                {
                    var rune = runes.Resolve(blink ? ModConstants.BlinkId : TelekinesisIds.Ability);
                    if (!rune) throw new InvalidOperationException("Hide rune texture is unavailable.");
                    var readable = ReadTexture(rune);
                    try { glyph = readable.GetPixels32(); }
                    finally { UnityEngine.Object.Destroy(readable); }
                }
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
                        if (hide) BrandHide(material, glyph, palette.Primary);
                        else
                        {
                            // Keep the native surface texture; gentle emission provides self-illumination.
                            material.SetTexture("_EmissionMap", Texture2D.whiteTexture);
                            material.SetColor("_EmissionColor", palette.Primary * 0.22f);
                            if (material.HasProperty("_Color"))
                                material.SetColor("_Color", material.GetColor("_Color") * Color.Lerp(Color.white, palette.Primary, 0.12f));
                        }
                        materials[i] = material;
                    }
                    renderer.sharedMaterials = materials;
                }
                if (!hide) AddGlow(prefab, palette.Primary);
            }
            catch (Exception error)
            { log.LogWarning("World item visual could not be fully applied to " + itemId + "; gameplay is unaffected: " + error); }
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

        private void BrandHide(Material material, Color32[] glyph, Color color)
        {
            if (!material.mainTexture) throw new InvalidOperationException("Native hide texture is missing.");
            var readable = ReadTexture(material.mainTexture);
            Color32[] fur;
            try { fur = readable.GetPixels32(); }
            finally { UnityEngine.Object.Destroy(readable); }
            var branded = HideRuneBrand.Build(fur, glyph, color, out var emission);
            material.mainTexture = MakeTexture(branded, material.name + "Fur");
            material.SetTexture("_EmissionMap", MakeTexture(emission, material.name + "RuneEmission"));
            material.SetColor("_EmissionColor", color * 0.9f);
        }

        private Texture2D MakeTexture(Color32[] pixels, string name)
        {
            var texture = new Texture2D(HideRuneBrand.Size, HideRuneBrand.Size, TextureFormat.RGBA32, true)
            { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            resources.Add(texture);
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }

        private static Texture2D ReadTexture(Texture source)
        {
            // Vanilla textures (and bear-hide meshes) need not be CPU-readable.
            // One readback at content registration avoids changing their import settings.
            var previous = RenderTexture.active;
            var temporary = RenderTexture.GetTemporary(HideRuneBrand.Size, HideRuneBrand.Size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Texture2D readable = null;
            try
            {
                Graphics.Blit(source, temporary);
                RenderTexture.active = temporary;
                readable = new Texture2D(HideRuneBrand.Size, HideRuneBrand.Size, TextureFormat.RGBA32, false);
                readable.ReadPixels(new Rect(0, 0, HideRuneBrand.Size, HideRuneBrand.Size), 0, 0);
                readable.Apply(false, false);
                return readable;
            }
            catch
            {
                if (readable) UnityEngine.Object.Destroy(readable);
                throw;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(temporary);
            }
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
        }
    }
}
