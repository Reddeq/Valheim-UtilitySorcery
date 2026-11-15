using System;
using ReddeqsUtilitySorcery.Localization;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal sealed class DreamMerchantOffer : MonoBehaviour, Hoverable, Interactable
    {
        internal DreamOffer Data { get; private set; }
        private readonly DreamMerchantOfferState state = new DreamMerchantOfferState();
        private DreamMerchantDisplay display;
        private Transform motion;
        private SphereCollider target;
        private ItemDrop.ItemData prototype;
        private SpriteRenderer icon;
        private Renderer[] renderers;
        private MaterialPropertyBlock[] normal, highlighted;
        private Mesh ownedMesh;
        private Material ownedMaterial;
        private DreamMerchantCellVisual.View cellVisual;
        private int index;
        private bool hovered;
        private float hover, confirmedAt, spawnedAt;
        internal void Initialize(DreamMerchantDisplay owner, DreamOffer offer, int cell, float size)
        {
            display = owner; Data = offer; index = cell;
            spawnedAt = Time.realtimeSinceStartup;
            target = gameObject.AddComponent<SphereCollider>(); target.radius = DreamMerchantPresentation.HitRadius;
            motion = new GameObject("Offer motion").transform; motion.SetParent(transform, false);
            var prefab = ObjectDB.instance ? ObjectDB.instance.GetItemPrefab(offer.prefab) : null;
            var drop = prefab ? prefab.GetComponent<ItemDrop>() : null; prototype = drop ? drop.m_itemData : null;
            var visual = DreamMerchantItemVisual.Create(prefab, motion, size, offer.prefab, out ownedMesh, out ownedMaterial);
            cellVisual = owner.CreateCell(transform);
            icon = visual.GetComponent<SpriteRenderer>();
            renderers = visual.GetComponentsInChildren<Renderer>();
            normal = new MaterialPropertyBlock[renderers.Length]; highlighted = new MaterialPropertyBlock[renderers.Length];
            for (int i = 0; i < renderers.Length; i++)
            {
                normal[i] = new MaterialPropertyBlock(); highlighted[i] = new MaterialPropertyBlock();
                renderers[i].GetPropertyBlock(normal[i]); renderers[i].GetPropertyBlock(highlighted[i]);
                var material = renderers[i].sharedMaterial;
                var color = material && material.HasProperty("_Color") ? material.GetColor("_Color") : Color.white;
                highlighted[i].SetColor("_Color", new Color(color.r * 1.2f, color.g * 1.2f, color.b * 1.2f, color.a));
            }
        }
        internal void Publish(DreamOffer offer, int cell)
        {
            Data = offer; index = cell; state.Publish(offer.sold);
            target.enabled = state.CanInteract;
            if (state.HideQuietly) gameObject.SetActive(false);
        }
        internal void Tick(bool available, bool selected)
        {
            state.Release(available); target.enabled = state.CanInteract;
            if (state.HideQuietly) { gameObject.SetActive(false); return; }
            bool nextHover = selected && state.CanInteract;
            if (nextHover == hovered) return;
            hovered = nextHover;
            for (int i = 0; i < renderers.Length; i++)
                if (renderers[i]) renderers[i].SetPropertyBlock(hovered ? highlighted[i] : normal[i]);
        }
        internal bool Confirm()
        {
            if (!state.Confirm()) return false;
            target.enabled = false; confirmedAt = Time.realtimeSinceStartup; return true;
        }
        private void LateUpdate()
        {
            if (!motion) return;
            float time = Time.realtimeSinceStartup;
            hover = Mathf.MoveTowards(hover, hovered ? .06f : 0, Time.unscaledDeltaTime * .4f);
            float fade = state.Confirmed ? DreamMerchantPresentation.Fade(time - confirmedAt) : 0;
            cellVisual?.Apply(display.ViewCamera, hover / .06f, fade);
            motion.localPosition = Vector3.up * (DreamMerchantPresentation.Bob(time - spawnedAt, index) + hover + fade * .12f);
            motion.localRotation = Quaternion.Euler(0, DreamMerchantPresentation.Angle(time - spawnedAt, index), 0);
            motion.localScale = Vector3.one * (1 - fade);
            if (icon && display.ViewCamera)
            {
                icon.transform.rotation = display.ViewCamera.transform.rotation;
                icon.transform.position = motion.position - icon.transform.TransformVector(icon.sprite.bounds.center);
            }
            if (state.Confirmed && fade >= 1) gameObject.SetActive(false);
        }
        private string Availability(out DreamRunManager manager, out string action)
        {
            manager = null; action = SorceryLocalizationKeys.Dreams.MerchantBuy;
            if (!isActiveAndEnabled) return SorceryLocalizationKeys.Dreams.MerchantUnavailable;
            if (state.Sold) return SorceryLocalizationKeys.Dreams.MerchantSold;
            if (!state.CanInteract) return SorceryLocalizationKeys.Dreams.MerchantBusy;
            if (!display || !display.Context(out manager, out var run, out var inventory) || prototype?.m_shared == null)
                return SorceryLocalizationKeys.Dreams.MerchantUnavailable;
            var canonical = run.content.encounter.offers.Find(o => o.id == Data.id);
            if (!DreamMerchantPresentation.SameOffer(Data, canonical) || canonical.sold)
                return SorceryLocalizationKeys.Dreams.MerchantUnavailable;
            var duplicate = DreamContentTransactions.Duplicate(inventory, Data.prefab);
            if (!DreamUpgradeRules.Maintainable(duplicate, run.id)) duplicate = null;
            if (duplicate != null)
            {
                action = duplicate.m_quality < duplicate.m_shared.m_maxQuality
                    ? SorceryLocalizationKeys.Dreams.UpgradeFind : SorceryLocalizationKeys.Dreams.RepairFind;
                if (!DreamContentTransactions.CanImproveDuplicate(duplicate, run.id)) return SorceryLocalizationKeys.Dreams.MerchantNoChange;
            }
            if (DreamContentTransactions.Coins(inventory) < Data.price) return SorceryLocalizationKeys.Dreams.MerchantNoCoins;
            if (duplicate == null && !inventory.CanAddItem(prototype, Data.amount)) return SorceryLocalizationKeys.Dreams.MerchantFull;
            return null;
        }
        public float GetHoverOffset() => 0;
        public string GetHoverName() => global::Localization.instance.Localize(prototype?.m_shared?.m_name ?? Data.prefab);
        public string GetHoverText()
        {
            var text = GetHoverName() + " x" + Data.amount + "\n" + SorceryLocalization.Format(SorceryLocalizationKeys.Dreams.MerchantPrice, Data.price);
            var reason = Availability(out _, out var action);
            return text + "\n" + (reason == null ? DreamInteractionPrompt.Action(action) : global::Localization.instance.Localize(reason));
        }
        public bool Interact(Humanoid user, bool hold, bool alt)
        {
            if (hold || user != Player.m_localPlayer || Availability(out var manager, out _) != null || !state.Begin()) return false;
            target.enabled = false;
            try { manager.UseContent("buy", Data.id); }
            catch (Exception error) { Debug.LogError("[DreamMerchant] Purchase request failed: " + error); }
            finally { if (manager && manager.CanUseContent) state.Release(true); }
            return true;
        }
        public bool UseItem(Humanoid user, ItemDrop.ItemData item) => false;
        private void OnDestroy()
        {
            if (ownedMesh) Destroy(ownedMesh);
            if (ownedMaterial) Destroy(ownedMaterial);
        }
    }
}
