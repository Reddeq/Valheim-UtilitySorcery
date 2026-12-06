using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace ReddeqsUtilitySorcery.Abilities.Entanglement
{
    // Only the inactive form is serialized. The active form remains an ordinary
    // vanilla ItemData and is captured again from its current state at each switch.
    [DataContract]
    internal sealed class EntanglementForm
    {
        [DataMember(IsRequired = true)] internal string Prefab;
        [DataMember(IsRequired = true)] internal int Quality;
        [DataMember(IsRequired = true)] internal float Durability;
        [DataMember(IsRequired = true)] internal int Variant;
        [DataMember(IsRequired = true)] internal long CrafterId;
        [DataMember(IsRequired = true)] internal string CrafterName;
        [DataMember(EmitDefaultValue = false)] internal int? WorldLevel;
        [DataMember(IsRequired = true)] internal Dictionary<string, string> CustomData;
    }

    [DataContract]
    internal sealed class EntanglementPair
    {
        [DataMember(IsRequired = true)] internal int Version = 1;
        [DataMember(IsRequired = true)] internal string Id;
        [DataMember(IsRequired = true)] internal int Active;
        [DataMember(IsRequired = true)] internal string ActivePrefab;
        [DataMember(IsRequired = true)] internal EntanglementForm Inactive;
    }

    internal static class EntanglementItemCodec
    {
        internal const string Key = "reddeq.utilitysorcery.entanglement.v1";
        // Bound input before deserialization. Oversized or malformed metadata
        // is not silently discarded and never authorizes a new pairing.
        internal const int MaxPayload = 65536;
        private const int MaxCustomEntries = 256;

        internal static bool ValidForm(EntanglementForm form)
        {
            if (form == null || !ValidPrefab(form.Prefab) || form.Quality < 1
                || float.IsNaN(form.Durability) || float.IsInfinity(form.Durability)
                || form.Durability < 0 || form.Variant < 0 || form.CrafterName == null
                || form.CustomData == null || form.CustomData.Count > MaxCustomEntries
                || form.CustomData.ContainsKey(Key)) return false;
            long total = form.CrafterName.Length;
            foreach (var entry in form.CustomData)
            {
                if (entry.Key == null || entry.Value == null) return false;
                total += (long)entry.Key.Length + entry.Value.Length;
                if (total > MaxPayload) return false;
            }
            return total <= MaxPayload;
        }

        internal static bool Valid(EntanglementPair pair) =>
            pair != null && pair.Version == 1 && Guid.TryParseExact(pair.Id, "N", out var id)
            && id != Guid.Empty && (pair.Active == 0 || pair.Active == 1)
            && ValidPrefab(pair.ActivePrefab) && ValidForm(pair.Inactive);

        private static bool ValidPrefab(string name) =>
            !string.IsNullOrWhiteSpace(name) && name.Length <= 256;

        internal static bool TryEncode(EntanglementPair pair, out string payload)
        {
            payload = null;
            if (!Valid(pair)) return false;
            try
            {
                using (var stream = new MemoryStream())
                {
                    new DataContractJsonSerializer(typeof(EntanglementPair)).WriteObject(stream, pair);
                    if (stream.Length > MaxPayload) return false;
                    payload = Encoding.UTF8.GetString(stream.ToArray());
                    return true;
                }
            }
            catch (SerializationException) { return false; }
            catch (ArgumentException) { return false; }
        }

        internal static bool TryDecode(string payload, out EntanglementPair pair)
        {
            pair = null;
            if (string.IsNullOrEmpty(payload) || payload.Length > MaxPayload) return false;
            try
            {
                var bytes = Encoding.UTF8.GetBytes(payload);
                if (bytes.Length > MaxPayload) return false;
                using (var stream = new MemoryStream(bytes))
                {
                    var value = (EntanglementPair)new DataContractJsonSerializer(typeof(EntanglementPair)).ReadObject(stream);
                    if (!Valid(value)) return false;
                    pair = value;
                    return true;
                }
            }
            catch (SerializationException) { return false; }
            catch (System.Xml.XmlException) { return false; }
            catch (ArgumentException) { return false; }
        }

        // Compare-and-update the exact inactive snapshot that was used for
        // the detached attack. Return a new receipt for subsequent handover.
        internal static bool TryUpdateWear(string token, string activePrefab, string inactivePrefab,
            float wear, out string updated)
        {
            updated = null;
            if (!TryDecode(token, out var pair)
                || !string.Equals(pair.ActivePrefab, activePrefab, StringComparison.Ordinal)
                || !string.Equals(pair.Inactive.Prefab, inactivePrefab, StringComparison.Ordinal)
                || float.IsNaN(wear) || float.IsInfinity(wear)) return false;
            pair.Inactive.Durability = Math.Max(0f, wear);
            return TryEncode(pair, out updated);
        }

        internal static bool TryReverse(EntanglementPair pair, EntanglementForm active, out EntanglementPair next)
        {
            next = null;
            if (!Valid(pair) || !ValidForm(active)
                || !string.Equals(pair.ActivePrefab, active.Prefab, StringComparison.Ordinal)) return false;
            next = new EntanglementPair
            {
                Id = pair.Id, Active = 1 - pair.Active, ActivePrefab = pair.Inactive.Prefab,
                Inactive = Copy(active)
            };
            return true;
        }

        internal static bool SameForm(EntanglementForm a, EntanglementForm b)
        {
            if (!ValidForm(a) || !ValidForm(b) || a.Prefab != b.Prefab || a.Quality != b.Quality
                || a.Durability != b.Durability || a.Variant != b.Variant || a.CrafterId != b.CrafterId
                || a.CrafterName != b.CrafterName || a.WorldLevel != b.WorldLevel
                || a.CustomData.Count != b.CustomData.Count) return false;
            foreach (var entry in a.CustomData)
                if (!b.CustomData.TryGetValue(entry.Key, out var value) || entry.Value != value) return false;
            return true;
        }

        internal static EntanglementForm Copy(EntanglementForm source) => new EntanglementForm
        {
            Prefab = source.Prefab, Quality = source.Quality, Durability = source.Durability,
            Variant = source.Variant, CrafterId = source.CrafterId, CrafterName = source.CrafterName,
            WorldLevel = source.WorldLevel,
            CustomData = new Dictionary<string, string>(source.CustomData, StringComparer.Ordinal)
        };
    }
}
