using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Jotunn.Managers;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.UI;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal sealed class DreamMerchantDisplay : MonoBehaviour
    {
        // Read native/custom GUI gates without InputManager.TakeInput, which may
        // consume other bindings. Hover queries must never consume the player's E.
        private static readonly Func<Player, bool> NativeInput = (Func<Player, bool>)Delegate.CreateDelegate(
            typeof(Func<Player, bool>), AccessTools.Method(typeof(Player), "TakeInput", Type.EmptyTypes));
        private static readonly Func<bool> CustomInputBlocked = (Func<bool>)Delegate.CreateDelegate(
            typeof(Func<bool>), AccessTools.Method(typeof(GUIManager), "IsInputBlocked", Type.EmptyTypes));
        private static readonly Dictionary<(string, int, int), DreamMerchantDisplay> Active = new Dictionary<(string, int, int), DreamMerchantDisplay>();
        private readonly Dictionary<string, DreamMerchantOffer> slots = new Dictionary<string, DreamMerchantOffer>();
        private DreamRoom room;
        private DreamEncounter encounter;
        private string runId;
        private int floor, revision, side = 1;
        private bool compact, soundFailed;
        private float bodyRadius;
        private AudioSource sound;
        private DreamMerchantCellVisual cells;
        internal Camera ViewCamera { get; private set; }
        internal void Initialize(DreamRoom source, DreamEncounter npc)
        {
            if (ZNet.instance && ZNet.instance.IsDedicated()) return;
            room = source; encounter = npc;
            runId = source.Data.GetString(DreamFloorManager.RunTag, "");
            floor = source.Data.GetInt(DreamFloorManager.FloorTag, 0); revision = source.Data.GetInt(DreamFloorManager.RevisionTag, 0);
            var body = GetComponent<CapsuleCollider>(); bodyRadius = body ? body.radius : .4f;
            ViewCamera = Utils.GetMainCamera();
            ChoosePosition();
            try { cells = new DreamMerchantCellVisual(DreamMerchantPresentation.Spacing(compact)); }
            catch (Exception error) { Debug.LogWarning("[DreamMerchant] Decorative cells unavailable: " + error); }
            Register(); Sync(npc.offers);
        }
        internal DreamMerchantCellVisual.View CreateCell(Transform anchor) => cells?.Create(anchor);
        internal void Sync(List<DreamOffer> offers)
        {
            if (!room || offers == null || offers.Count > DreamEncounter.MaximumOffers) return;
            foreach (var pair in slots.ToArray())
                if (!offers.Any(o => o.id == pair.Key)) { Remove(pair.Value); slots.Remove(pair.Key); }
            for (int i = 0; i < offers.Count; i++)
            {
                var offer = offers[i]; slots.TryGetValue(offer.id, out var slot);
                if (slot && !DreamMerchantPresentation.SameOffer(slot.Data, offer))
                { Remove(slot); slots.Remove(offer.id); slot = null; }
                if (!slot)
                {
                    if (offer.sold) continue; // Loading an old sold offer produces neither visual nor success cue.
                    var anchor = new GameObject("Dream merchant " + offer.id);
                    anchor.layer = LayerMask.NameToLayer("piece_nonsolid"); anchor.transform.SetParent(transform, false);
                    slot = anchor.AddComponent<DreamMerchantOffer>(); slots[offer.id] = slot;
                    slot.Initialize(this, offer, i, DreamMerchantPresentation.Size(compact));
                }
                slot.transform.localPosition = DreamMerchantPresentation.Cell(i, side, compact, bodyRadius);
                slot.Publish(offer, i);
            }
        }
        internal bool Context(out DreamRunManager manager, out DreamRun run, out Inventory inventory)
        {
            manager = DreamRunManager.Current; run = manager?.DisplayRun; inventory = null;
            var player = Player.m_localPlayer;
            if (!isActiveAndEnabled || !room || !room.Ready || !room.isActiveAndEnabled || !manager || !manager.CanUseContent
                || !PlayerAuthority.IsLocalOwner(player) || player.IsDead() || player.GetHealth() <= 0 || player.IsTeleporting()
                || player.InCutscene() || player.IsAttached() || !Hud.instance || !NativeInput(player) || CustomInputBlocked()
                || SorceryUI.GameplayBlocked || player.InPlaceMode() || Hud.IsPieceSelectionVisible() || Hud.InRadial()
                || run?.content?.encounter?.kind != DreamEncounterKind.Merchant
                || run.id != runId || run.floor != floor || run.revision != revision
                || room.Data.GetString(DreamFloorManager.RunTag, "") != runId
                || room.Data.GetInt(DreamFloorManager.FloorTag, 0) != floor || room.Data.GetInt(DreamFloorManager.RevisionTag, 0) != revision
                || !DreamContentTransactions.Near(run, encounter.position, player.transform.position)) return false;
            inventory = player.GetInventory(); return true;
        }
        private void Update()
        {
            if (!ViewCamera) ViewCamera = Utils.GetMainCamera();
            bool available = Context(out _, out _, out _);
            var player = Player.m_localPlayer; var hover = available && player ? player.GetHoverObject() : null;
            foreach (var slot in slots.Values)
                if (slot) slot.Tick(available, hover == slot.gameObject);
        }
        internal static void ConfirmPurchase(DreamRun before, DreamRun after, string request, string offer)
        {
            if (!DreamMerchantPresentation.Receipt(before, after, request, offer)
                || !Active.TryGetValue((after.id, after.floor, after.revision), out var display) || !display
                || !display.room || !display.room.Ready
                || display.room.Data.GetString(DreamFloorManager.RunTag, "") != after.id
                || display.room.Data.GetInt(DreamFloorManager.FloorTag, 0) != after.floor
                || display.room.Data.GetInt(DreamFloorManager.RevisionTag, 0) != after.revision
                || !display.slots.TryGetValue(offer, out var slot) || !slot
                || !DreamMerchantPresentation.SameOffer(slot.Data, after.content.encounter.offers.Find(o => o.id == offer))
                || !slot.Confirm()) return;
            display.PlayConfirmation();
        }
        private void ChoosePosition()
        {
            // Try both sides and a lower compact grid against actual room colliders.
            // This runs once, never during item animation or hover queries.
            var overlaps = new Collider[32]; int best = int.MaxValue;
            foreach (bool small in new[] { false, true }) foreach (int direction in new[] { 1, -1 })
            {
                var center = (Vector3)DreamMerchantPresentation.Cell(4, direction, small, bodyRadius);
                float extent = DreamMerchantPresentation.Spacing(small) + DreamMerchantPresentation.Size(small) / 2 + .12f;
                int count = Physics.OverlapBoxNonAlloc(transform.TransformPoint(center), new Vector3(extent, extent, .3f), overlaps,
                    transform.rotation, LayerMask.GetMask("piece", "terrain", "static_solid", "Default", "Default_small"), QueryTriggerInteraction.Ignore);
                int blocked = count == overlaps.Length ? count : 0;
                for (int i = 0; i < count; i++)
                    if (overlaps[i] && !overlaps[i].transform.IsChildOf(transform) && !overlaps[i].attachedRigidbody) blocked++;
                if (blocked < best) { best = blocked; compact = small; side = direction; }
                if (blocked == 0) return;
            }
            Debug.LogWarning("[DreamMerchant] No fully clear side for display; using the least obstructed grid. marker=" + encounter.marker);
        }
        private void PlayConfirmation()
        {
            if (soundFailed) return;
            try
            {
                var prefab = ZNetScene.instance ? ZNetScene.instance.GetPrefab("sfx_pickable_pick") : null;
                var sfx = prefab ? prefab.GetComponent<ZSFX>() : null;
                var clip = sfx ? sfx.m_audioClips.FirstOrDefault(c => c) : null;
                if (!clip) throw new InvalidOperationException("Native purchase confirmation clip unavailable.");
                if (!sound) { sound = gameObject.AddComponent<AudioSource>(); sound.playOnAwake = false; sound.loop = false; sound.spatialBlend = 0; }
                sound.PlayOneShot(clip, .25f * Mathf.Sqrt(AudioMan.GetSFXVolume()));
            }
            catch (Exception error) { soundFailed = true; Debug.LogWarning("[DreamMerchant] Confirmation sound unavailable: " + error); }
        }
        private static void Remove(DreamMerchantOffer slot)
        { if (slot) { slot.gameObject.SetActive(false); Destroy(slot.gameObject); } }
        private void Register() { if (runId != null) Active[(runId, floor, revision)] = this; }
        private void OnEnable() => Register();
        private void OnDisable()
        {
            if (runId != null && Active.TryGetValue((runId, floor, revision), out var value) && ReferenceEquals(value, this))
                Active.Remove((runId, floor, revision));
        }
        private void OnDestroy() { cells?.Dispose(); cells = null; }
    }
}
