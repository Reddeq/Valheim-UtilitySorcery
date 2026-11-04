using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal sealed class DreamArenaGeometry : MonoBehaviour
    {
        internal DreamArenaTerrain Terrain { get; private set; }
        internal MeshCollider Surface { get; private set; }
        internal readonly List<BoxCollider> Barriers = new List<BoxCollider>();
        private Mesh surfaceMesh;
        internal IEnumerator Build(DreamRoom room, DreamArenaCatalog catalog, DreamRoomCatalog rooms, DreamPreparationProfile profile)
        {
            var layout = room.Layout;
            using (profile.Measure(DreamStage.ArenaCatalog)) catalog.Prepare();
            using (profile.Measure(DreamStage.Terrain))
            {
                Terrain = DreamArenaTerrain.Build(layout);
                surfaceMesh = new Mesh { name = "Dream arena terrain" };
                surfaceMesh.vertices = Terrain.vertices.Select(v => (Vector3)v).ToArray();
                surfaceMesh.uv = Terrain.vertices.Select(v => new Vector2(v.x * .25f, v.z * .25f)).ToArray();
                var indices = new[] { new List<int>(), new List<int>(), new List<int>() };
                for (int i = 0; i < Terrain.triangles.Length; i += 3)
                {
                    var p = Terrain.vertices[Terrain.triangles[i]];
                    float noise = DreamArenaTerrain.Noise(layout.seed ^ 701, p.x / 17, p.z / 17);
                    int material = Math.Abs(p.x) < 3 || noise < -.35f ? 1 : noise > .48f ? 2 : 0;
                    indices[material].Add(Terrain.triangles[i]); indices[material].Add(Terrain.triangles[i + 1]); indices[material].Add(Terrain.triangles[i + 2]);
                }
                surfaceMesh.subMeshCount = 3;
                for (int i = 0; i < 3; i++) surfaceMesh.SetTriangles(indices[i], i);
                surfaceMesh.RecalculateNormals(); surfaceMesh.RecalculateTangents(); surfaceMesh.RecalculateBounds();
                gameObject.layer = LayerMask.NameToLayer("piece");
                gameObject.AddComponent<MeshFilter>().sharedMesh = surfaceMesh;
                if (!ZNet.instance.IsDedicated()) gameObject.AddComponent<MeshRenderer>().sharedMaterials = catalog.Ground;
            }
            yield return null;
            using (profile.Measure(DreamStage.Colliders))
            {
                Surface = gameObject.AddComponent<MeshCollider>(); Surface.sharedMesh = surfaceMesh;
                foreach (var box in layout.arena.perimeter)
                {
                    var wall = new GameObject("Dream arena invisible boundary"); wall.layer = LayerMask.NameToLayer("piece"); wall.transform.SetParent(transform, false);
                    var collider = wall.AddComponent<BoxCollider>(); collider.center = ((Vector3)box.min + (Vector3)box.max) / 2;
                    collider.size = (Vector3)box.max - (Vector3)box.min; Barriers.Add(collider);
                }
            }
            yield return null;
            for (int i = 0; i < layout.arena.decorations.Count; i++)
            {
                using (profile.Measure(DreamStage.Decorations))
                {
                    var d = layout.arena.decorations[i]; var model = catalog.Instantiate(d.prefab, transform);
                    model.transform.localPosition = d.position; model.transform.localRotation = Quaternion.Euler(0, d.yaw, 0); model.transform.localScale *= d.scale;
                }
                if (i % 12 == 11) yield return null;
            }
            using (profile.Measure(DreamStage.Decorations))
                if (!ZNet.instance.IsDedicated()) gameObject.AddComponent<DreamArenaGrass>().Prepare(layout, Terrain, catalog);
            using (profile.Measure(DreamStage.Exits))
            {
                var veg = UnityEngine.Object.Instantiate(rooms.Vegvisir, transform, false);
                veg.name = "Dream arena next floor"; veg.transform.localPosition = layout.next;
                veg.transform.localRotation = Quaternion.Euler(0, 180, 0); veg.AddComponent<DreamNextFloor>();
                var wake = GameObject.CreatePrimitive(PrimitiveType.Cube); wake.name = "Dream wake"; wake.layer = LayerMask.NameToLayer("piece");
                wake.transform.SetParent(transform, false); wake.transform.localPosition = (Vector3)layout.wake + Vector3.up * .275f;
                wake.transform.localScale = new Vector3(.25f, .55f, .25f); wake.GetComponent<Renderer>().sharedMaterial = catalog.Ground[2]; wake.AddComponent<DreamExit>();
            }
        }
        internal void ReleaseResources()
        {
            if (Surface) Surface.sharedMesh = null;
            var filter = GetComponent<MeshFilter>(); if (filter) filter.sharedMesh = null;
            if (surfaceMesh) UnityEngine.Object.Destroy(surfaceMesh);
            surfaceMesh = null; Terrain = null; Barriers.Clear();
        }
        private void OnDestroy() => ReleaseResources();
    }
    internal sealed class DreamArenaGrass : MonoBehaviour
    {
        private Matrix4x4[] instances;
        private Mesh mesh;
        private Material material;
        internal void Prepare(DreamFloorLayout layout, DreamArenaTerrain terrain, DreamArenaCatalog catalog)
        {
            mesh = catalog.GrassMesh; material = catalog.GrassMaterial;
            var random = new DreamRandom(unchecked((ulong)(uint)layout.seed ^ ((ulong)(uint)layout.floor << 32) ^ 0xCA65C0A2UL));
            var points = new List<Matrix4x4>();
            for (int i = 0; i < 900 && points.Count < 600; i++)
            {
                float x = random.Next(10000) / 100f - 50, z = random.Next(10000) / 100f - 50;
                if (Math.Abs(x) < 3 || layout.arena.markers.Any(m => DreamArenaPlanner.Distance(m.position, DreamFloorPlanner.P(x, 0, z)) < m.radius + 1)) continue;
                var position = transform.TransformPoint(new Vector3(x, terrain.Height(x, z), z));
                points.Add(Matrix4x4.TRS(position, Quaternion.Euler(0, random.Next(360), 0), catalog.GrassScale * (.7f + random.Next(60) / 100f)));
            }
            instances = points.ToArray();
        }
        private void LateUpdate()
        {
            if (instances == null || instances.Length == 0 || !mesh || !material) return;
            Graphics.DrawMeshInstanced(mesh, 0, material, instances, instances.Length, null, ShadowCastingMode.Off, true,
                gameObject.layer, Utils.GetMainCamera(), LightProbeUsage.Off);
        }
    }
}
