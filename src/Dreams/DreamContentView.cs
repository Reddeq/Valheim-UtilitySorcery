using System;
using System.Collections.Generic;
using System.Linq;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    // A render-only projection: ItemDrop/Trader/AI/ZNetView are never instantiated.
    internal static class DreamContentVisual
    {
        internal static GameObject Project(Transform source, Transform parent)
        {
            var map = new Dictionary<Transform, Transform>();
            GameObject Copy(Transform node, Transform into)
            {
                var result = new GameObject(node.name); result.transform.SetParent(into, false);
                result.transform.localPosition = node.localPosition; result.transform.localRotation = node.localRotation;
                result.transform.localScale = node.localScale; map[node] = result.transform;
                var mesh = node.GetComponent<MeshFilter>(); var renderer = node.GetComponent<MeshRenderer>();
                if (mesh && renderer)
                {
                    result.AddComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
                    result.AddComponent<MeshRenderer>().sharedMaterials = renderer.sharedMaterials;
                }
                foreach (Transform child in node) if (child.gameObject.activeSelf) Copy(child, result.transform);
                return result;
            }
            var root = Copy(source, parent); root.transform.localPosition = Vector3.zero;
            return root;
        }
        internal static void Fit(GameObject visual, float maximumSize)
        {
            var renderers = visual.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) throw new InvalidOperationException("Dream content has no vanilla renderers.");
            var bounds = renderers[0].bounds; foreach (var renderer in renderers.Skip(1)) bounds.Encapsulate(renderer.bounds);
            float size = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
            if (size > maximumSize) visual.transform.localScale *= maximumSize / size;
            bounds = renderers[0].bounds; foreach (var renderer in renderers.Skip(1)) bounds.Encapsulate(renderer.bounds);
            var pivot = visual.transform.parent.position;
            visual.transform.position += new Vector3(pivot.x - bounds.center.x, pivot.y - bounds.min.y + .03f, pivot.z - bounds.center.z);
        }
    }
    internal sealed class DreamContentView : MonoBehaviour
    {
        private DreamRoom room;
        private string encoded;
        private float next;
        private GameObject visuals;
        private void Awake() => room = GetComponent<DreamRoom>();
        private void Update()
        {
            if (!room || !room.Ready || Time.realtimeSinceStartup < next) return;
            next = Time.realtimeSinceStartup + .2f;
            string value = room.Data.GetString(SorceryZdoKeys.Dream.Content, "");
            if (value == encoded) return;
            encoded = value;
            if (visuals) { visuals.SetActive(false); Destroy(visuals); }
            if (value.Length == 0) return;
            try
            {
                var content = DreamCodec.Decode<DreamFloorContent>(value); DreamFloorContent.Validate(content, room.Layout);
                if (!content.placed) throw new InvalidOperationException("Unplaced dream content published.");
                visuals = new GameObject("Dream floor finds"); visuals.transform.SetParent(transform, false);
                foreach (var find in content.finds.Where(f => !f.taken))
                {
                    var item = ObjectDB.instance.GetItemPrefab(find.prefab);
                    if (!item || !item.GetComponent<ItemDrop>()) throw new InvalidOperationException("Dream item unavailable: " + find.prefab);
                    var anchor = new GameObject(find.id); anchor.layer = LayerMask.NameToLayer("piece");
                    anchor.transform.SetParent(visuals.transform, false); anchor.transform.localPosition = find.position;
                    var attach = item.transform.Find("attach");
                    var visual = DreamContentVisual.Project(attach ? attach : item.transform, anchor.transform);
                    DreamContentVisual.Fit(visual, .65f);
                    var hit = anchor.AddComponent<SphereCollider>(); hit.radius = .3f; hit.center = Vector3.up * .32f;
                    anchor.AddComponent<DreamFindInteraction>().Initialize(room, find, item.GetComponent<ItemDrop>().m_itemData.m_shared.m_name);
                }
            }
            catch (Exception error)
            { if (visuals) { visuals.SetActive(false); Destroy(visuals); } Debug.LogError("[DreamLoot] Content projection failed: " + error); }
        }
    }
    public sealed class DreamFindInteraction : MonoBehaviour, Hoverable, Interactable
    {
        private DreamRoom room;
        private DreamFind find;
        private string itemName;
        internal void Initialize(DreamRoom source, DreamFind data, string name) { room = source; find = data; itemName = name; }
        public float GetHoverOffset() => 0;
        public string GetHoverName() => global::Localization.instance.Localize(itemName);
        public string GetHoverText() => GetHoverName() + (find.amount > 1 ? " x" + find.amount : "") + "\n" + DreamInteractionPrompt.Action("$inventory_pickup");
        public bool Interact(Humanoid user, bool hold, bool alt)
        {
            var manager = DreamRunManager.Current;
            if (hold || user != Player.m_localPlayer || !manager || !manager.CanUseContent
                || room.Data.GetString(DreamFloorManager.RunTag, "") != manager.RunId
                || room.Data.GetInt(DreamFloorManager.RevisionTag, 0) != manager.Revision) return false;
            manager.UseContent("loot", find.id); return true;
        }
        public bool UseItem(Humanoid user, ItemDrop.ItemData item) => false;
    }
}
