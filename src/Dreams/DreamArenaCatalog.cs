using System;
using System.Collections.Generic;
using System.Linq;
using Jotunn.Managers;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    // Private templates share native meshes/materials, never native gameplay components.
    internal sealed class DreamArenaCatalog : IDisposable
    {
        internal static DreamArenaCatalog Current { get; private set; }
        internal DreamArenaCatalog() { Current = this; }
        private GameObject container;
        private readonly Dictionary<string, GameObject> models = new Dictionary<string, GameObject>();
        private readonly List<Material> owned = new List<Material>();
        internal Material[] Ground { get; private set; }
        internal Mesh GrassMesh { get; private set; }
        internal Material GrassMaterial { get; private set; }
        internal Vector3 GrassScale { get; private set; }
        internal void Prepare()
        {
            if (container) return;
            try
            {
                container = new GameObject("UtilitySorcery Arena catalog"); container.SetActive(false); UnityEngine.Object.DontDestroyOnLoad(container);
                foreach (var asset in DreamArenaPlanner.Assets)
                {
                    var source = PrefabManager.Instance.GetPrefab(asset.id);
                    if (!source) throw new InvalidOperationException("Missing arena asset: " + asset.id);
                    var model = DreamGeometry.Project(source.transform, container.transform, decoration: true, solid: asset.solid);
                    model.transform.localScale *= asset.modelScale;
                    if (model.GetComponentsInChildren<MonoBehaviour>(true).Length != 0 || model.GetComponentsInChildren<Rigidbody>(true).Length != 0
                        || model.GetComponentsInChildren<MeshRenderer>(true).Length == 0)
                        throw new InvalidOperationException("Invalid structural arena template: " + asset.id);
                    VerifyFootprint(model, asset);
                    models.Add(asset.id, model);
                }
                if (ZNet.instance && ZNet.instance.IsDedicated())
                { Ground = new Material[3]; return; } // No camera, clutter or texture dependency on headless peers.
                var stone = PrefabManager.Instance.GetPrefab("stone_floor_2x2");
                var material = stone ? stone.GetComponentsInChildren<MeshRenderer>(true).SelectMany(r => r.sharedMaterials)
                    .FirstOrDefault(m => m && m.name == "stonefloor_2x2") : null;
                if (!material) throw new InvalidOperationException("Native mesh-compatible stonefloor material unavailable.");
                // The terrain shader needs Heightmap paint/biome inputs. Use an ordinary
                // native mesh shader and loaded vanilla textures instead; never mutate it.
                var textures = Resources.FindObjectsOfTypeAll<Texture2D>();
                Texture2D Texture(params string[] names) => names.Select(n => textures.FirstOrDefault(t => t.name.Equals(n, StringComparison.OrdinalIgnoreCase))).FirstOrDefault(t => t);
                Ground = new[] { GroundMaterial(material, Texture("grass", "grass_d"), new Color(.48f, .59f, .36f)),
                    GroundMaterial(material, Texture("dirt_d", "dirtfloor_d"), new Color(.51f, .44f, .33f)),
                    GroundMaterial(material, null, new Color(.53f, .57f, .56f)) };
                var grass = ClutterSystem.instance ? ClutterSystem.instance.m_clutter
                    .Select(c => c.m_prefab ? c.m_prefab.GetComponent<InstanceRenderer>() : null)
                    .FirstOrDefault(c => c && c.m_mesh && c.m_material && c.m_material.name == "grasscross_meadows") : null;
                if (!grass) throw new InvalidOperationException("Audited native Meadows grass source unavailable.");
                GrassMesh = grass.m_mesh; GrassScale = grass.m_scale;
                GrassMaterial = new Material(grass.m_material) { name = "Dream meadow grass", enableInstancing = true }; owned.Add(GrassMaterial);
                UnityEngine.Debug.Log("[DreamArena] Cached script-free native templates; ground shader=" + material.shader.name
                    + " grass_texture=" + Ground[0].mainTexture?.name + " dirt_texture=" + Ground[1].mainTexture?.name + "; no Heightmap material or terrain modifiers.");
            }
            catch { ReleaseResources(); throw; }
        }
        private Material GroundMaterial(Material source, Texture texture, Color tint)
        {
            var result = new Material(source) { name = "Dream arena ground", color = tint }; owned.Add(result);
            if (texture) { result.mainTexture = texture; result.SetTexture("_BumpMap", null); }
            foreach (var property in new[] { "_AddRain", "_AddSnow", "_TriplanarMap", "_Glossiness", "_Metallic" })
                if (result.HasProperty(property)) result.SetFloat(property, 0);
            if (result.HasProperty("_UVScale")) result.SetFloat("_UVScale", 1);
            return result;
        }
        private void VerifyFootprint(GameObject model, DreamArenaAsset asset)
        {
            foreach (var collider in model.GetComponentsInChildren<Collider>(true))
            {
                Bounds box;
                if (collider is MeshCollider mesh) box = mesh.sharedMesh.bounds;
                else if (collider is BoxCollider cube) box = new Bounds(cube.center, cube.size);
                else if (collider is SphereCollider sphere) box = new Bounds(sphere.center, Vector3.one * (sphere.radius * 2));
                else if (collider is CapsuleCollider capsule)
                {
                    var size = Vector3.one * (capsule.radius * 2); size[capsule.direction] = Mathf.Max(capsule.height, capsule.radius * 2);
                    box = new Bounds(capsule.center, size);
                }
                else throw new InvalidOperationException("Unverified arena collider: " + collider.GetType().Name);
                for (int x = -1; x <= 1; x += 2) for (int y = -1; y <= 1; y += 2) for (int z = -1; z <= 1; z += 2)
                {
                    var corner = box.center + Vector3.Scale(box.extents, new Vector3(x, y, z));
                    var point = container.transform.InverseTransformPoint(collider.transform.TransformPoint(corner));
                    if (new Vector2(point.x, point.z).magnitude > asset.radius + .01f || point.y > DreamArenaPlanner.Top - 1)
                        throw new InvalidOperationException("Native collider exceeds saved arena clearance: " + asset.id);
                }
            }
        }
        internal GameObject Instantiate(string id, Transform parent) => UnityEngine.Object.Instantiate(models[id], parent, false);
        public void Dispose()
        {
            ReleaseResources();
            if (Current == this) Current = null;
        }
        private void ReleaseResources()
        {
            if (container) UnityEngine.Object.Destroy(container); container = null; models.Clear();
            foreach (var material in owned) if (material) UnityEngine.Object.Destroy(material);
            owned.Clear(); Ground = null; GrassMaterial = null; GrassMesh = null;
        }
    }
}
