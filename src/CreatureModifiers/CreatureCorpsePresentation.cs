using System;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using ReddeqsUtilitySorcery.Audio;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Effects;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ReddeqsUtilitySorcery.CreatureModifiers
{
    // Keep vanilla corpse lifetime, loot generation, death effects and destruction.
    // The owner copies the modifier mask onto the actual native ragdoll, then replaces
    // just the standard removal puff at DestroyNow with a bounded cosmetic receipt.
    internal sealed class CreatureCorpsePresentation : MonoBehaviour
    {
        private const string CorpseFlags = "reddeq.utilitysorcery.zdo.creature_modifiers.corpse_flags.v1";
        internal const string Rpc = "reddeq.utilitysorcery.creature_modifiers.corpse_effect.v1";
        internal const float WhisperSeconds = 1.8f;
        private const string Whisper = "creature_corpse_whisper";
        private const int MaxActive = 20;
        internal static CreatureCorpsePresentation Current { get; private set; }
        [ThreadStatic] private static int deathFlags;
        private Harmony harmony;
        private FieldInfo removeEffect;
        private MethodInfo bodyPosition;
        private ManualLogSource log;
        private SorceryEffectRegistry palette;
        private SorceryParticles particles;
        private SorceryAudioRegistry audio;
        private TuningValue<float> volume;
        private ConfigEntry<bool> reduce;
        private Transform effects;
        private ZNetScene scene;
        private bool disposed;
        private float nextWarning;

        internal void Initialize(ConfigFile config, ManualLogSource logger, SorceryEffectRegistry registry)
        {
            log = logger; palette = registry;
            volume = ConfigBindings.ScaledVolume(config, .55f);
            reduce = ConfigBindings.ReduceScreenEffects(config);
            try
            {
                // Verified in the game's assembly: OnDeath invokes Ragdoll.Setup after
                // native death EffectList.Create. Setup happens before Character is destroyed.
                // DestroyNow checks native owner, creates m_removeEffect, then calls SpawnLoot
                // and ZNetScene.Destroy. Never patch or replace those gameplay operations.
                var death = AccessTools.Method(typeof(Character), "OnDeath", Type.EmptyTypes);
                var setup = AccessTools.Method(typeof(Ragdoll), "Setup",
                    new[] { typeof(Vector3), typeof(float), typeof(float), typeof(float), typeof(CharacterDrop), typeof(int), typeof(bool) });
                var awake = AccessTools.Method(typeof(Ragdoll), "Awake", Type.EmptyTypes);
                var destroy = AccessTools.Method(typeof(Ragdoll), "DestroyNow", Type.EmptyTypes);
                bodyPosition = AccessTools.Method(typeof(Ragdoll), "GetAverageBodyPosition", Type.EmptyTypes);
                removeEffect = AccessTools.Field(typeof(Ragdoll), "m_removeEffect");
                if (death?.ReturnType != typeof(void) || setup?.ReturnType != typeof(void)
                    || awake?.ReturnType != typeof(void) || destroy?.ReturnType != typeof(void)
                    || bodyPosition?.ReturnType != typeof(Vector3) || removeEffect?.FieldType != typeof(EffectList))
                    throw new InvalidOperationException("Native ragdoll death/removal layout has changed.");

                harmony = new Harmony(ModConstants.PluginGuid + ".creaturecorpse");
                HarmonyMethod Hook(string name) => new HarmonyMethod(AccessTools.Method(typeof(CreatureCorpsePresentation), name));
                harmony.Patch(death, prefix: Hook(nameof(BeforeDeath)), finalizer: Hook(nameof(AfterDeath)));
                harmony.Patch(setup, postfix: Hook(nameof(AfterSetup)));
                harmony.Patch(awake, postfix: Hook(nameof(AfterAwake)));
                harmony.Patch(destroy, prefix: Hook(nameof(BeforeDestroy)), finalizer: Hook(nameof(AfterDestroy)));
                Current = this;
            }
            catch (Exception error)
            {
                try { harmony?.UnpatchSelf(); } catch (Exception cleanup) { Warn(cleanup); }
                harmony = null;
                logger.LogWarning("Modified corpse presentation unavailable; native death, removal and loot remain active: " + error);
            }
        }

        private static void BeforeDeath(Character __instance, out int __state)
        {
            __state = deathFlags; deathFlags = 0;
            var service = Current;
            if (!service || !__instance || __instance is Player) return;
            try
            {
                var view = __instance.GetComponent<ZNetView>();
                if (view && view.IsValid() && view.IsOwner())
                    deathFlags = (int)CreatureModifierRules.Known & CreatureModifierSystem.Flags(__instance);
            }
            catch (Exception error) { service.Warn(error); }
        }

        private static Exception AfterDeath(int __state, Exception __exception)
        {
            deathFlags = __state; // Even if native/another mod throws or nests a death.
            return __exception;
        }

        private static void AfterSetup(Ragdoll __instance)
        {
            var service = Current;
            if (!service || deathFlags == 0 || !__instance) return;
            try
            {
                var view = __instance.GetComponent<ZNetView>();
                if (!view || !view.IsValid() || !view.IsOwner()) return;
                view.GetZDO().Set(CorpseFlags, deathFlags);
                CreatureCorpseReceipt.Attach(__instance);
            }
            catch (Exception error) { service.Warn(error); }
        }

        // Register on each native corpse (not the living creature). The replicated
        // mask may arrive after Awake, so test it at receipt, not at registration.
        private static void AfterAwake(Ragdoll __instance)
        {
            var service = Current;
            if (!service || !__instance) return;
            try { CreatureCorpseReceipt.Attach(__instance); }
            catch (Exception error) { service.Warn(error); }
        }

        internal static int ReadFlags(ZNetView view)
            => view && view.IsValid() ? view.GetZDO().GetInt(CorpseFlags, 0) : 0;

        private sealed class RemovalState
        {
            internal EffectList Original, Filtered;
        }

        // Restrict suppression to native corpse dust/sound prefab families, not
        // arbitrary modded death effects, drop-side effects or other visual cues.
        internal static bool IsVanillaPuff(string prefab)
            => !string.IsNullOrEmpty(prefab)
                && (prefab.StartsWith("vfx_corpse_destruction", StringComparison.OrdinalIgnoreCase)
                    || prefab.StartsWith("sfx_corpse_destruction", StringComparison.OrdinalIgnoreCase)
                    || prefab.StartsWith("fx_corpse_destruction", StringComparison.OrdinalIgnoreCase));

        private static void BeforeDestroy(Ragdoll __instance, out RemovalState __state)
        {
            __state = null;
            var service = Current;
            if (!service || !__instance) return;
            try
            {
                var view = __instance.GetComponent<ZNetView>();
                if (!view || !view.IsValid() || !view.IsOwner() || !CreatureModifierRules.IsModified(ReadFlags(view))) return;
                var point = (Vector3)service.bodyPosition.Invoke(__instance, null);
                var zdo = view.GetZDO();
                if (!AcceptReceipt(zdo.GetOwner(), zdo.GetOwner(), ReadFlags(view), point, zdo.GetPosition())) return;

                // Native Everybody includes the owner's local delivery. Do not play
                // independently here or the owner's effect will be doubled.
                var receipt = CreatureCorpseReceipt.Attach(__instance);
                if (!receipt || !receipt.Broadcast(point)) return;

                var original = (EffectList)service.removeEffect.GetValue(__instance);
                if (original?.m_effectPrefabs == null) return;
                var remaining = original.m_effectPrefabs.Where(effect => !effect.m_prefab || !IsVanillaPuff(effect.m_prefab.name)).ToArray();
                if (remaining.Length == original.m_effectPrefabs.Length) return;
                var state = new RemovalState { Original = original, Filtered = new EffectList { m_effectPrefabs = remaining } };
                service.removeEffect.SetValue(__instance, state.Filtered);
                __state = state;
            }
            catch (Exception error) { service.Warn(error); } // Native loot/destruction must continue.
        }

        private static Exception AfterDestroy(Ragdoll __instance, RemovalState __state, Exception __exception)
        {
            var service = Current;
            if (service && __instance && __state != null)
            {
                try
                {
                    if (ReferenceEquals(service.removeEffect.GetValue(__instance), __state.Filtered))
                        service.removeEffect.SetValue(__instance, __state.Original);
                }
                catch (Exception error) { service.Warn(error); }
            }
            return __exception;
        }

        internal static bool AcceptReceipt(long sender, long owner, int flags, Vector3 position, Vector3 origin)
            => sender == owner && CreatureModifierRules.IsModified(flags)
                && CreatureModifierRules.Finite(position) && CreatureModifierRules.Finite(origin)
                && (position - origin).sqrMagnitude <= 64f * 64f;

        // Local graphical clients prepare an excerpt of the existing user-owned
        // whisper only once, without reencoding or changing the trance WAV.
        internal static float[] WhisperExcerpt(Pcm16AudioData pcm)
        {
            int total = pcm.Samples.Length / pcm.Channels;
            int frames = Math.Min(total, Math.Max(1, (int)Math.Round(pcm.SampleRate * WhisperSeconds)));
            // 18.6–20.4 s is an active, audible portion of the supplied 62 s loop.
            int start = Math.Min(total - frames, (int)Math.Round(pcm.SampleRate * 18.6));
            var copy = new float[frames * pcm.Channels];
            Array.Copy(pcm.Samples, start * pcm.Channels, copy, 0, copy.Length);
            int rise = Math.Max(1, (int)Math.Round(pcm.SampleRate * .07)), fall = Math.Max(1, (int)Math.Round(pcm.SampleRate * .35));
            for (int i = 0; i < frames; i++)
            {
                float gain = Math.Min(1f, Math.Min(i / (float)rise, (frames - 1 - i) / (float)fall));
                for (int c = 0; c < pcm.Channels; c++) copy[i * pcm.Channels + c] *= gain;
            }
            return TranceAudioLoop.Normalize(copy);
        }

        private void Update()
        {
            if (ReferenceEquals(scene, ZNetScene.instance)) return;
            scene = ZNetScene.instance;
            if (effects) { effects.gameObject.SetActive(false); Object.Destroy(effects.gameObject); }
            effects = null;
        }

        internal void Play(Ragdoll ragdoll, Vector3 point, int flags)
        {
            if (disposed || ShiftVfxSystem.Headless || !Player.m_localPlayer
                || (Player.m_localPlayer.transform.position - point).sqrMagnitude > 55f * 55f) return;
            try
            {
                if (!effects)
                {
                    scene = ZNetScene.instance;
                    effects = new GameObject("UtilitySorceryCorpseEffects").transform;
                    effects.SetParent(transform, false);
                }
                if (effects.childCount >= MaxActive) return;
                particles ??= new SorceryParticles(log);
                if (audio == null)
                {
                    audio = new SorceryAudioRegistry(log);
                    audio.Register(Whisper, SorceryAssets.Audio.TranceAmbient, WhisperExcerpt);
                }
                var definition = palette.Resolve(CreatureModifierRules.PrimaryAbility(flags));
                if (definition == null) return;
                float scale = .65f;
                if (ragdoll)
                    foreach (var renderer in ragdoll.GetComponentsInChildren<Renderer>(false))
                    {
                        if (!renderer || !renderer.enabled || !(renderer is SkinnedMeshRenderer || renderer is MeshRenderer)) continue;
                        var extents = renderer.bounds.extents;
                        if (CreatureModifierRules.Finite(extents))
                            scale = Mathf.Max(scale, Mathf.Max(extents.x, extents.z));
                    }
                scale = Mathf.Clamp(scale, .6f, 3f);
                var obj = new GameObject("SorceryCorpseUnravel");
                obj.transform.SetParent(effects, false); obj.transform.position = point;
                try
                {
                    obj.AddComponent<CreatureCorpseUnravel>().Begin(particles, definition, scale, reduce.Value);
                    var clip = audio.Resolve(Whisper);
                    if (clip && volume.Value > 0)
                    {
                        var source = obj.AddComponent<AudioSource>();
                        source.playOnAwake = false; source.loop = false;
                        source.clip = clip;
                        // This detached world source must still honor native SFX
                        // volume, including temporary world attenuation in trance.
                        var audioMan = AudioMan.instance;
                        float userGain = audioMan && audioMan.m_masterMixer
                            && audioMan.m_masterMixer.GetFloat("SfxVol", out var db) ? AnomalyDryAudio.DbGain(db) : 1f;
                        source.volume = volume.Value * userGain;
                        source.spatialBlend = 1f; source.dopplerLevel = 0f;
                        source.minDistance = 2f; source.maxDistance = 24f; source.rolloffMode = AudioRolloffMode.Linear;
                        source.Play();
                    }
                    Object.Destroy(obj, 2.2f);
                }
                catch { Object.Destroy(obj); throw; }
            }
            catch (Exception error) { Warn(error); }
        }

        internal void Warn(Exception error)
        {
            if (Time.realtimeSinceStartup < nextWarning) return;
            nextWarning = Time.realtimeSinceStartup + 30f;
            log?.LogWarning("Creature corpse effect unavailable; vanilla death and loot remain active: " + error);
        }

        internal void Shutdown()
        {
            if (disposed) return;
            disposed = true;
            if (Current == this) Current = null;
            deathFlags = 0;
            try { harmony?.UnpatchSelf(); } catch (Exception error) { Warn(error); }
            harmony = null;
            if (effects) { effects.gameObject.SetActive(false); Object.Destroy(effects.gameObject); }
            effects = null; particles?.Dispose(); audio?.Dispose(); particles = null; audio = null;
        }
        private void OnDestroy() => Shutdown();
    }

    [DisallowMultipleComponent]
    internal sealed class CreatureCorpseReceipt : MonoBehaviour
    {
        private ZNetView view;
        private Ragdoll corpse;
        private bool registered, sent, received;

        internal static CreatureCorpseReceipt Attach(Ragdoll ragdoll)
        {
            if (!ragdoll) return null;
            var view = ragdoll.GetComponent<ZNetView>();
            if (!view || !view.IsValid()) return null;
            var receipt = ragdoll.GetComponent<CreatureCorpseReceipt>();
            if (!receipt) receipt = ragdoll.gameObject.AddComponent<CreatureCorpseReceipt>();
            if (!receipt.registered)
            {
                receipt.view = view; receipt.corpse = ragdoll;
                view.Register<Vector3>(CreatureCorpsePresentation.Rpc, receipt.Receive);
                receipt.registered = true;
            }
            return receipt;
        }

        internal bool Broadcast(Vector3 point)
        {
            if (sent || !registered || !view || !view.IsValid() || !view.IsOwner()) return false;
            view.InvokeRPC(ZNetView.Everybody, CreatureCorpsePresentation.Rpc, point);
            sent = true;
            return true;
        }

        private void Receive(long sender, Vector3 point)
        {
            var service = CreatureCorpsePresentation.Current;
            if (received || !service || !registered || !view || !view.IsValid()) return;
            var zdo = view.GetZDO();
            int flags = CreatureCorpsePresentation.ReadFlags(view);
            if (!CreatureCorpsePresentation.AcceptReceipt(sender, zdo.GetOwner(), flags, point, zdo.GetPosition())) return;
            received = true;
            service.Play(corpse, point, flags);
        }

        private void OnDestroy()
        {
            if (registered && view) view.Unregister(CreatureCorpsePresentation.Rpc);
            registered = false;
        }
    }

    // One brief, upward, contracting double helix of magical threads. The tiny
    // gold motes suggest the creature's lingering knowledge; no smoke/flash or
    // extra shader bundle, and no renderers or physics on the original creature.
    internal sealed class CreatureCorpseUnravel : MonoBehaviour
    {
        private const int Points = 18;
        private const float Duration = 1.2f;
        private readonly LineRenderer[] strands = new LineRenderer[2];
        private readonly Vector3[] curve = new Vector3[Points];
        private Color primary, highlight;
        private float start, radius;

        internal void Begin(SorceryParticles particles, AbilityEffectDefinition palette, float scale, bool reduced)
        {
            start = Time.time; radius = scale;
            primary = palette.Primary; highlight = Color.Lerp(palette.Flash, Color.white, .4f);
            var material = particles.TetherMaterial();
            if (material)
            {
                for (var strand = 0; strand < strands.Length; strand++)
                {
                    var obj = new GameObject("UnravelThread"); obj.transform.SetParent(transform, false);
                    var line = obj.AddComponent<LineRenderer>(); strands[strand] = line;
                    line.sharedMaterial = material; line.useWorldSpace = false; line.positionCount = Points;
                    line.alignment = LineAlignment.View; line.textureMode = LineTextureMode.Stretch;
                    line.shadowCastingMode = ShadowCastingMode.Off; line.receiveShadows = false;
                    line.lightProbeUsage = LightProbeUsage.Off; line.reflectionProbeUsage = ReflectionProbeUsage.Off;
                    line.widthCurve = new AnimationCurve(new Keyframe(0, .04f), new Keyframe(.25f, 1), new Keyframe(1, .05f));
                }
                Draw(0);
            }
            var system = particles.Create(transform, "UnravelKnowledgeMotes");
            int count = reduced ? 12 : 32;
            for (var i = 0; i < count; i++)
            {
                var angle = 2f * Mathf.PI * i / count;
                float distance = radius * particles.RandomFloat(.15f,.95f);
                var offset = new Vector3(Mathf.Cos(angle), .03f, Mathf.Sin(angle)) * distance;
                var tangent = new Vector3(-Mathf.Sin(angle), 0, Mathf.Cos(angle));
                var velocity = -offset * .45f + tangent * .45f + Vector3.up * particles.RandomFloat(.7f,1.3f);
                var color = i % 4 == 0 ? new Color(1f,.79f,.44f,.9f) : Color.Lerp(primary, highlight, particles.RandomFloat());
                SorceryParticles.Emit(system, transform.position + offset, velocity, color,
                    particles.RandomFloat(.5f,1.15f), particles.RandomFloat(.035f,.09f));
            }
        }

        private void Update()
        {
            float t = Mathf.Clamp01((Time.time - start) / Duration);
            Draw(t);
            if (t >= 1f) enabled = false; // audio remains on detached root until its tail finishes.
        }

        private void Draw(float t)
        {
            float opacity = Mathf.Lerp(.65f, 0f, Mathf.SmoothStep(0f,1f,t));
            float width = Mathf.Lerp(.075f,.018f,t) * Mathf.Sqrt(radius);
            for (var strand = 0; strand < strands.Length; strand++)
            {
                var line = strands[strand]; if (!line) continue;
                if (t >= 1f) { line.enabled = false; continue; }
                for (var i = 0; i < curve.Length; i++)
                {
                    float f = i / (float)(curve.Length - 1);
                    float angle = f * 5f + t * 5.5f + strand * Mathf.PI;
                    float r = radius * (1f - .9f*t) * Mathf.Lerp(1f,.22f,f);
                    float y = .04f + t * (radius*.5f+.45f) + f * (radius*.5f+.25f);
                    curve[i] = new Vector3(Mathf.Cos(angle)*r,y,Mathf.Sin(angle)*r);
                }
                var color = strand == 0 ? primary : highlight; color.a = opacity;
                line.startColor = color; color.a *= .3f; line.endColor = color;
                line.widthMultiplier = width;
                line.SetPositions(curve);
            }
        }
    }
}
