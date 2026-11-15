using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    // A render-only projection: ItemDrop/Trader/AI/ZNetView are never instantiated.
    internal static class DreamContentVisual
    {
        internal static GameObject Project(Transform source, Transform parent, bool copyAnimator = true)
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
            foreach (var skin in source.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!map.TryGetValue(skin.transform, out var target)) continue;
                var clone = target.gameObject.AddComponent<SkinnedMeshRenderer>();
                clone.sharedMesh = skin.sharedMesh; clone.sharedMaterials = skin.sharedMaterials;
                clone.bones = skin.bones.Select(b => b && map.TryGetValue(b, out var bone) ? bone : null).ToArray();
                clone.rootBone = skin.rootBone && map.TryGetValue(skin.rootBone, out var rootBone) ? rootBone : null;
                clone.localBounds = skin.localBounds;
            }
            foreach (var animator in copyAnimator ? source.GetComponentsInChildren<Animator>() : Array.Empty<Animator>())
            {
                if (!map.TryGetValue(animator.transform, out var target)) continue;
                var clone = target.gameObject.AddComponent<Animator>();
                clone.avatar = animator.avatar; clone.runtimeAnimatorController = animator.runtimeAnimatorController;
                clone.applyRootMotion = false;
                // Sample the vanilla default pose once. Source animation-event
                // receivers and audio are absent; no idle event loop is retained.
                clone.Rebind(); clone.Update(0); clone.enabled = false;
            }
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
        private string visualState;
        private float next;
        private GameObject visuals;
        private GameObject encounterRoot;
        private DreamEncounter encounterState;
        private DreamMerchantDisplay merchant;
        private string identity;
        internal DreamCampfire Campfire { get; private set; }
        private void Awake() => room = GetComponent<DreamRoom>();
        private void Update()
        {
            if (!room || !room.Ready || ZNet.instance && ZNet.instance.IsDedicated() || Time.realtimeSinceStartup < next) return;
            next = Time.realtimeSinceStartup + .2f;
            var currentIdentity = room.Data.GetString(DreamFloorManager.RunTag, "") + ":"
                + room.Data.GetInt(DreamFloorManager.FloorTag, 0) + ":" + room.Data.GetInt(DreamFloorManager.RevisionTag, 0);
            if (identity != currentIdentity) { Clear(); encoded = null; identity = currentIdentity; }
            string value = room.Data.GetString(SorceryZdoKeys.Dream.Content, "");
            if (value == encoded) return;
            encoded = value;
            if (value.Length == 0)
            { Clear(); return; }
            try
            {
                var content = DreamCodec.Decode<DreamFloorContent>(value); DreamFloorContent.Validate(content, room.Layout);
                if (!content.placed) throw new InvalidOperationException("Unplaced dream content published.");
                var finds = DreamFloorContent.AllFinds(content).Where(f => !f.taken).ToArray();
                var state = string.Join(",", finds.Select(f => f.id));
                if (state != visualState)
                {
                    visualState = state;
                    if (visuals) { visuals.SetActive(false); Destroy(visuals); }
                    visuals = new GameObject("Dream floor finds"); visuals.transform.SetParent(transform, false);
                    foreach (var find in finds)
                    {
                        var item = ObjectDB.instance.GetItemPrefab(find.prefab);
                        if (!item || !item.GetComponent<ItemDrop>()) throw new InvalidOperationException("Dream item unavailable: " + find.prefab);
                        // Authored loot can share the arrival footprint. Keep its pickup
                        // collider targetable without blocking the player or entry safety.
                        var anchor = new GameObject(find.id); anchor.layer = LayerMask.NameToLayer("piece_nonsolid");
                        anchor.transform.SetParent(visuals.transform, false); anchor.transform.localPosition = find.position;
                        anchor.transform.localRotation = Quaternion.Euler(0, find.yaw, 0);
                        var attach = item.transform.Find("attach");
                        var visual = DreamContentVisual.Project(attach ? attach : item.transform, anchor.transform);
                        DreamContentVisual.Fit(visual, .65f);
                        var hit = anchor.AddComponent<SphereCollider>(); hit.radius = .3f; hit.center = Vector3.up * .32f;
                        anchor.AddComponent<DreamFindInteraction>().Initialize(room, find, item.GetComponent<ItemDrop>().m_itemData.m_shared.m_name);
                    }
                }
                if (!DreamMerchantPresentation.SameEncounter(encounterState, content.encounter))
                {
                    if (encounterRoot) { encounterRoot.SetActive(false); Destroy(encounterRoot); }
                    merchant = null; Campfire = null;
                    encounterRoot = new GameObject("Dream floor encounter"); encounterRoot.transform.SetParent(transform, false);
                    if (content.encounter != null) CreateEncounter(content.encounter);
                }
                encounterState = content.encounter;
                if (merchant) merchant.Sync(content.encounter.offers);
            }
            catch (Exception error)
            { Clear(); Debug.LogError("[DreamLoot] Content projection failed: " + error); }
        }
        private void Clear()
        {
            if (visuals) { visuals.SetActive(false); Destroy(visuals); }
            if (encounterRoot) { encounterRoot.SetActive(false); Destroy(encounterRoot); }
            visuals = encounterRoot = null; visualState = null; encounterState = null; merchant = null; Campfire = null;
        }
        private void OnDisable() { Clear(); encoded = identity = null; }
        private void CreateEncounter(DreamEncounter npc)
        {
            if (npc.kind == DreamEncounterKind.Campfire)
            { Campfire = DreamCampfire.Create(encounterRoot.transform, npc); return; }
            var anchor = new GameObject(npc.kind == DreamEncounterKind.Merchant ? "DreamMerchant" : "DreamCraftsman");
            anchor.layer = LayerMask.NameToLayer("piece"); anchor.transform.SetParent(encounterRoot.transform, false);
            anchor.transform.localPosition = npc.position;
            anchor.transform.localRotation = Quaternion.Euler(0, npc.yaw, 0);
            DreamNpcVisual.Create(npc.kind, anchor.transform);
            DreamEncounterInteraction interaction = npc.kind == DreamEncounterKind.Merchant
                ? (DreamEncounterInteraction)anchor.AddComponent<DreamMerchant>() : anchor.AddComponent<DreamCraftsman>();
            interaction.Initialize(room, DreamNpcVisual.NameToken(npc.kind));
            if (npc.kind == DreamEncounterKind.Merchant)
            { merchant = anchor.AddComponent<DreamMerchantDisplay>(); merchant.Initialize(room, npc); }
        }
    }
    public sealed class DreamFindInteraction : MonoBehaviour, Hoverable, Interactable
    {
        private DreamRoom room;
        private DreamFind find;
        private string itemName;
        internal void Initialize(DreamRoom source, DreamFind data, string name)
        { room = source; find = data; itemName = name; DreamMarkerEffects.Attach(transform, false); }
        public float GetHoverOffset() => 0;
        public string GetHoverName() => global::Localization.instance.Localize(itemName);
        public string GetHoverText()
        {
            var duplicate = Player.m_localPlayer && DreamContentTransactions.Gear(find)
                ? DreamContentTransactions.Duplicate(Player.m_localPlayer.GetInventory(), find.prefab) : null;
            string action = duplicate == null ? "$inventory_pickup" : DreamUpgradeRules.CanUpgrade(duplicate, DreamRunManager.Current?.RunId)
                && duplicate.m_quality < duplicate.m_shared.m_maxQuality
                ? Localization.SorceryLocalizationKeys.Dreams.UpgradeFind
                : DreamContentTransactions.CanImproveDuplicate(duplicate, DreamRunManager.Current?.RunId)
                    ? Localization.SorceryLocalizationKeys.Dreams.RepairFind : Localization.SorceryLocalizationKeys.Dreams.SellOnly;
            string text = GetHoverName() + (find.amount > 1 ? " x" + find.amount : "") + "\n" + DreamInteractionPrompt.Action(action);
            int price = DreamContentTransactions.Sale(find);
            if (price > 0) text += "\n" + global::Localization.instance.Localize("[<color=yellow><b>Shift + $KEY_Use</b></color>] ")
                + Localization.SorceryLocalization.Format(Localization.SorceryLocalizationKeys.Dreams.SellFind, price);
            return text;
        }
        public bool Interact(Humanoid user, bool hold, bool alt)
        {
            var manager = DreamRunManager.Current;
            if (hold || user != Player.m_localPlayer || !manager || !manager.CanUseContent
                || room.Data.GetString(DreamFloorManager.RunTag, "") != manager.RunId
                || room.Data.GetInt(DreamFloorManager.RevisionTag, 0) != manager.Revision) return false;
            // Native alt is AltPlace/JoyAltKeys (rebindable), not a Shift contract.
            bool shift = UnityInput.Current.GetKey(KeyCode.LeftShift) || UnityInput.Current.GetKey(KeyCode.RightShift);
            manager.UseContent(shift && DreamContentTransactions.Sale(find) > 0 ? "sell" : "loot", find.id); return true;
        }
        public bool UseItem(Humanoid user, ItemDrop.ItemData item) => false;
    }
    public abstract class DreamEncounterInteraction : MonoBehaviour, Hoverable, Interactable
    {
        private DreamRoom room;
        private string npcName;
        internal void Initialize(DreamRoom source, string name) { room = source; npcName = name; }
        public float GetHoverOffset() => 0;
        public string GetHoverName() => global::Localization.instance.Localize(npcName);
        public virtual string GetHoverText() => GetHoverName() + "\n" + DreamInteractionPrompt.Action("$raven_interact");
        public virtual bool Interact(Humanoid user, bool hold, bool alt) => !hold && user == Player.m_localPlayer && DreamEncounterUI.Open(room);
        public bool UseItem(Humanoid user, ItemDrop.ItemData item) => false;
    }
    public sealed class DreamMerchant : DreamEncounterInteraction
    {
        public override string GetHoverText() => GetHoverName() + "\n" + global::Localization.instance.Localize(Localization.SorceryLocalizationKeys.Dreams.MerchantBrowse);
        public override bool Interact(Humanoid user, bool hold, bool alt) => false;
    }
    public sealed class DreamCraftsman : DreamEncounterInteraction { }
}
