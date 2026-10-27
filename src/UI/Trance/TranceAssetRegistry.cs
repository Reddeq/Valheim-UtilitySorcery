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
        private readonly Effects.SorceryEffectRegistry effects;
        private readonly string folder = Path.Combine(Path.GetDirectoryName(typeof(TranceAssetRegistry).Assembly.Location), "assets", "ui", "trance");
        internal TranceAssetRegistry(ManualLogSource log, Effects.SorceryEffectRegistry effects)
        { this.log = log; this.effects = effects; }
        internal Color Color(AbilityDefinition definition) => effects.Resolve(definition.Id)?.Primary
            ?? definition.ActivationColor ?? new Color(0.7f, 0.7f, 0.8f);
        internal Sprite BaseRune => Load("runes/berkano.png", SorceryAssets.Textures.SorcerersMarkRune);
        internal Sprite Rune(string id) => Load("runes/" + Safe(id) + ".png", effects.Resolve(id)?.RuneResource) ?? BaseRune;
        internal Sprite Modifier(string ability, string id) => Get("modifiers/" + Safe(ability) + "/" + SorceryAssets.ModifierTextureFile(Safe(id))) ?? Get("modifiers/unknown.png");
        internal Sprite Get(string file) => Load(file, "ReddeqsUtilitySorcery.Trance." + file.Replace('/', '.'));
        private static string Safe(string id)
        {
            if (string.IsNullOrEmpty(id)) return "unknown";
            foreach (var c in id) if (!char.IsLetterOrDigit(c) && c != '_' && c != '-' && c != '.') return "unknown";
            return id;
        }
        private Sprite Load(string file, string resource)
        {
            if (sprites.TryGetValue(file, out var cached)) return cached;
            Texture2D texture = null;
            Sprite sprite = null;
            try
            {
                byte[] bytes = null;
                var external = Path.Combine(folder, file.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(external)) bytes = File.ReadAllBytes(external);
                else if (resource != null)
                    using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
                        if (stream != null) using (var buffer = new MemoryStream()) { stream.CopyTo(buffer); bytes = buffer.ToArray(); }
                if (bytes != null)
                {
                    texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = file, wrapMode = TextureWrapMode.Clamp };
                    if (!ImageConversion.LoadImage(texture, bytes, true)) throw new InvalidDataException("Invalid PNG: " + file);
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
        public void Dispose()
        {
            foreach (var sprite in sprites.Values) if (sprite) { UnityEngine.Object.Destroy(sprite.texture); UnityEngine.Object.Destroy(sprite); }
            sprites.Clear();
        }
    }
}
