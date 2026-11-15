using System;
using System.IO;
using System.Runtime.CompilerServices;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal enum DreamItemOrigin { Ordinary, Current, Other, Invalid, Pending }

    // Runtime evidence is deliberately separate from the serialized, client-owned
    // RunId string. Only verified sources and accepted snapshots establish it.
    internal static class DreamItemProvenance
    {
        private sealed class Evidence
        {
            internal string Run, Source;
            internal bool Special;
            internal bool Invalid;
            internal int Floor, Revision;
            internal DreamSpawnScope.Stamp SourceStamp;
        }
        private static readonly ConditionalWeakTable<ItemDrop.ItemData, Evidence> Items = new ConditionalWeakTable<ItemDrop.ItemData, Evidence>();
        internal static bool ValidRun(string run) => Guid.TryParseExact(run, "N", out _);
        internal static string KnownRun(ItemDrop.ItemData item) => item != null && Items.TryGetValue(item, out var proof) && !proof.Invalid ? proof.Run : null;
        internal static bool Special(ItemDrop.ItemData item) => item != null && Items.TryGetValue(item, out var proof) && proof.Special;
        internal static void Forget(ItemDrop.ItemData item) { if (item != null) Items.Remove(item); }
        internal static DreamItemOrigin Classify(ItemDrop.ItemData item, string run)
        {
            if (item?.m_customData == null) return DreamItemOrigin.Invalid;
            bool tagged = item.m_customData.TryGetValue(DreamItemBoundary.ItemTag, out var tag);
            bool known = Items.TryGetValue(item, out var proof);
            if (known && proof.Invalid) return DreamItemOrigin.Invalid;
            if (tagged && !ValidRun(tag) || known && tagged && tag != proof.Run) return DreamItemOrigin.Invalid;
            if (!known) return tagged ? DreamItemOrigin.Invalid : DreamItemOrigin.Ordinary;
            if (proof.Run != run) return DreamItemOrigin.Other;
            return tagged ? DreamItemOrigin.Current : DreamItemOrigin.Pending;
        }
        internal static bool CanEstablish(ItemDrop.ItemData item, string run)
            => item?.m_customData != null && ValidRun(run)
                && (!item.m_customData.TryGetValue(DreamItemBoundary.ItemTag, out var tag) || tag == run)
                && (!Items.TryGetValue(item, out var proof) || proof.Run == run);
        internal static string AdmissionFailure(ItemDrop.ItemData item, string run, bool fragment, int floor, int revision)
        {
            if (item == null) return "missing-item-data";
            if (item.m_customData == null) return "missing-item-metadata";
            var origin = Classify(item, run);
            if (string.IsNullOrEmpty(run)) return origin == DreamItemOrigin.Ordinary ? null : "dream-or-invalid-item-into-ordinary";
            if (origin == DreamItemOrigin.Invalid) return "unverified-or-conflicting-tag";
            if (origin == DreamItemOrigin.Other) return "different-run";
            if (origin == DreamItemOrigin.Ordinary) return "unverified-ordinary-item";
            if (fragment && !Special(item)) return "unconfirmed-fragment-source";
            return WorldMatches(item, floor, revision) ? null : "stale-floor-or-revision";
        }
        internal static bool Establish(ItemDrop.ItemData item, string run, string source, bool special = false)
        {
            if (!CanEstablish(item, run)) return false;
            if (!Items.TryGetValue(item, out var proof))
            { proof = new Evidence { Run = run, Source = source, Special = special }; Items.Add(item, proof); }
            else if (special) { proof.Special = true; proof.Source = source; }
            return true;
        }
        internal static bool Complete(ItemDrop.ItemData item, string run)
        {
            var origin = Classify(item, run);
            if (origin != DreamItemOrigin.Current && origin != DreamItemOrigin.Pending) return false;
            item.m_customData[DreamItemBoundary.ItemTag] = run;
            return true;
        }
        internal static bool EstablishWorld(ItemDrop.ItemData item, string run, int floor, int revision)
        {
            if (floor <= 0 || revision <= 0 || !Establish(item, run, "network-object")) return false;
            var proof = Items.GetValue(item, _ => new Evidence());
            proof.Floor = floor; proof.Revision = revision; return true;
        }
        internal static bool EstablishWorld(ItemDrop.ItemData item, DreamSpawnScope.Stamp stamp)
        {
            if (!stamp.Valid || !EstablishWorld(item, stamp.Id, stamp.Floor, stamp.Revision)) return false;
            RememberSource(item, stamp); return true;
        }
        internal static void RememberSource(ItemDrop.ItemData item, DreamSpawnScope.Stamp stamp)
        {
            if (stamp.Valid && Items.TryGetValue(item, out var proof) && proof.Run == stamp.Id && WorldMatches(item, stamp.Floor, stamp.Revision))
                proof.SourceStamp = stamp;
        }
        internal static DreamSpawnScope.Stamp SourceStamp(ItemDrop.ItemData item)
            => item != null && Items.TryGetValue(item, out var proof) && !proof.Invalid ? proof.SourceStamp : default;
        internal static bool WorldMatches(ItemDrop.ItemData item, int floor, int revision)
            => !Items.TryGetValue(item, out var proof) || proof.Floor == 0 || proof.Floor == floor && proof.Revision == revision;
        internal static bool ObserveWorldRead(ItemDrop.ItemData item, string run, int floor, int revision, bool valid)
        {
            if (OrdinaryWorld(run, floor, revision))
            { Forget(item); return Classify(item, null) == DreamItemOrigin.Ordinary; }
            if (valid)
            {
                // This is a fresh native decode of the object's data, not a new
                // claim on an existing inventory reference. Discard stale reader evidence.
                if (KnownRun(item) != run) Forget(item);
                if (EstablishWorld(item, run, floor, revision) && Complete(item, run)) return true;
            }
            Forget(item);
            Items.Add(item, new Evidence { Source = "invalid-network-object", Invalid = true });
            return false;
        }
        internal static bool ObserveWorldRead(ItemDrop.ItemData item, DreamSpawnScope.Stamp stamp)
        {
            bool accepted = ObserveWorldRead(item, stamp.Id, stamp.Floor, stamp.Revision, stamp.Valid);
            if (accepted && stamp.Valid) RememberSource(item, stamp);
            return accepted;
        }
        internal static bool Copy(ItemDrop.ItemData source, ItemDrop.ItemData clone)
        {
            Items.Remove(clone);
            if (Items.TryGetValue(source, out var invalid) && invalid.Invalid)
            { Items.Add(clone, new Evidence { Source = invalid.Source, Invalid = true }); return false; }
            if (Items.TryGetValue(source, out var proof) && CanEstablish(clone, proof.Run)
                && (Classify(source, proof.Run) == DreamItemOrigin.Current || Classify(source, proof.Run) == DreamItemOrigin.Pending))
            {
                // A clone constructor may have provisional factory evidence. Keep
                // the stronger provenance of its actual source (e.g. fragments).
                Establish(clone, proof.Run, proof.Source, proof.Special);
                var copy = Items.GetValue(clone, _ => new Evidence()); copy.Floor = proof.Floor; copy.Revision = proof.Revision;
                copy.SourceStamp = proof.SourceStamp;
                return true;
            }
            return false;
        }
        internal static void AcceptSnapshot(Inventory inventory, string run)
        {
            if (!ValidRun(run)) throw Rejected(null, run, "snapshot", "invalid-run-identity");
            foreach (var item in inventory.GetAllItems())
                if (!CanEstablish(item, run)) throw Rejected(item, run, "snapshot", "conflicting-tag");
            foreach (var item in inventory.GetAllItems())
            {
                Establish(item, run, "accepted-snapshot", true); Complete(item, run);
                var proof = Items.GetValue(item, _ => new Evidence()); proof.Floor = proof.Revision = 0;
            }
        }
        internal static void ValidateInventory(Inventory inventory, string run, int floor = 0, int revision = 0, bool world = false)
        {
            if (!world && floor == 0)
            { var manager = DreamRunManager.Current; floor = manager ? manager.Floor : 0; revision = manager ? manager.Revision : 0; }
            // Check the entire candidate before completing any pending metadata.
            foreach (var item in inventory.GetAllItems())
            {
                var origin = Classify(item, run);
                if (origin != DreamItemOrigin.Current && origin != DreamItemOrigin.Pending)
                    throw Rejected(item, run, "capture", origin.ToString());
                if (!WorldMatches(item, floor, revision))
                    throw Rejected(item, run, "capture", "stale-world-source");
                if (item.m_dropPrefab && item.m_dropPrefab.name == DreamFragments.Prefab && !Special(item))
                    throw Rejected(item, run, "capture", "unconfirmed-fragments");
            }
            foreach (var item in inventory.GetAllItems())
            {
                Complete(item, run);
                var proof = Items.GetValue(item, _ => new Evidence());
                proof.Floor = world ? floor : 0; proof.Revision = world ? revision : 0;
            }
        }
        internal static InvalidDataException Rejected(ItemDrop.ItemData item, string run, string stage, string reason,
            int floor = 0, string prefab = null, string source = null, string operation = "inventory")
        {
            source = source ?? (item != null && Items.TryGetValue(item, out var proof) ? proof.Source : "unverified");
            prefab = prefab ?? (item?.m_dropPrefab ? item.m_dropPrefab.name : "<unresolved>");
            var manager = DreamRunManager.Current;
            return new InvalidDataException("[DreamItem] source=" + source + " prefab=" + prefab + " run=" + run
                + " floor=" + (floor > 0 ? floor : manager ? manager.Floor : 0) + " operation=" + operation + " stage=" + stage + " rejected=" + reason);
        }
        internal static bool SameWorld(string run, int floor, int revision, string other, int otherFloor, int otherRevision)
            => ValidRun(run) && run == other && floor > 0 && revision > 0 && floor == otherFloor && revision == otherRevision;
        internal static bool OrdinaryWorld(string run, int floor, int revision) => string.IsNullOrEmpty(run) && floor == 0 && revision == 0;
        internal static bool CanStamp(string id, int floor, int revision, string run, int expectedFloor, int expectedRevision)
            => ValidRun(run) && expectedFloor > 0 && expectedRevision > 0
                && (string.IsNullOrEmpty(id) && floor == 0 && revision == 0 || SameWorld(run, expectedFloor, expectedRevision, id, floor, revision));
    }
}
