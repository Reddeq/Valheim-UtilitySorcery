using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Equipment
{
    // Client-local textures only; selection remains in SorceryPersistence.
    internal sealed class MarkRuneManager : IDisposable
    {
        private readonly ManualLogSource logger;
        private readonly Dictionary<string, string> resources = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>(StringComparer.Ordinal);

        internal MarkRuneManager(ManualLogSource logger)
        {
            this.logger = logger;
            
        }

        internal void Register(string abilityId, string resource)
        {
            if (string.IsNullOrWhiteSpace(abilityId) || string.IsNullOrWhiteSpace(resource))
                throw new ArgumentException("Rune registration requires a stable ability ID and embedded resource.");
            if (resources.ContainsKey(abilityId))
            {
                logger.LogError("Duplicate rune ability ID: " + abilityId);
                throw new InvalidOperationException("Duplicate rune ability ID: " + abilityId);
            }
            resources.Add(abilityId, resource);
        }

        internal Texture2D Resolve(string abilityId)
        {
            if (abilityId != null && resources.TryGetValue(abilityId, out var resource))
            {
                var texture = Load(resource);
                return texture;
            }
            return Load(SorceryAssets.Textures.SorcerersMarkRune);
        }

        // The exact icon displayed beside the permanent Arcane Knowledge balance.
        internal Texture2D ResolveKnowledge() => Load("ReddeqsUtilitySorcery.Trance.effects.glow.png");

        internal Texture2D ResolveModifier(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            var group = id == ModifierIds.AirShift || id == ModifierIds.OffensiveShift || id == ModifierIds.ActiveDefensiveShift
                || id == ModifierIds.PassiveDefensiveShift ? "shift" : "telekinesis";
            return Load("ReddeqsUtilitySorcery.Trance.modifiers." + group + "." + SorceryAssets.ModifierTextureFile(id), outlined: true);
        }

        private Texture2D Load(string resource, bool outlined = false)
        {
            // Keep the world-space high-contrast version separate from original assets.
            // Cache failures too, so a missing optional PNG never logs/reloads every refresh.
            var key = outlined ? resource + "#mark-context" : resource;
            if (textures.TryGetValue(key, out var cached)) return cached;
            Texture2D texture = null;
            try
            {
                using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
                {
                    if (stream == null) throw new InvalidOperationException("Embedded PNG is missing.");
                    using (var buffer = new MemoryStream())
                    {
                        stream.CopyTo(buffer);
                        texture = new Texture2D(2, 2, TextureFormat.RGBA32, false)
                        {
                            name = resource, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
                        };
                        // Only the active Telekinesis rune needs a readable alpha mask
                        // for the three source threads. Other textures retain their old policy.
                        var readable = outlined || resource == SorceryAssets.Textures.TelekinesisRune;
                        if (!ImageConversion.LoadImage(texture, buffer.ToArray(), !readable))
                            throw new InvalidOperationException("Embedded PNG could not be decoded.");
                        if (outlined)
                        {
                            var width = texture.width;
                            var height = texture.height;
                            texture.SetPixels32(MarkContextOutline.Build(texture.GetPixels32(), width, height,
                                Math.Max(1, (int)Math.Round(Math.Min(width, height) * .025))));
                            texture.Apply(false, true);
                        }
                    }
                }
            }
            catch (Exception exception)
            {
                if (texture) UnityEngine.Object.Destroy(texture);
                texture = null;
                logger.LogWarning("Mark rune unavailable: " + resource + "; no substitute rune displayed. " + exception);
            }
            textures.Add(key, texture);
            return texture;
        }

        public void Dispose()
        {
            foreach (var texture in textures.Values)
                if (texture) UnityEngine.Object.Destroy(texture);
            textures.Clear();
        }
    }
}
