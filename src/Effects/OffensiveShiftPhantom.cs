using System.Collections.Generic;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReddeqsUtilitySorcery.Effects
{
    // Local-only aim preview: a baked spectral snapshot of the player posed at the
    // resolved rear point. No collider, no RPC; targeting raycasts can never select it.
    // The pose is refreshed at low frequency while held, not animated on a live rig.
    internal sealed class OffensiveShiftPhantom : MonoBehaviour
    {
        private const float Opacity = .4f;
        private const float RefreshInterval = .5f;
        private static readonly HashSet<OffensiveShiftPhantom> Active = new HashSet<OffensiveShiftPhantom>();
        private readonly List<Mesh> baked = new List<Mesh>();
        private Player owner;
        private Material tint;
        private bool built;
        private float lastBake;

        internal static OffensiveShiftPhantom Ensure(Player player)
        {
            if (!player) return null;
            foreach (var existing in Active) if (existing && existing.owner == player) return existing;
            var root = new GameObject("Offensive shift aim phantom");
            var phantom = root.AddComponent<OffensiveShiftPhantom>();
            phantom.owner = player;
            Active.Add(phantom);
            return phantom;
        }

        internal void Show(Vector3 destination, Quaternion facing)
        {
            if (!owner) { Release(gameObject); return; }
            if (!built || Time.unscaledTime - lastBake >= RefreshInterval) Rebuild();
            transform.SetPositionAndRotation(destination, facing);
            gameObject.SetActive(built);
        }
        internal void Hide() => gameObject.SetActive(false);

        private void Rebuild()
        {
            ClearChildren();
            built = false;
            var gear = owner.GetComponentInChildren<VisEquipment>(true);
            var body = gear ? gear.m_bodyModel : null;
            var shader = SurfaceGlowSystem.Current?.RimShader;
            if (!body || !body.enabled || body.forceRenderingOff || !body.gameObject.activeInHierarchy || !body.sharedMesh || !shader) return;
            if (!tint) tint = CreateTint(shader, new Color(.7f, .75f, .98f));
            tint.SetFloat("_Opacity", Opacity);
            var actor = owner.transform;
            var vertices = new List<Vector3>(); var normals = new List<Vector3>(); var tangents = new List<Vector4>();
            bool Capture(Renderer source)
            {
                if (source is SkinnedMeshRenderer skin && skin.sharedMesh)
                {
                    var mesh = new Mesh();
                    if (!OdinSpectralPresence.BakeSkinPose(skin, mesh, actor, vertices, normals, tangents, out _, out _))
                    { Release(mesh); return false; }
                    mesh.colors32 = null; // Skin shaders can use vertex alpha for data rather than visibility.
                    baked.Add(mesh);
                    // Baked vertices are actor-local; the root supplies destination + facing.
                    AddChild(mesh, Vector3.zero, Quaternion.identity, actor.lossyScale, source.gameObject.layer);
                }
                else if (source is MeshRenderer && source.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh)
                {
                    var basis = source.transform;
                    AddChild(filter.sharedMesh, actor.InverseTransformPoint(basis.position),
                        Quaternion.Inverse(actor.rotation) * basis.rotation, basis.lossyScale, source.gameObject.layer);
                }
                else return false;
                return true;
            }
            var sources = new List<Renderer>();
            PlayerVisualCollector.Collect(owner, gear, body, sources);
            if (sources.Count == 0 || !Capture(sources[0])) return;
            for (int i = 1; i < sources.Count; i++) Capture(sources[i]);
            built = true;
            lastBake = Time.unscaledTime;
        }

        private void AddChild(Mesh mesh, Vector3 localPosition, Quaternion localRotation, Vector3 localScale, int layer)
        {
            var materials = new Material[mesh.subMeshCount];
            for (int i = 0; i < materials.Length; ++i) materials[i] = tint;
            var child = new GameObject("Phantom pose");
            child.transform.SetParent(transform, false);
            child.layer = layer;
            child.transform.localPosition = localPosition;
            child.transform.localRotation = localRotation;
            child.transform.localScale = localScale;
            child.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = child.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off; renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        }

        private void ClearChildren()
        {
            for (int i = transform.childCount - 1; i >= 0; i--) Release(transform.GetChild(i).gameObject);
            foreach (var mesh in baked) if (mesh) Release(mesh);
            baked.Clear();
        }
        private static Material CreateTint(Shader shader, Color color)
        {
            var material = new Material(shader) { color = color };
            material.SetFloat("_Intensity", 1f);
            material.SetFloat("_Pulse", 0f);
            return material;
        }
        private void Update()
        {
            // Safety net: the owning session normally releases the phantom on End.
            if (!owner) { Release(gameObject); return; }
            if (built && tint && Time.unscaledTime - lastBake >= RefreshInterval) Rebuild();
        }
        private static void Release(Object owned)
        {
            if (Application.isPlaying) Destroy(owned); else DestroyImmediate(owned);
        }
        internal void Release()
        {
            gameObject.SetActive(false);
            Release(gameObject);
        }
        internal static void Dispose()
        {
            foreach (var phantom in new List<OffensiveShiftPhantom>(Active)) if (phantom) phantom.Release();
            Active.Clear();
        }
        private void OnDestroy()
        {
            Active.Remove(this);
            ClearChildren();
            if (tint) Release(tint);
            tint = null;
        }
    }
}
