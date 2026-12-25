using System;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReddeqsUtilitySorcery.Effects
{
    // Custom/Distortion has an anonymous GrabPass in the installed game. ALL waves
    // share one dynamic mesh/renderer, so it runs once per camera/frame, not per shot.
    internal sealed class TelekinesisShockwaveVfx : MonoBehaviour
    {
        internal static TelekinesisShockwaveVfx Current { get; private set; }
        private const int Segments = 40, Sides = 8, AtlasSize = 64;
        private const int VerticesPerWave = (Segments + 1) * (Sides + 1);
        private const string SourcePrefab = "vfx_StaffShield", SourceMaterial = "staff_shield_shard", DistortionShader = "Custom/Distortion";
        private readonly ShockwaveState state = new ShockwaveState();
        private SorceryEffectConfig config;
        private ManualLogSource log;
        private ZNetScene world;
        private Player character;
        private GameObject batch;
        private Mesh mesh;
        private MeshRenderer renderer;
        private Material high, low;
        private Texture2D albedo, normals;
        private Vector3[] vertices, vertexNormals;
        private Vector4[] tangents;
        private Vector2[] uv;
        private float[] ringCos, ringSin, tubeCos, tubeSin;
        private bool probed, failed;
        private float nextRemote;

        internal void Initialize(SorceryEffectConfig settings, ManualLogSource logger)
        { config = settings; log = logger; Current = this; }
        internal void Play(ShockwaveEvent message)
        {
            if (failed || config == null || !ShockwaveState.Enabled(config.ShockwaveEnabled.Value,
                config.ShockwaveQuality.Value, config.ShockwaveIntensity.Value) || !Player.m_localPlayer
                || !ZNetScene.instance || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            try
            {
                CheckWorld();
                var camera = Utils.GetMainCamera();
                if (!camera || state.Admit(message, camera.transform.position, Time.unscaledTime) < 0) return;
                EnsureResources();
            }
            catch (Exception error) { Disable(error); }
        }
        private void LateUpdate()
        {
            if (config == null) return;
            try
            {
                CheckWorld();
                if (failed || !world || !character) return;
                if (!ShockwaveState.Enabled(config.ShockwaveEnabled.Value, config.ShockwaveQuality.Value, config.ShockwaveIntensity.Value))
                { state.Tick(Time.unscaledTime); Clear(false); return; }
                if (Time.unscaledTime >= nextRemote)
                { nextRemote = Time.unscaledTime + 0.05f; ObserveThrows(); }
                state.Tick(Time.unscaledTime);
                var any = false;
                foreach (var slot in state.Slots) if (slot.Active) { any = true; break; }
                if (!any) { if (batch) batch.SetActive(false); return; }
                EnsureResources();
                if (!batch) return;
                var mode = ShockwaveState.Mode(config.ShockwaveQuality.Value, high);
                var material = mode == ShockwaveQuality.High ? high : low;
                if (!material) return;
                renderer.sharedMaterial = material;
                Draw();
            }
            catch (Exception error) { Disable(error); }
        }
        private void CheckWorld()
        {
            // Destroyed Unity objects compare equal to null; identity alone would miss disconnect cleanup.
            if (!ZNetScene.instance || !Player.m_localPlayer)
            {
                Clear(); world = null; character = null; return;
            }
            if (ReferenceEquals(world, ZNetScene.instance) && ReferenceEquals(character, Player.m_localPlayer)) return;
            Clear(); failed = false; ShockwaveLaunch.Reset();
            world = ZNetScene.instance; character = Player.m_localPlayer;
        }
        private void ObserveThrows()
        {
            var network = TelekinesisNetworkManager.Current;
            if (!network || !network.Ready) return;
            foreach (var lease in network.Leases.Values)
            {
                if (lease.Peer == ZNet.GetUID() || lease.Phase != TelekinesisPhase.Launched && lease.Phase != TelekinesisPhase.Settling) continue;
                var obj = world.FindInstance(lease.Object);
                var view = obj ? obj.GetComponent<ZNetView>() : null;
                if (!view || !view.IsValid()) continue;
                ShockwaveLaunch.Observe(view.GetZDO(), lease.Id, lease.Quick ? ShockwaveAction.QuickThrow : ShockwaveAction.TelekinesisThrow);
            }
        }
        private void EnsureResources()
        {
            if (!batch) CreateBatch();
            if (config.ShockwaveQuality.Value == ShockwaveQuality.High && !probed)
            {
                probed = true;
                var prefab = world.GetPrefab(SourcePrefab);
                if (prefab)
                    foreach (var sourceRenderer in prefab.GetComponentsInChildren<Renderer>(true))
                    {
                        foreach (var source in sourceRenderer.sharedMaterials)
                        {
                            if (!source || source.name != SourceMaterial || !source.shader || source.shader.name != DistortionShader
                                || !source.shader.isSupported || !source.HasProperty("_NormalTex") || !source.HasProperty("_RefractionIntensity")
                                || !source.HasProperty("_NormalScale") || !source.HasProperty("_DepthFade") || !source.HasProperty("_WaveVel")) continue;
                            high = new Material(source) { name = "UtilitySorcery Shockwave Distortion" };
                            normals = CreateAtlas(true);
                            high.SetTexture("_MainTex", albedo); high.SetTextureScale("_MainTex", Vector2.one); high.SetTextureOffset("_MainTex", Vector2.zero);
                            high.SetTexture("_NormalTex", normals); high.SetTextureScale("_NormalTex", Vector2.one); high.SetTextureOffset("_NormalTex", Vector2.zero);
                            high.SetFloat("_RefractionIntensity", 0.045f); high.SetFloat("_NormalScale", 0.6f);
                            high.SetFloat("_WaveVel", 0); high.SetFloat("_DepthFade", 0.15f);
                            high.SetFloat("_Metallic", 0); high.SetFloat("_Glossiness", 0);
                            high.SetColor("_Color", new Color(0.96f, 0.985f, 1, 0.55f));
                            // No light-dependent additive pass; retain native forward/refraction and its GrabPass.
                            high.SetShaderPassEnabled("FORWARDADD", false);
                            log.LogInfo("Shockwave High: cloned vfx_StaffShield/staff_shield_shard (Custom/Distortion); one batched renderer. Live refraction still requires visual validation.");
                            return;
                        }
                    }
                log.LogWarning("Shockwave: supported native staff_shield_shard distortion material unavailable; High uses Low imitation (no background refraction).");
            }
        }
        private void CreateBatch()
        {
            albedo = CreateAtlas(false);
            var native = Canvas.GetDefaultCanvasMaterial();
            if (native && native.shader && native.shader.isSupported)
            {
                low = new Material(native) { name = "UtilitySorcery Shockwave Fallback", mainTexture = albedo,
                    color = new Color(0.65f, 0.85f, 1, 0.13f), renderQueue = 3000 };
                low.SetInt("unity_GUIZTestMode", (int)CompareFunction.LessEqual);
                low.DisableKeyword("UNITY_UI_CLIP_RECT"); low.DisableKeyword("UNITY_UI_ALPHACLIP");
            }
            vertices = new Vector3[VerticesPerWave * ShockwaveState.Capacity];
            vertexNormals = new Vector3[vertices.Length]; tangents = new Vector4[vertices.Length]; uv = new Vector2[vertices.Length];
            ringCos = new float[Segments + 1]; ringSin = new float[Segments + 1];
            tubeCos = new float[Sides + 1]; tubeSin = new float[Sides + 1];
            for (var i = 0; i <= Segments; i++) { var a = i * Mathf.PI * 2 / Segments; ringCos[i] = Mathf.Cos(a); ringSin[i] = Mathf.Sin(a); }
            for (var i = 0; i <= Sides; i++) { var a = i * Mathf.PI * 2 / Sides; tubeCos[i] = Mathf.Cos(a); tubeSin[i] = Mathf.Sin(a); }
            var indices = new int[ShockwaveState.Capacity * Segments * Sides * 6]; var n = 0;
            for (var slot = 0; slot < ShockwaveState.Capacity; slot++)
            for (var ring = 0; ring < Segments; ring++)
            for (var side = 0; side < Sides; side++)
            {
                var a = slot * VerticesPerWave + ring * (Sides + 1) + side; var b = a + Sides + 1;
                indices[n++] = a; indices[n++] = b; indices[n++] = a + 1;
                indices[n++] = a + 1; indices[n++] = b; indices[n++] = b + 1;
            }
            mesh = new Mesh { name = "UtilitySorcery Batched Shockwaves" }; mesh.MarkDynamic();
            mesh.vertices = vertices; mesh.triangles = indices;
            batch = new GameObject("UtilitySorcery Shockwaves (16 pooled slots)"); batch.transform.SetParent(transform, false);
            batch.AddComponent<MeshFilter>().sharedMesh = mesh;
            renderer = batch.AddComponent<MeshRenderer>(); renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false; renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            batch.SetActive(false);
        }
        private static Texture2D CreateAtlas(bool normal)
        {
            // Rows encode gain, avoiding per-wave materials/property blocks/GrabPasses.
            // RGBA32 has A=1 for normals, compatible with RGB and RGorAG unpacking.
            var pixels = new Color[AtlasSize * AtlasSize];
            for (var y = 0; y < AtlasSize; y++)
            for (var x = 0; x < AtlasSize; x++)
            {
                var gain = (float)y / (AtlasSize - 1); var angle = (float)x / (AtlasSize - 1) * Mathf.PI * 2;
                var nx = Mathf.Sin(angle) * 0.65f * gain;
                pixels[y * AtlasSize + x] = normal ? new Color(nx * 0.5f + 0.5f, 0.5f, Mathf.Sqrt(1 - nx * nx) * 0.5f + 0.5f, 1)
                    : new Color(1, 1, 1, gain);
            }
            var texture = new Texture2D(AtlasSize, AtlasSize, TextureFormat.RGBA32, false, true)
            { name = normal ? "Shockwave radial normal atlas" : "Shockwave fade atlas", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            texture.SetPixels(pixels); texture.Apply(false, true); return texture;
        }
        private void Draw()
        {
            var camera = Utils.GetMainCamera();
            if (!camera) { batch.SetActive(false); return; }
            var bounds = new Bounds(camera.transform.position, Vector3.zero); var first = true;
            for (var s = 0; s < state.Slots.Length; s++)
            {
                var slot = state.Slots[s]; var offset = s * VerticesPerWave;
                if (!slot.Active || (slot.Event.Position - camera.transform.position).sqrMagnitude > ShockwaveState.MaximumDistance * ShockwaveState.MaximumDistance)
                {
                    for (var j = 0; j < VerticesPerWave; j++) { vertices[offset + j] = camera.transform.position; uv[offset + j] = new Vector2(0, 0.5f / AtlasSize); }
                    continue;
                }
                var message = slot.Event; var profile = ShockwaveProfile.For(message.Action); var age = Time.unscaledTime - slot.Started;
                var scale = ShockwaveState.Clamp(message.Scale, 0.1f, 3);
                var radius = profile.Radius * profile.RadiusFactor(message.Action, age) * scale;
                var thickness = (0.035f + 0.035f * (1 - age / profile.Duration)) * scale;
                if (ShockwaveProfile.CreatureForce(message.Action)) thickness *= 2.2f;
                var center = message.Position + message.Direction.normalized
                    * profile.Travel(message.Action, age, message.Direction.magnitude);
                var gain = ShockwaveState.Clamp(profile.Gain(age) * ShockwaveState.Clamp(message.Intensity, 0, 2)
                    * ShockwaveState.Clamp(config.ShockwaveIntensity.Value, 0, 2), 0, 1);
                var v = (gain * (AtlasSize - 1) + 0.5f) / AtlasSize;
                var rotation = Quaternion.FromToRotation(Vector3.forward, message.Direction.normalized);
                for (var ring = 0; ring <= Segments; ring++)
                for (var side = 0; side <= Sides; side++)
                {
                    var index = offset + ring * (Sides + 1) + side;
                    var radial = new Vector3(ringCos[ring], ringSin[ring], 0);
                    vertices[index] = center + rotation * (radial * (radius + tubeCos[side] * thickness) + Vector3.forward * (tubeSin[side] * thickness));
                    vertexNormals[index] = rotation * (radial * tubeCos[side] + Vector3.forward * tubeSin[side]);
                    var tangent = rotation * (-radial * tubeSin[side] + Vector3.forward * tubeCos[side]);
                    tangents[index] = new Vector4(tangent.x, tangent.y, tangent.z, 1);
                    uv[index] = new Vector2(((float)side / Sides * (AtlasSize - 1) + 0.5f) / AtlasSize, v);
                }
                var extent = Vector3.one * (radius + thickness);
                if (first) { bounds = new Bounds(center, extent * 2); first = false; }
                else { bounds.Encapsulate(center - extent); bounds.Encapsulate(center + extent); }
            }
            mesh.vertices = vertices; mesh.normals = vertexNormals; mesh.tangents = tangents; mesh.uv = uv; mesh.bounds = bounds;
            batch.SetActive(!first);
        }
        private void Disable(Exception error)
        { failed = true; Clear(); ShockwaveLaunch.Failure(error); }
        private void Clear(bool forgetReceipts = true)
        {
            if (forgetReceipts) state.Clear(); else state.Cancel();
            if (batch) { batch.SetActive(false); Destroy(batch); }
            if (mesh) Destroy(mesh); if (high) Destroy(high); if (low) Destroy(low);
            if (albedo) Destroy(albedo); if (normals) Destroy(normals);
            batch = null; mesh = null; renderer = null; high = null; low = null; albedo = null; normals = null;
            vertices = null; vertexNormals = null; tangents = null; uv = null;
            ringCos = null; ringSin = null; tubeCos = null; tubeSin = null; probed = false;
        }
        internal void Shutdown()
        { Clear(); config = null; if (Current == this) Current = null; ShockwaveLaunch.Reset(); }
        private void OnDestroy() => Shutdown();
    }
}
