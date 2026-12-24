using System.Collections.Generic;
using ReddeqsUtilitySorcery.Progression;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReddeqsUtilitySorcery.Effects
{
    internal sealed class SpectralShiftVfx : MonoBehaviour
    {
        private const float DepartureDuration = .32f, ArrivalHold = .2f, ArrivalDuration = .5f;
        private static readonly HashSet<SpectralShiftVfx> Active = new HashSet<SpectralShiftVfx>();
        private readonly List<Mesh> baked = new List<Mesh>();
        private readonly List<(Renderer source, Renderer shell)> live = new List<(Renderer, Renderer)>();
        private Player owner;
        private Material departure, arrival;
        private float started;
        private bool stationary;

        private const float WetCacheSeconds = 2f;
        private readonly List<Renderer> wetSources = new List<Renderer>();
        private bool wetWave, wetRunning;
        private float wetExpires;
        private int sentMist;
        private static float WaveHeight(float phase) => Mathf.Lerp(-.25f, 2.35f, phase);

        private static readonly float[] MistPhases = { .20f, .45f, .72f };
        internal static int MistBurstsDue(float phase)
        {
            int due = 0;
            while (due < MistPhases.Length && phase >= MistPhases[due]) ++due;
            return due;
        }

        internal static bool PlayWetWave(Player player)
        {
            if (!player) return false;
            SpectralShiftVfx cached = null;
            foreach (var old in Active)
                if (old.wetWave && old.owner == player)
                { cached = old; break; }
            // Coalesce attempts during the wave; do not even collect renderers.
            if (cached && cached.wetRunning) return true;
            var gear = player.GetComponentInChildren<VisEquipment>(true);
            var body = gear ? gear.m_bodyModel : null;
            if (!PlayerVisualCollector.Visible(body) || !body.sharedMesh) return false;
            var shader = SurfaceGlowSystem.Current?.RimShader;
            if (!shader) return false;
            if (cached)
            {
                if (cached.arrival && cached.arrival.shader == shader)
                {
                    try
                    {
                        if (cached.RestartWetWave(gear, body)) return true;
                        cached.Stop();
                        return false;
                    }
                    catch { cached.Stop(); throw; }
                }
                cached.Stop();
            }

            var root = new GameObject("Water Ward ripple");
            SpectralShiftVfx fx = null;
            bool keep = false;
            try
            {
                fx = root.AddComponent<SpectralShiftVfx>();
                fx.owner = player;
                fx.wetWave = true;
                fx.arrival = CreateTint(shader, new Color(.40f, .80f, 1f));
                if (!fx.arrival.HasProperty("_WaveWidth") || !fx.arrival.HasProperty("_WaveY")) return false;
                fx.arrival.SetFloat("_WaveWidth", .24f);
                if (!fx.RestartWetWave(gear, body)) return false;
                Active.Add(fx);
                keep = true;
                return true;
            }
            finally { if (!keep) { if (fx) fx.Stop(); else Release(root); } }
        }

        private bool RestartWetWave(VisEquipment gear, SkinnedMeshRenderer body)
        {
            // Refresh the actual worn gear at wave boundaries, but reuse the same
            // material and every unchanged shell. An unequipped/destroyed or swapped
            // mesh is removed immediately rather than kept in the cache.
            PlayerVisualCollector.Collect(owner, gear, body, wetSources);
            for (int i = live.Count - 1; i >= 0; --i)
            {
                var part = live[i];
                if (part.source && part.shell && wetSources.Contains(part.source)
                    && MatchesWetContour(part.source, part.shell)) continue;
                ReleaseArrival(part.shell);
                live.RemoveAt(i);
            }
            foreach (var source in wetSources)
            {
                var mesh = PlayerVisualCollector.SourceMesh(source);
                if (!mesh || mesh.subMeshCount == 0) continue;
                bool found = false;
                foreach (var part in live)
                    if (part.source == source) { found = true; break; }
                if (!found) AttachArrival(source, mesh.subMeshCount);
            }
            wetSources.Clear();
            if (live.Count == 0) return false;
            wetRunning = true;
            sentMist = 0;
            started = Time.unscaledTime;
            arrival.SetFloat("_Opacity", .22f);
            SetOpacity(0f);
            UpdateArrivalVisibility();
            return true;
        }

        private static bool MatchesWetContour(Renderer source, Renderer shell)
        {
            if (!source || !shell || source.gameObject.layer != shell.gameObject.layer) return false;
            var mesh = PlayerVisualCollector.SourceMesh(source);
            if (!mesh || mesh != PlayerVisualCollector.SourceMesh(shell)) return false;
            if (source is SkinnedMeshRenderer skin && shell is SkinnedMeshRenderer follower)
                return skin.rootBone == follower.rootBone;
            return source is MeshRenderer && shell is MeshRenderer;
        }

        private void FinishWetWave(float now)
        {
            wetRunning = false;
            wetExpires = now + WetCacheSeconds;
            arrival.SetFloat("_Opacity", 0f);
            foreach (var part in live) if (part.shell) part.shell.enabled = false;
        }

        private void TickWetWave()
        {
            if (!owner || WaterWard.Current?.CanRender(owner) != true)
            {
                SorceryEffectSystem.Current?.ClearWardSpray();
                Stop();
                return;
            }
            float now = Time.unscaledTime;
            if (!wetRunning)
            {
                if (now >= wetExpires) Stop();
                return;
            }
            float elapsed = now - started;
            if (elapsed >= ArrivalDuration) { FinishWetWave(now); return; }
            SetOpacity(elapsed);
            UpdateArrivalVisibility();
        }

        internal static void Play(Player player, Vector3 origin, Vector3 destination)
        {
            if (!player) return;
            var gear = player.GetComponentInChildren<VisEquipment>(true);
            var body = gear ? gear.m_bodyModel : null;
            if (!body || !body.enabled || body.forceRenderingOff || !body.gameObject.activeInHierarchy || !body.sharedMesh) return;
            var shader = SurfaceGlowSystem.Current?.RimShader;
            if (!shader) return;
            foreach (var previous in Active)
                if (!previous.wetWave && previous.owner == player) previous.ClearArrival(); // Don't stack contours on consecutive casts.

            var root = new GameObject("Shift spectral snapshot");
            SpectralShiftVfx fx = null;
            bool keep = false;
            try
            {
                fx = root.AddComponent<SpectralShiftVfx>();
                fx.owner = player;
                fx.stationary = (destination - origin).sqrMagnitude <= 0.0001f;
                Active.Add(fx);
                fx.departure = CreateTint(shader, new Color(.76f,.80f,.96f));
                fx.arrival = CreateTint(shader, new Color(.77f,.61f,.98f));
                fx.SetOpacity(0f);
                var vertices = new List<Vector3>(); var normals = new List<Vector3>(); var tangents = new List<Vector4>();
                var actor = player.transform;
                bool Capture(Renderer source)
                {
                    Mesh mesh;
                    Transform basis;
                    if (source is SkinnedMeshRenderer skin && skin.sharedMesh)
                    {
                        mesh = new Mesh(); fx.baked.Add(mesh);
                        if (!ShiftPoseBaker.Bake(skin, mesh, actor, source == body, vertices, normals, tangents))
                        {
                            fx.baked.Remove(mesh); Release(mesh);
                            if (source == body) return false;
                            fx.AttachArrival(source, skin.sharedMesh.subMeshCount);
                            return true;
                        }
                        mesh.colors32 = null; // Skin shaders can use vertex alpha for data rather than visibility.
                        basis = actor;
                    }
                    else if (source is MeshRenderer && source.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh)
                    { mesh = filter.sharedMesh; basis = source.transform; }
                    else return false;
                    Vector3 offset = basis.position - actor.position;
                    void Copy(Vector3 position, float scale, Material material)
                    {
                        var materials = new Material[mesh.subMeshCount];
                        for (int i=0; i<materials.Length; ++i) materials[i]=material;
                        var copy = new GameObject("Shift pose"); copy.transform.SetParent(root.transform, false);
                        copy.layer = source.gameObject.layer;
                        copy.transform.SetPositionAndRotation(position + offset * scale, basis.rotation);
                        copy.transform.localScale = basis.lossyScale * scale;
                        copy.AddComponent<MeshFilter>().sharedMesh = mesh;
                        var renderer = copy.AddComponent<MeshRenderer>(); renderer.sharedMaterials = materials;
                        renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
                        renderer.lightProbeUsage = LightProbeUsage.Off; renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                        renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                    }
                    if (!fx.stationary) Copy(origin, 1f, fx.departure);
                    fx.AttachArrival(source, mesh.subMeshCount);
                    return true;
                }
                var sources = new List<Renderer>();
                PlayerVisualCollector.Collect(player, gear, body, sources);
                if (sources.Count == 0 || !Capture(sources[0])) return;
                for (int i = 1; i < sources.Count; i++) Capture(sources[i]);
                fx.started = Time.unscaledTime;
                keep = true;
            }
            finally { if (!keep) { if (fx) fx.Stop(); else Release(root); } }
        }

        // Departure-only frozen echo for the offensive-shift motion trail. Shares the gear
        // slot discovery and pose bake with Play, but deliberately builds no live arrival
        // contour: the caller owns the returned root, the material and the baked meshes and
        // fades them on a short independent timer. Play's verified departure+arrival path is
        // left untouched.
        internal static GameObject BakeDepartureEcho(Player player, Vector3 position, Material material, List<Mesh> baked)
        {
            if (!player) return null;
            var gear = player.GetComponentInChildren<VisEquipment>(true);
            var body = gear ? gear.m_bodyModel : null;
            if (!body || !body.enabled || body.forceRenderingOff || !body.gameObject.activeInHierarchy || !body.sharedMesh) return null;
            var root = new GameObject("Shift spectral echo");
            bool keep = false;
            try
            {
                var actor = player.transform;
                var vertices = new List<Vector3>(); var normals = new List<Vector3>(); var tangents = new List<Vector4>();
                bool Capture(Renderer source)
                {
                    Mesh mesh; Transform basis;
                    if (source is SkinnedMeshRenderer skin && skin.sharedMesh)
                    {
                        mesh = new Mesh(); baked.Add(mesh);
                        if (!ShiftPoseBaker.Bake(skin, mesh, actor, source == body, vertices, normals, tangents))
                    { baked.Remove(mesh); Release(mesh); return false; }
                        mesh.colors32 = null; basis = actor;
                    }
                    else if (source is MeshRenderer && source.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh)
                    { mesh = filter.sharedMesh; basis = source.transform; }
                    else return false;
                    Vector3 offset = basis.position - actor.position;
                    var materials = new Material[mesh.subMeshCount];
                    for (int i = 0; i < materials.Length; ++i) materials[i] = material;
                    var copy = new GameObject("Shift pose"); copy.transform.SetParent(root.transform, false);
                    copy.layer = source.gameObject.layer;
                    copy.transform.SetPositionAndRotation(position + offset, basis.rotation);
                    copy.transform.localScale = basis.lossyScale;
                    copy.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var renderer = copy.AddComponent<MeshRenderer>(); renderer.sharedMaterials = materials;
                    renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
                    renderer.lightProbeUsage = LightProbeUsage.Off; renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                    renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                    return true;
                }
                var sources = new List<Renderer>();
                PlayerVisualCollector.Collect(player, gear, body, sources);
                if (sources.Count == 0 || !Capture(sources[0])) return null;
                for (int i = 1; i < sources.Count; i++) Capture(sources[i]);
                keep = true;
                return root;
            }
            finally { if (!keep) Release(root); }
        }

        private static Material CreateTint(Shader shader, Color color)
        {
            var tint = new Material(shader) { color = color };
            tint.SetFloat("_Intensity", 1f);
            tint.SetFloat("_Pulse", 0f);
            return tint;
        }
        private void AttachArrival(Renderer source, int submeshes)
        {
            var part = new GameObject("Shift moving contour") { layer = source.gameObject.layer };
            try
            {
                part.transform.SetParent(source.transform, false);
                Renderer shell;
                if (source is SkinnedMeshRenderer skin)
                {
                    var follower = part.AddComponent<SkinnedMeshRenderer>();
                    follower.sharedMesh = skin.sharedMesh;
                    follower.bones = skin.bones;
                    follower.rootBone = skin.rootBone;
                    follower.localBounds = skin.localBounds;
                    follower.quality = skin.quality;
                    for (int i=0; i<skin.sharedMesh.blendShapeCount; i++) follower.SetBlendShapeWeight(i, skin.GetBlendShapeWeight(i));
                    shell = follower;
                }
                else
                {
                    part.AddComponent<MeshFilter>().sharedMesh = source.GetComponent<MeshFilter>().sharedMesh;
                    shell = part.AddComponent<MeshRenderer>();
                }
                var materials = new Material[submeshes];
                for (int i=0; i<submeshes; i++) materials[i]=arrival;
                shell.sharedMaterials = materials;
                shell.shadowCastingMode = ShadowCastingMode.Off; shell.receiveShadows = false;
                shell.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                shell.lightProbeUsage = LightProbeUsage.Off; shell.reflectionProbeUsage = ReflectionProbeUsage.Off;
                live.Add((source, shell));
            }
            catch { Release(part); throw; }
        }
        private static void ReleaseArrival(Renderer shell)
        {
            if (!shell) return;
            shell.enabled = false;
            shell.gameObject.SetActive(false);
            Release(shell.gameObject);
        }
        private void ClearArrival()
        {
            foreach (var part in live) ReleaseArrival(part.shell);
            live.Clear();
        }
        private void SetOpacity(float elapsed)
        {
            if (wetWave)
            {
                float phase = elapsed / ArrivalDuration;
                Vector3 feet = owner.transform.position;
                arrival.SetFloat("_WaveY", feet.y + WaveHeight(phase));
                int due = MistBurstsDue(phase);
                while (sentMist < due)
                {
                    int band = sentMist++;
                    var effects = SorceryEffectSystem.Current;
                    if (effects) effects.WardSpray(feet + Vector3.up * WaveHeight(MistPhases[band]), band);
                }
                return;
            }
            if (stationary)
            {
                // A bright, short spectral flicker on the live model. No duplicate
                // snapshot at exactly the same coordinates and no renderer toggles.
                departure.SetFloat("_Opacity", 0f);
                arrival.SetFloat("_Opacity", .6f * (1f - Mathf.SmoothStep(0f, 1f,
                    Mathf.InverseLerp(.08f, DepartureDuration, elapsed))));
                return;
            }
            departure.SetFloat("_Opacity", .28f * Mathf.Clamp01(1f - elapsed / DepartureDuration));
            arrival.SetFloat("_Opacity", .39f * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(ArrivalHold, ArrivalDuration, elapsed))));
        }
        private void LateUpdate()
        {
            if (wetWave)
            {
                try { TickWetWave(); }
                catch (System.Exception error)
                {
                    WaterWard.Current?.ReportVisualFailure(error);
                    Stop();
                }
                return;
            }
            float elapsed = Time.unscaledTime - started;
            if (elapsed >= (stationary ? DepartureDuration : ArrivalDuration)) { Stop(); return; }
            SetOpacity(elapsed);
            UpdateArrivalVisibility();
        }
        private void UpdateArrivalVisibility()
        {
            foreach (var part in live) if (part.shell)
            {
                part.shell.enabled = PlayerVisualCollector.Visible(part.source)
                    && (!wetWave || MatchesWetContour(part.source, part.shell));
                if (part.shell.enabled && part.source is SkinnedMeshRenderer sourceSkin
                    && part.shell is SkinnedMeshRenderer shellSkin)
                {
                    // Cloth/modded outfits can replace the display mesh.
                    if (!sourceSkin.sharedMesh || sourceSkin.sharedMesh != shellSkin.sharedMesh)
                    { part.shell.enabled = false; continue; }
                    for (int i = 0; i < sourceSkin.sharedMesh.blendShapeCount; i++)
                        shellSkin.SetBlendShapeWeight(i, sourceSkin.GetBlendShapeWeight(i));
                }
            }
        }
        private static void Release(Object owned)
        {
            if (Application.isPlaying) Destroy(owned); else DestroyImmediate(owned);
        }
        private void Stop() { gameObject.SetActive(false); ReleaseResources(); Release(gameObject); }
        internal static void Dispose()
        {
            foreach (var fx in new List<SpectralShiftVfx>(Active)) if (fx) fx.Stop();
            Active.Clear();
        }
        private void OnDestroy() => ReleaseResources();
        private void ReleaseResources()
        {
            Active.Remove(this);
            wetSources.Clear();
            ClearArrival();
            foreach (var mesh in baked) if (mesh) Release(mesh);
            baked.Clear();
            if (departure) Release(departure);
            if (arrival) Release(arrival);
            departure = arrival = null;
        }
    }
}
