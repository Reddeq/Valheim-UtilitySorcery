using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReddeqsUtilitySorcery.Effects
{
    // One shared material, one entry per object, independent disposable reasons.
    // DrawMesh adds only a render pass: no cloned gameplay hierarchy or original material writes.
    internal sealed class SurfaceGlowSystem : IDisposable
    {
        internal static SurfaceGlowSystem Current { get; private set; }
        private readonly SorceryEffectConfig config;
        private readonly ManualLogSource log;
        private readonly Dictionary<GameObject, Entry> entries = new Dictionary<GameObject, Entry>();
        private readonly Dictionary<string, Handle> suspensions = new Dictionary<string, Handle>();
        private readonly HashSet<string> seen = new HashSet<string>();
        private readonly List<string> removedSuspensions = new List<string>();
        private readonly List<GameObject> removed = new List<GameObject>();
        private AssetBundle bundle;
        private Material material;
        private bool probed, disposed;
        private ZNetScene world;
        private Player character;
        private static readonly int AlphaId = Shader.PropertyToID("_Opacity");
        private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
        private static readonly int PulseId = Shader.PropertyToID("_Pulse");

        internal sealed class Handle : IDisposable
        {
            private readonly SurfaceGlowSystem owner;
            private Entry entry;
            private readonly object reason = new object();
            internal Handle(SurfaceGlowSystem owner, Entry entry) { this.owner = owner; this.entry = entry; entry.Life.Begin(reason); }
            internal void End(bool fast = false, bool flash = false)
            {
                var previous = entry; entry = null;
                if (previous == null || previous.Disposed || owner.disposed) return;
                previous.Life.End(reason, fast);
                if (flash)
                {
                    previous.Life.Flash(Time.unscaledTime);
                    // A launch flash owns its mesh snapshot, so native destruction/pickup
                    // of the physical item cannot truncate the short visual tail.
                    if (previous.Life.Reasons == 0 && owner.config.ObjectOverlayEnabled.Value)
                        try { previous.Freeze(); }
                        catch (Exception error) { owner.Fail(error); }
                }
            }
            public void Dispose() => End();
        }

        internal sealed class Entry : IDisposable
        {
            internal readonly GameObject Target;
            internal readonly SurfaceGlowLifetime Life = new SurfaceGlowLifetime();
            private readonly List<Surface> surfaces = new List<Surface>();
            private readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
            internal bool Frozen { get; private set; }
            internal bool Disposed { get; private set; }
            private bool built;
            private sealed class Surface
            {
                internal Renderer Source;
                internal Mesh Mesh;
                internal Matrix4x4 Matrix;
                internal int Layer;
                internal bool OwnsMesh;
            }
            internal Entry(GameObject target) { Target = target; }
            internal void Resume()
            {
                if (!Frozen) return;
                Clear(); Frozen = false;
            }
            private void Build()
            {
                if (built || !Target) return;
                built = true;
                foreach (var source in Target.GetComponentsInChildren<Renderer>(true))
                {
                    if (!(source is MeshRenderer) && !(source is SkinnedMeshRenderer)) continue;
                    if (!OwnsSurface(Target.transform, source.transform)) continue;
                    var mesh = source is SkinnedMeshRenderer skin ? skin.sharedMesh : source.GetComponent<MeshFilter>()?.sharedMesh;
                    if (!mesh) continue;
                    var surface = new Surface { Source = source, Mesh = mesh, Layer = source.gameObject.layer };
                    if (source is SkinnedMeshRenderer)
                    {
                        surface.Mesh = new Mesh { name = "SurfaceGlow Skin" };
                        surface.Mesh.MarkDynamic(); surface.OwnsMesh = true;
                    }
                    surfaces.Add(surface);
                }
            }
            internal void Freeze()
            {
                Build();
                for (var i = surfaces.Count - 1; i >= 0; i--)
                {
                    var surface = surfaces[i]; var source = surface.Source;
                    if (!Visible(source)) { Release(surface); surfaces.RemoveAt(i); continue; }
                    surface.Matrix = source.localToWorldMatrix;
                    if (source is SkinnedMeshRenderer skin) skin.BakeMesh(surface.Mesh);
                    else { surface.Mesh = UnityEngine.Object.Instantiate(surface.Mesh); surface.OwnsMesh = true; }
                }
                Frozen = true;
            }
            internal void Draw(Material material, SorceryEffectConfig config, Camera camera)
            {
                Build();
                properties.SetFloat(AlphaId, config.ObjectOverlayOpacity.Value * Life.Alpha);
                properties.SetFloat(IntensityId, config.ObjectOverlayIntensity.Value);
                properties.SetFloat(PulseId, config.ObjectOverlayPulse.Value);
                foreach (var surface in surfaces)
                {
                    if (!Frozen)
                    {
                        if (!Visible(surface.Source) || !OwnsSurface(Target.transform, surface.Source.transform)) continue;
                        surface.Matrix = surface.Source.localToWorldMatrix;
                        if (surface.Source is SkinnedMeshRenderer skin) skin.BakeMesh(surface.Mesh);
                        else surface.Mesh = surface.Source.GetComponent<MeshFilter>()?.sharedMesh;
                    }
                    else if (surface.Source && surface.Source.enabled && surface.Source.gameObject.activeInHierarchy)
                    {
                        // Follow the launched item while it exists; retain the last world
                        // pose and owned geometry if native pickup/destruction removes it.
                        surface.Matrix = surface.Source.localToWorldMatrix;
                        if (surface.Source is SkinnedMeshRenderer skin) skin.BakeMesh(surface.Mesh);
                    }
                    if (!surface.Mesh) continue;
                    for (var submesh = 0; submesh < surface.Mesh.subMeshCount; submesh++)
                        Graphics.DrawMesh(surface.Mesh, surface.Matrix, material, surface.Layer, camera, submesh,
                            properties, ShadowCastingMode.Off, false, null, LightProbeUsage.Off);
                }
            }
            private static bool Visible(Renderer source) => source && source.enabled && !source.forceRenderingOff
                && source.gameObject.activeInHierarchy && source.isVisible;
            private static void Release(Surface surface)
            { if (surface.OwnsMesh && surface.Mesh) UnityEngine.Object.Destroy(surface.Mesh); }
            internal void Clear()
            {
                foreach (var surface in surfaces) Release(surface);
                surfaces.Clear(); built = false;
            }
            public void Dispose() { Disposed = true; Clear(); }
        }

        internal SurfaceGlowSystem(SorceryEffectConfig config, ManualLogSource log)
        {
            this.config = config; this.log = log; Current = this;
            Camera.onPreCull += RenderCamera;
        }

        // Stop at character/independent network-object boundaries. Native cart wheel
        // rigidbodies remain included; passengers, dropped cargo and attached weapons do not.
        internal static bool OwnsSurface(Transform root, Transform source)
        {
            for (var node = source; node; node = node.parent)
            {
                if (node.GetComponent<Character>()) return false;
                if (node == root) return true;
                if (node.GetComponent<ZNetView>() || node.GetComponent<ItemDrop>()) return false;
            }
            return false;
        }
        internal Handle Begin(GameObject target)
        {
            if (disposed || !target || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return null;
            try
            {
                CheckWorld();
                if (!world || !character) return null;
                if (!entries.TryGetValue(target, out var entry)) entries.Add(target, entry = new Entry(target));
                entry.Resume();
                return new Handle(this, entry);
            }
            catch (Exception error) { Fail(error); return null; }
        }
        private void CheckWorld()
        {
            if (!ZNetScene.instance || !Player.m_localPlayer || !ReferenceEquals(world, ZNetScene.instance)
                || !ReferenceEquals(character, Player.m_localPlayer))
            {
                Clear(); world = ZNetScene.instance; character = Player.m_localPlayer;
            }
        }
        private void ObserveSuspensions()
        {
            seen.Clear();
            var network = TelekinesisNetworkManager.Current;
            if (network && network.Ready && world)
                foreach (var lease in network.Leases.Values)
                {
                    if (lease.Phase != TelekinesisPhase.Suspended) continue;
                    var target = world.FindInstance(lease.Object);
                    var casterObject = world.FindInstance(lease.Character);
                    var caster = casterObject ? casterObject.GetComponent<Player>() : null;
                    var view = target ? target.GetComponent<ZNetView>() : null;
                    if (!caster || caster.IsDead() || caster.IsTeleporting() || !view || !view.IsValid()
                        || view.GetZDO().GetOwner() != lease.Peer || view.GetZDO().DataRevision < lease.MinimumRevision) continue;
                    seen.Add(lease.Id);
                    if (!suspensions.ContainsKey(lease.Id)) suspensions.Add(lease.Id, Begin(target));
                }
            removedSuspensions.Clear();
            foreach (var pair in suspensions)
                if (!seen.Contains(pair.Key)) { pair.Value?.Dispose(); removedSuspensions.Add(pair.Key); }
            foreach (var id in removedSuspensions) suspensions.Remove(id);
        }
        internal Shader RimShader => !disposed && EnsureMaterial() ? material.shader : null;

        private bool EnsureMaterial()
        {
            if (probed) return material;
            probed = true;
            using (var stream = typeof(SurfaceGlowSystem).Assembly.GetManifestResourceStream("ReddeqsUtilitySorcery.Assets.surfaceglow"))
            {
                if (stream != null)
                {
                    using (var bytes = new MemoryStream())
                    { stream.CopyTo(bytes); bundle = AssetBundle.LoadFromMemory(bytes.ToArray()); }
                    var shader = bundle ? bundle.LoadAsset<Shader>("Assets/SurfaceGlow/SurfaceGlow.shader") : null;
                    if (shader && shader.isSupported) material = new Material(shader) { name = "UtilitySorcery Surface Glow" };
                }
            }
            if (!material) log.LogWarning("Surface Glow shader unavailable or unsupported; object overlay disabled.");
            return material;
        }
        internal void Tick()
        {
            if (disposed) return;
            try { TickCore(); }
            catch (Exception error) { Fail(error); }
        }
        private void TickCore()
        {
            CheckWorld();
            if (!world || !character) return;
            // Observe before updating fades: hold -> suspension has no frame at zero alpha.
            ObserveSuspensions();
            var draw = config.ObjectOverlayEnabled.Value && EnsureMaterial();
            removed.Clear();
            foreach (var pair in entries)
            {
                var entry = pair.Value;
                entry.Life.Tick(Time.unscaledTime, Time.unscaledDeltaTime);
                if ((!entry.Target && !entry.Frozen) || entry.Life.Finished)
                { entry.Dispose(); removed.Add(pair.Key); continue; }
                if (!draw && !entry.Frozen) entry.Clear();
            }
            foreach (var target in removed) entries.Remove(target);
        }
        private void RenderCamera(Camera camera)
        {
            if (disposed || !camera || Anomalies.HiddenAnomalyRift.IsAuxiliaryCamera(camera) || !world || !character || !ReferenceEquals(world, ZNetScene.instance)
                || !ReferenceEquals(character, Player.m_localPlayer) || !config.ObjectOverlayEnabled.Value || !material) return;
            try
            {
                // Sample the rendered pose after LateUpdate, separately for each camera.
                // An early matrix snapshot can intersect a moving/interpolated native renderer.
                foreach (var entry in entries.Values)
                    if ((entry.Target || entry.Frozen) && entry.Life.Alpha > 0)
                        entry.Draw(material, config, camera);
            }
            catch (Exception error) { Fail(error); }
        }
        private void Fail(Exception error)
        {
            if (disposed) return;
            log.LogWarning("Surface Glow disabled after presentation failure; other effects continue: " + error);
            Dispose();
        }
        private void Clear()
        {
            foreach (var handle in suspensions.Values) handle?.Dispose();
            suspensions.Clear();
            foreach (var entry in entries.Values) entry.Dispose();
            entries.Clear();
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Camera.onPreCull -= RenderCamera;
            Clear();
            if (material) UnityEngine.Object.Destroy(material);
            if (bundle) bundle.Unload(true);
            material = null; bundle = null;
            if (ReferenceEquals(Current, this)) Current = null;
        }
    }
}
