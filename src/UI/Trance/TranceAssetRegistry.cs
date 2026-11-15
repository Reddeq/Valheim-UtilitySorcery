using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.UI
{
    internal sealed class TranceAssetRegistry : IDisposable
    {
        private readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>(StringComparer.Ordinal);
        private readonly ManualLogSource log;
        private readonly bool bakeRuneColors;
        private readonly Effects.SorceryEffectRegistry effects;
        private readonly string folder = Path.Combine(Path.GetDirectoryName(typeof(TranceAssetRegistry).Assembly.Location), "assets", "ui", "trance");
        internal TranceAssetRegistry(ManualLogSource log, Effects.SorceryEffectRegistry effects, bool bakeRuneColors = false)
        { this.log = log; this.effects = effects; this.bakeRuneColors = bakeRuneColors; }
        internal Color Color(AbilityDefinition definition) => effects.Resolve(definition.Id)?.Primary
            ?? definition.ActivationColor ?? new Color(0.7f, 0.7f, 0.8f);
        internal Sprite BaseRune => Load("runes/berkano.png", SorceryAssets.Textures.SorcerersMarkRune);
        internal Sprite Rune(string id) => Load("runes/" + Safe(id) + ".png", effects.Resolve(id)?.RuneResource, bakeRuneColors ? effects.Resolve(id)?.Primary : null) ?? BaseRune;
        internal Sprite Modifier(string ability, string id)
        {
            var sprite = Get("modifiers/" + Safe(ability) + "/" + SorceryAssets.ModifierTextureFile(Safe(id)));
            if (!sprite && (id == ModifierIds.Impulse || id == ModifierIds.Recall||id==ModifierIds.QuickThrow||id==ModifierIds.Suspension) && missingModifiers.Add(id))
                log.LogError(id + " icon unavailable in both external assets and embedded resources.");
            return sprite ? sprite : Get("modifiers/unknown.png");
        }
        private readonly HashSet<string> missingModifiers = new HashSet<string>(StringComparer.Ordinal);
        internal Sprite Get(string file) => Load(file, "ReddeqsUtilitySorcery.Trance." + file.Replace('/', '.'));
        internal static Color32 FragmentPixel(Color32 pixel)
        {
            // The native Crystal icon has a faint blue backdrop; retain its RGB and solid crystal.
            const int backgroundAlpha = 32;
            pixel.a = pixel.a <= backgroundAlpha ? (byte)0 : (byte)((pixel.a - backgroundAlpha) * 255 / (255 - backgroundAlpha));
            return pixel;
        }
        internal Sprite FragmentIcon(Sprite source)
        {
            if (!source) return null;
            const string key = "fragment-icon";
            if (sprites.TryGetValue(key, out var cached)) return cached;
            var previous = RenderTexture.active;
            RenderTexture temporary = null;
            Texture2D texture = null;
            Sprite sprite;
            try
            {
                var rect = source.textureRect;
                var width = Mathf.RoundToInt(rect.width); var height = Mathf.RoundToInt(rect.height);
                temporary = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);
                // Native atlas textures need not be CPU-readable. Copy only this sprite's rectangle.
                Graphics.Blit(source.texture, temporary,
                    new Vector2(rect.width / source.texture.width, rect.height / source.texture.height),
                    new Vector2(rect.x / source.texture.width, rect.y / source.texture.height));
                RenderTexture.active = temporary;
                texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
                    { name = "TranceFragmentIcon", filterMode = source.texture.filterMode, wrapMode = TextureWrapMode.Clamp };
                texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                var pixels = texture.GetPixels32();
                for (var i = 0; i < pixels.Length; i++) pixels[i] = FragmentPixel(pixels[i]);
                texture.SetPixels32(pixels); texture.Apply(false, true);
                sprite = Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), source.pixelsPerUnit);
            }
            catch (Exception exception)
            {
                if (texture) UnityEngine.Object.Destroy(texture);
                log.LogWarning("Trance fragment icon background could not be removed: " + exception.Message);
                return source;
            }
            finally
            {
                RenderTexture.active = previous;
                if (temporary) RenderTexture.ReleaseTemporary(temporary);
            }
            sprites.Add(key, sprite);
            return sprite;
        }
        private static string Safe(string id)
        {
            if (string.IsNullOrEmpty(id)) return "unknown";
            foreach (var c in id) if (!char.IsLetterOrDigit(c) && c != '_' && c != '-' && c != '.') return "unknown";
            return id;
        }
        private Sprite Load(string file, string resource, Color? tint = null)
        {
            if (sprites.TryGetValue(file, out var cached)) return cached;
            Texture2D texture = null;
            Sprite sprite = null;
            try
            {
                var bytes = ReadAssetBytes(folder, file, resource);
                if (bytes != null)
                {
                    texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = file, wrapMode = TextureWrapMode.Clamp };
                    if (!ImageConversion.LoadImage(texture, bytes, !tint.HasValue)) throw new InvalidDataException("Invalid PNG: " + file);
                    // Native skill icons have no per-ability Image.color. Bake the
                    // same tint once; trance keeps its original runtime UI tint.
                    if (tint.HasValue)
                    {
                        var pixels = texture.GetPixels();
                        for (var i = 0; i < pixels.Length; i++) pixels[i] *= tint.Value;
                        texture.SetPixels(pixels);
                        texture.Apply(false, true);
                    }
                    sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100);
                }
            }
            catch (Exception exception)
            {
                if (texture) UnityEngine.Object.Destroy(texture);
                log.LogWarning("Trance asset unavailable: " + file + ": " + exception.Message);
            }
            sprites.Add(file, sprite);
            return sprite;
        }
        // Kept separate from Unity texture creation so external/embedded packaging can
        // be verified against the actual loader in a normal .NET test process.
        internal static byte[] ReadAssetBytes(string folder, string file, string resource)
        {
            var external = Path.Combine(folder, file.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(external)) return File.ReadAllBytes(external);
            if (resource != null)
                using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
                    if (stream != null)
                        using (var buffer = new MemoryStream()) { stream.CopyTo(buffer); return buffer.ToArray(); }
            return null;
        }
        public void Dispose()
        {
            foreach (var sprite in sprites.Values) if (sprite) { UnityEngine.Object.Destroy(sprite.texture); UnityEngine.Object.Destroy(sprite); }
            sprites.Clear();
        }
    }
}
