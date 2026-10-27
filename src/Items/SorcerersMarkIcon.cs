using System;
using System.IO;
using System.Reflection;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReddeqsUtilitySorcery.Items
{
    internal sealed class SorcerersMarkIcon : IDisposable
    {
        private Texture2D texture;
        private Sprite sprite;

        internal Sprite Create(ManualLogSource logger)
        {
            if (sprite) return sprite;
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null
                || (ZNet.instance && ZNet.instance.IsDedicated())) return null;
            Texture2D source = null;
            try
            {
                byte[] png;
                using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(SorceryAssets.Textures.SorcerersMarkRune))
                using (var buffer = new MemoryStream())
                {
                    if (stream == null) throw new InvalidOperationException("Embedded rune PNG is missing.");
                    stream.CopyTo(buffer);
                    png = buffer.ToArray();
                }
                source = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!ImageConversion.LoadImage(source, png, false))
                    throw new InvalidOperationException("Rune PNG could not be decoded for the inventory icon.");
                var pixels = SorcerersMarkIconPixels.Build(source.GetPixels32(), source.width, source.height);
                texture = new Texture2D(SorcerersMarkIconPixels.Size, SorcerersMarkIconPixels.Size, TextureFormat.RGBA32, false)
                {
                    name = "SorcerersMarkT1InventoryGlow",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp
                };
                texture.SetPixels32(pixels);
                texture.Apply(false, true);
                sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height),
                    new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
                sprite.name = "SorcerersMarkT1InventoryIcon";
                return sprite;
            }
            catch (Exception exception)
            {
                Dispose();
                logger.LogWarning("Mark inventory icon unavailable; retaining vanilla placeholder: " + exception);
                return null;
            }
            finally
            {
                if (source) UnityEngine.Object.Destroy(source);
            }
        }

        public void Dispose()
        {
            if (sprite) UnityEngine.Object.Destroy(sprite);
            if (texture) UnityEngine.Object.Destroy(texture);
            sprite = null;
            texture = null;
        }
    }
}
