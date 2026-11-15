using System;
using System.Linq;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal static class DreamMerchantItemVisual
    {
        internal static GameObject Create(GameObject prefab, Transform parent, float size, string name, out Mesh ownedMesh, out Material ownedMaterial)
        {
            ownedMesh = null; ownedMaterial = null;
            try
            {
                if (!prefab) throw new InvalidOperationException("Item prefab is unavailable.");
                var attach = prefab.transform.Find("attach");
                var visual = DreamContentVisual.Project(attach ? attach : prefab.transform, parent, false);
                var renderers = visual.GetComponentsInChildren<Renderer>();
                if (renderers.Length == 0 || visual.GetComponentsInChildren<SkinnedMeshRenderer>()
                    .Any(s => !s.sharedMesh || s.bones.Length == 0 || s.bones.Any(b => !b))) throw new InvalidOperationException("Item has no usable projected rig/renderers.");
                var before = Bounds(renderers);
                if (!((DreamPoint)before.size).Finite || !((DreamPoint)before.center).Finite || before.size.sqrMagnitude < .000001f)
                    throw new InvalidOperationException("Item has empty/nonfinite bounds.");
                DreamContentVisual.Fit(visual, size);
                // Fit handles nested renderers and nonstandard pivots. Center the
                // fitted item in its cell so its rotation stays around the object.
                visual.transform.position += parent.position - Bounds(renderers).center;
                return visual;
            }
            catch (Exception error)
            {
                foreach (Transform child in parent) { child.gameObject.SetActive(false); UnityEngine.Object.Destroy(child.gameObject); }
                Debug.LogWarning("[DreamMerchant] Using fallback for " + name + ": " + error);
            }
            var fallback = new GameObject("Item fallback"); fallback.transform.SetParent(parent, false);
            var drop = prefab ? prefab.GetComponent<ItemDrop>() : null;
            var icons = drop ? drop.m_itemData?.m_shared?.m_icons : null;
            var icon = icons != null ? icons.FirstOrDefault(sprite => sprite) : null;
            if (icon && icon.bounds.size.x > 0 && icon.bounds.size.y > 0)
            {
                var sprite = fallback.AddComponent<SpriteRenderer>(); sprite.sprite = icon;
                float scale = size / Mathf.Max(icon.bounds.size.x, icon.bounds.size.y);
                fallback.transform.localScale = Vector3.one * scale; fallback.transform.localPosition = -icon.bounds.center * scale;
            }
            else
            {
                // A small neutral marker is still visible/targetable if even an
                // optional mod item's icon is missing. No primitive collider is created.
                ownedMesh = new Mesh { name = "Dream merchant fallback" };
                float radius = size * .35f;
                ownedMesh.vertices = new[] { Vector3.up * radius, Vector3.down * radius, Vector3.right * radius,
                    Vector3.forward * radius, Vector3.left * radius, Vector3.back * radius };
                ownedMesh.triangles = new[] { 0, 3, 2, 0, 4, 3, 0, 5, 4, 0, 2, 5, 1, 2, 3, 1, 3, 4, 1, 4, 5, 1, 5, 2 };
                ownedMesh.RecalculateNormals(); ownedMesh.RecalculateBounds();
                ownedMaterial = new Material(Shader.Find("Unlit/Color") ?? Shader.Find("Standard")) { color = new Color(.75f, .8f, .9f) };
                fallback.AddComponent<MeshFilter>().sharedMesh = ownedMesh;
                fallback.AddComponent<MeshRenderer>().sharedMaterial = ownedMaterial;
            }
            return fallback;
        }
        private static Bounds Bounds(Renderer[] renderers)
        { var bounds = renderers[0].bounds; for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds); return bounds; }
    }
}
