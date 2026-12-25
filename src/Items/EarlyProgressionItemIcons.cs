using ReddeqsUtilitySorcery.Core;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReddeqsUtilitySorcery.Items
{
    // Inventory artwork is client-local; it does not change item IDs, models or save data.
    internal sealed class EarlyProgressionItemIcons : IDisposable
    {
        private const string ResourcePrefix = "ReddeqsUtilitySorcery.ItemIcons.";
        private readonly ManualLogSource log;
        private readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>(StringComparer.Ordinal);

        internal EarlyProgressionItemIcons(ManualLogSource log) { this.log = log; }

        internal Sprite Resolve(string itemId)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null
                || (ZNet.instance && ZNet.instance.IsDedicated())) return null;
            string file;
            switch (itemId)
            {
                case SorceryPrefabIds.Items.SorceryDust: file = "sorcery_dust.png"; break;
                case SorceryPrefabIds.Items.RunicAntler: file = "runic_antler.png"; break;
                case SorceryPrefabIds.Items.TremblingNeckTail: file = "trembling_neck_tail.png"; break;
                case SorceryPrefabIds.Items.RunicClaw: file = "runic_claw.png"; break;
                case SorceryPrefabIds.Items.TremblingDust: file = "trembling_dust.png"; break;
                case SorceryPrefabIds.Items.WeightlessDust: file = "weightless_dust.png"; break;
                default: return null;
            }
            if (sprites.TryGetValue(itemId, out var cached)) return cached;
            Texture2D texture = null;
            Sprite sprite = null;
            try
            {
                using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourcePrefix + file))
                using (var buffer = new MemoryStream())
                {
                    if (stream == null) throw new InvalidOperationException("Embedded item icon missing: " + file);
                    stream.CopyTo(buffer);
                    texture = new Texture2D(2, 2, TextureFormat.RGBA32, false)
                    {
                        name = itemId + "InventoryTexture", filterMode = FilterMode.Bilinear,
                        wrapMode = TextureWrapMode.Clamp
                    };
                    if (!ImageConversion.LoadImage(texture, buffer.ToArray(), true))
                        throw new InvalidOperationException("Item icon PNG could not be decoded: " + file);
                }
                sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
                    Vector2.one * 0.5f, 100f, 0, SpriteMeshType.FullRect);
                sprite.name = itemId + "InventoryIcon";
            }
            catch (Exception error)
            {
                if (sprite) UnityEngine.Object.Destroy(sprite);
                if (texture) UnityEngine.Object.Destroy(texture);
                sprite = null;
                log.LogWarning("Inventory icon unavailable for " + itemId + "; retaining vanilla icon: " + error);
            }
            // Cache failures as well so missing artwork is not repeatedly decoded or logged.
            sprites.Add(itemId, sprite);
            return sprite;
        }

        public void Dispose()
        {
            foreach (var sprite in sprites.Values)
            {
                if (!sprite) continue;
                var texture = sprite.texture;
                UnityEngine.Object.Destroy(sprite);
                if (texture) UnityEngine.Object.Destroy(texture);
            }
            sprites.Clear();
        }
    }
}
