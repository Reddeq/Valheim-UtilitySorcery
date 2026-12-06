using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Entanglement
{
    // One world-load index of persistent journals. Only affected object IDs
    // are revisited; never scan all ZDOs on every frame or recreate a missing
    // weapon from a prefab when its physical receipt cannot be proved.
    internal sealed class EntanglementWorldRecovery
    {
        private static readonly FieldInfo Objects = typeof(ZDOMan).GetField("m_objectsByID",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        internal static bool ContractAvailable => Objects?.FieldType == typeof(Dictionary<ZDOID, ZDO>);
        private readonly HashSet<ZDOID> pending = new HashSet<ZDOID>();
        private readonly HashSet<ZDOID> warned = new HashSet<ZDOID>();
        private ZNetScene world;
        private ZDOMan manager;
        private bool indexed;
        private float nextPoll;
        [ThreadStatic] private static ZDO claiming;

        internal static bool AuthorizedClaim(ZDO zdo, long peer) => ReferenceEquals(claiming, zdo)
            && ZNet.instance && ZNet.instance.IsServer() && peer == ZNet.GetUID()
            && zdo.GetOwner() == 0 && EntanglementWorldPairing.JournalLocked(zdo);

        private static bool Own(ZDO zdo)
        {
            if (zdo == null || !zdo.IsValid()) return false;
            if (zdo.IsOwner()) return true;
            if (zdo.GetOwner() != 0 || !EntanglementWorldPairing.JournalLocked(zdo)) return false;
            var previous = claiming; claiming = zdo;
            try { TelekinesisNetworkObject.SetOwner(zdo, ZNet.GetUID()); }
            finally { claiming = previous; }
            return zdo.IsOwner();
        }

        internal void Track(ZDOID id) { if (id != ZDOID.None) pending.Add(id); }

        internal void Tick(ManualLogSource log)
        {
            if (world != ZNetScene.instance || !ReferenceEquals(manager, ZDOMan.instance))
            {
                pending.Clear(); warned.Clear(); indexed = false; nextPoll = 0;
                world = ZNetScene.instance; manager = ZDOMan.instance;
            }
            if (!world || manager == null || !ZNet.instance || !ZNet.instance.IsServer()
                || Time.realtimeSinceStartup < nextPoll) return;
            nextPoll = Time.realtimeSinceStartup + 1f;
            if (!indexed)
            {
                if (!ContractAvailable || !(Objects.GetValue(manager) is Dictionary<ZDOID, ZDO> all))
                { indexed = true; log.LogWarning("[Entanglement] Recovery index unavailable; journals remain locked."); return; }
                foreach (var entry in all)
                    if (EntanglementWorldPairing.JournalLocked(entry.Value)) pending.Add(entry.Key);
                indexed = true;
                if (pending.Count > 0) log.LogInfo("[Entanglement] Found " + pending.Count + " persistent world journals.");
            }
            foreach (var id in new List<ZDOID>(pending))
            {
                var zdo = manager.GetZDO(id);
                if (zdo == null || !zdo.IsValid() || !EntanglementWorldPairing.JournalLocked(zdo))
                { pending.Remove(id); warned.Remove(id); continue; }
                // A just-completed transfer still owns its prepare marker.
                // Wait for that marker to expire or be released before recovery.
                if (EntanglementPrepareLease.Read(zdo, out _)) continue;
                try
                {
                    if (Recover(zdo))
                    {
                        pending.Remove(id); warned.Remove(id);
                        log.LogInfo("[Entanglement] Reconciled world journal " + id);
                    }
                    else if (warned.Add(id)) log.LogWarning("[Entanglement] World journal requires more evidence: " + id);
                }
                catch (Exception error)
                {
                    if (warned.Add(id)) log.LogError("[Entanglement] Recovery retained locked journal " + id + ": " + error);
                }
            }
        }

        private static string Marker(ZDO zdo) => zdo.GetString(SorceryZdoKeys.Entanglement.WorldCommitted, "");
        private static bool Spent(ZDO zdo) => zdo.GetBool(SorceryZdoKeys.Telekinesis.Spent, false);
        private static bool TryJournal(ZDO zdo, out EntanglementWorldJournal journal)
        {
            journal = default;
            return zdo != null && EntanglementWorldJournal.TryParse(
                zdo.GetString(SorceryZdoKeys.Entanglement.WorldJournal, ""), out journal);
        }

        private static ItemDrop.ItemData Read(ZDO zdo)
        {
            var prefab = TelekinesisNetworkObject.Prefab(zdo);
            if (!prefab || !EntanglementDebugOperations.AllowedPrefab(prefab.name)) return null;
            var data = TelekinesisNetworkObject.Item(zdo);
            if (data != null) data.m_dropPrefab = prefab;
            return data;
        }

        private static void Save(ZDO zdo, ItemDrop.ItemData data)
        {
            if (!zdo.IsOwner()) throw new InvalidOperationException("Recovery lost native ownership.");
            var obj = ZNetScene.instance.FindInstance(zdo.m_uid);
            var drop = obj ? obj.GetComponent<ItemDrop>() : null;
            if (obj && !drop) throw new InvalidOperationException("Journal no longer refers to an ItemDrop.");
            if (drop) drop.m_itemData = data;
            ItemDrop.SaveToZDO(data, zdo);
            ZDOMan.instance.ForceSendZDO(zdo.m_uid);
        }

        private static void Unlock(ZDO zdo)
        {
            if (!zdo.IsOwner()) throw new InvalidOperationException("Recovery lost ownership before unlock.");
            zdo.Set(SorceryZdoKeys.Entanglement.WorldJournal, "");
            zdo.Set(SorceryZdoKeys.Entanglement.WorldPayload, "");
            zdo.Set(SorceryZdoKeys.Entanglement.WorldPrepare, "");
            ZDOMan.instance.ForceSendZDO(zdo.m_uid);
        }

        private static void DestroySpent(ZDO zdo)
        {
            if (!zdo.IsOwner() || !Spent(zdo)) return;
            var obj = ZNetScene.instance.FindInstance(zdo.m_uid);
            if (obj)
            {
                if (!obj.GetComponent<ItemDrop>()) return;
                ZNetScene.instance.Destroy(obj);
            }
            else ZDOMan.instance.DestroyZDO(zdo);
        }

        private static bool Recover(ZDO zdo)
        {
            if (!TryJournal(zdo, out var journal) || journal.Other == zdo.m_uid) return false;
            var other = ZDOMan.instance.GetZDO(journal.Other);
            bool both = TryJournal(other, out var counterpart) && journal.Matches(zdo.m_uid, journal.Other, counterpart);
            if (!journal.First)
            {
                // A spent receipt is permanently non-pickable. If A has
                // already been unlocked or picked up, only cleanup remains.
                if (!both && Spent(zdo) && Own(zdo)) { DestroySpent(zdo); return true; }
                // Rollback receipt is set only after A was withdrawn and B
                // restored. It allows completion of a partially unlocked abort.
                if (!both && !Spent(zdo) && Marker(zdo) == EntanglementRecoveryRules.Ordinary
                    && Own(zdo) && EntanglementItemPreparation.IsOrdinaryWeapon(Read(zdo), EntanglementDebugOperations.AllowedPrefab))
                { Unlock(zdo); return true; }
                return false;
            }
            var raw = zdo.GetString(SorceryZdoKeys.Entanglement.WorldPayload, "");
            if (!EntanglementItemCodec.TryDecode(raw, out var pair) || !Own(zdo)) return false;
            var first = Read(zdo);
            if (first == null || first.m_stack != 1 || first.m_equipped || Spent(zdo)
                || first.m_dropPrefab.name != pair.ActivePrefab) return false;
            var exact = EntanglementItemPreparation.MatchesPairToken(first, raw);
            var ordinary = EntanglementItemPreparation.IsOrdinaryWeapon(first, EntanglementDebugOperations.AllowedPrefab);
            string marker = Marker(zdo);
            if (!both)
            {
                // Only an explicit finalized receipt permits a missing
                // counterpart. No missing weapon is ever manufactured.
                if (exact && marker == pair.Id && (other == null || Spent(other)))
                { Save(zdo, first); Unlock(zdo); return true; }
                if (ordinary && marker == EntanglementRecoveryRules.Ordinary)
                { Save(zdo, first); Unlock(zdo); return true; }
                return false;
            }
            if (EntanglementPrepareLease.Read(other, out _) || !Own(other)) return false;
            var second = Read(other);
            if (second == null) return false;
            var action = EntanglementRecoveryRules.Decide(true, ordinary, exact,
                EntanglementItemPreparation.MatchesOriginalReceipt(second, pair.Inactive), second.m_stack,
                Spent(other), marker == pair.Id, marker == EntanglementRecoveryRules.Ordinary);
            // Any unexpected nonempty committed identity is conflicting evidence.
            if (!string.IsNullOrEmpty(marker) && marker != pair.Id && marker != EntanglementRecoveryRules.Ordinary) return false;
            if (action == EntanglementRecoveryAction.CompletePair)
            {
                Save(zdo, first);
                zdo.Set(SorceryZdoKeys.Entanglement.WorldCommitted, pair.Id);
                other.Set(SorceryZdoKeys.Telekinesis.Spent, true);
                ZDOMan.instance.ForceSendZDO(other.m_uid);
                Unlock(zdo);
                DestroySpent(other);
                return true;
            }
            if (action == EntanglementRecoveryAction.RestoreOriginals)
            {
                Save(zdo, first); // no pair metadata can remain on A
                second.m_stack = 1;
                Save(other, second);
                zdo.Set(SorceryZdoKeys.Entanglement.WorldCommitted, EntanglementRecoveryRules.Ordinary);
                other.Set(SorceryZdoKeys.Entanglement.WorldCommitted, EntanglementRecoveryRules.Ordinary);
                ZDOMan.instance.ForceSendZDO(zdo.m_uid);
                ZDOMan.instance.ForceSendZDO(other.m_uid);
                Unlock(zdo); Unlock(other);
                return true;
            }
            return false;
        }
    }
}
