using System;
using System.Collections.Generic;
using System.Reflection;

namespace ReddeqsUtilitySorcery.Abilities.Entanglement
{
    // Detached preparation only. No live item, shared prefab, inventory or ZDO
    // is mutated here. The caller must implement an authoritative transaction.
    internal static class EntanglementItemPreparation
    {
        private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly FieldInfo Quality = Field<int>("m_quality");
        private static readonly FieldInfo Durability = Field<float>("m_durability");
        private static readonly FieldInfo Variant = Field<int>("m_variant");
        private static readonly FieldInfo CrafterId = Field<long>("m_crafterID");
        private static readonly FieldInfo CrafterName = Field<string>("m_crafterName");
        private static readonly FieldInfo CustomData = Field<Dictionary<string, string>>("m_customData");
        private static readonly FieldInfo WorldLevel = Field<int>("m_worldLevel");
        // Missing required native members disable preparation. The framework
        // check verifies these contracts against the actual game assembly.
        internal static bool NativeContractAvailable => Quality != null && Durability != null
            && Variant != null && CrafterId != null && CrafterName != null && CustomData != null;

        private static FieldInfo Field<T>(string name)
        {
            var field = typeof(ItemDrop.ItemData).GetField(name, Fields);
            return field != null && field.FieldType == typeof(T) && !field.IsInitOnly ? field : null;
        }

        private static bool Eligible(ItemDrop.ItemData item, Func<string, bool> isVanilla)
        {
            if (!NativeContractAvailable || item == null || item.m_shared == null
                || !item.m_dropPrefab || item.m_stack != 1 || item.m_shared.m_questItem
                || item.m_shared.m_maxStackSize != 1 || isVanilla == null
                || !isVanilla(item.m_dropPrefab.name)) return false;
            var type = item.m_shared.m_itemType;
            return type == ItemDrop.ItemData.ItemType.OneHandedWeapon
                || type == ItemDrop.ItemData.ItemType.TwoHandedWeapon
                || type == ItemDrop.ItemData.ItemType.Attach_Atgeir;
        }

        private static Dictionary<string, string> ReadData(ItemDrop.ItemData item) =>
            (Dictionary<string, string>)CustomData.GetValue(item);

        private static bool TryReadPair(ItemDrop.ItemData item, out EntanglementPair pair)
        {
            pair = null;
            if (!NativeContractAvailable || item == null || !item.m_dropPrefab) return false;
            var data = ReadData(item);
            return data != null && data.TryGetValue(EntanglementItemCodec.Key, out var payload)
                && EntanglementItemCodec.TryDecode(payload, out pair)
                && string.Equals(pair.ActivePrefab, item.m_dropPrefab.name, StringComparison.Ordinal);
        }

        internal static bool TryPairToken(ItemDrop.ItemData item, out string token, out string id)
        {
            token = null; id = null;
            if (!TryReadPair(item, out var pair)) return false;
            token = ReadData(item)[EntanglementItemCodec.Key]; id = pair.Id;
            return true;
        }

        internal static bool HasPairIdentity(ItemDrop.ItemData item, string id) =>
            TryReadPair(item, out var pair) && string.Equals(pair.Id, id, StringComparison.Ordinal);

        internal static bool IsOrdinaryWeapon(ItemDrop.ItemData item, Func<string, bool> isVanilla) =>
            Eligible(item, isVanilla) && !item.m_equipped && TryCapture(item, false, out _);

        internal static bool MatchesOriginalReceipt(ItemDrop.ItemData item, EntanglementForm expected)
        {
            if (!NativeContractAvailable || item == null || !item.m_dropPrefab || item.m_equipped
                || (item.m_stack != 0 && item.m_stack != 1)) return false;
            // Stack is deliberately not part of the stored form: the consumed
            // zero-count receipt must retain exactly the same weapon metadata.
            return TryCapture(item, false, out var actual) && EntanglementItemCodec.SameForm(actual, expected);
        }

        private static bool TryCapture(ItemDrop.ItemData item, bool allowPair, out EntanglementForm form)
        {
            form = null;
            var data = ReadData(item);
            if (data == null || (!allowPair && data.ContainsKey(EntanglementItemCodec.Key))) return false;
            if (allowPair && !TryReadPair(item, out _)) return false;
            var custom = new Dictionary<string, string>(data, StringComparer.Ordinal);
            custom.Remove(EntanglementItemCodec.Key);
            var value = new EntanglementForm
            {
                Prefab = item.m_dropPrefab.name, Quality = (int)Quality.GetValue(item),
                Durability = (float)Durability.GetValue(item), Variant = (int)Variant.GetValue(item),
                CrafterId = (long)CrafterId.GetValue(item), CrafterName = (string)CrafterName.GetValue(item),
                WorldLevel = WorldLevel == null ? (int?)null : (int)WorldLevel.GetValue(item),
                CustomData = custom
            };
            if (!EntanglementItemCodec.ValidForm(value)) return false;
            form = value;
            return true;
        }

        private static ItemDrop.ItemData CloneDetached(ItemDrop.ItemData source, Dictionary<string, string> data)
        {
            var clone = source.Clone();
            // The native Clone's dictionary ownership must not be assumed.
            // Replace the field on the new ItemData before modifying metadata.
            if (clone == null || ReferenceEquals(clone, source)) return null;
            CustomData.SetValue(clone, new Dictionary<string, string>(data, StringComparer.Ordinal));
            clone.m_equipped = false;
            clone.m_stack = 1;
            return clone;
        }

        private static ItemDrop.ItemData Materialize(EntanglementForm form,
            Func<string, ItemDrop.ItemData> resolvePrefab, Func<string, bool> isVanilla)
        {
            if (!EntanglementItemCodec.ValidForm(form) || resolvePrefab == null
                || (form.WorldLevel.HasValue && WorldLevel == null)) return null;
            var template = resolvePrefab(form.Prefab);
            if (!Eligible(template, isVanilla)
                || !string.Equals(template.m_dropPrefab.name, form.Prefab, StringComparison.Ordinal)) return null;
            var result = CloneDetached(template, form.CustomData);
            if (result == null) return null;
            Quality.SetValue(result, form.Quality);
            Durability.SetValue(result, form.Durability);
            Variant.SetValue(result, form.Variant);
            CrafterId.SetValue(result, form.CrafterId);
            CrafterName.SetValue(result, form.CrafterName);
            if (WorldLevel != null && form.WorldLevel.HasValue) WorldLevel.SetValue(result, form.WorldLevel.Value);
            // SharedData is the original prefab's own data. Do not edit it.
            return result;
        }

        internal static bool TryPreparePair(ItemDrop.ItemData first, ItemDrop.ItemData second,
            Func<string, bool> isVanilla, out ItemDrop.ItemData carrier)
        {
            carrier = null;
            if (ReferenceEquals(first, second) || !Eligible(first, isVanilla) || !Eligible(second, isVanilla)
                || first.m_equipped || second.m_equipped || !TryCapture(first, false, out var active)
                || !TryCapture(second, false, out var inactive)) return false;
            var pair = new EntanglementPair
            {
                Id = Guid.NewGuid().ToString("N"), Active = 0, ActivePrefab = active.Prefab, Inactive = inactive
            };
            if (!EntanglementItemCodec.TryEncode(pair, out var payload)) return false;
            var clone = CloneDetached(first, active.CustomData);
            if (clone == null) return false;
            ReadData(clone).Add(EntanglementItemCodec.Key, payload);
            carrier = clone;
            return true;
        }

        // Capture the exact metadata token before executing the detached
        // weapon. Persist its native wear immediately, including when a
        // later merge is cancelled. Never overwrite another operation's pair.
        internal static bool TryPrepareInactive(ItemDrop.ItemData carrier,
            Func<string, ItemDrop.ItemData> resolvePrefab, Func<string, bool> isVanilla,
            out ItemDrop.ItemData inactive, out string token)
        {
            inactive = null; token = null;
            if (!Eligible(carrier, isVanilla) || !TryReadPair(carrier, out var pair)) return false;
            inactive = Materialize(pair.Inactive, resolvePrefab, isVanilla);
            if (inactive == null) return false;
            token = ReadData(carrier)[EntanglementItemCodec.Key];
            return true;
        }

        internal static bool MatchesPairToken(ItemDrop.ItemData carrier, string token) =>
            TryReadPair(carrier, out _) && string.Equals(ReadData(carrier)[EntanglementItemCodec.Key], token, StringComparison.Ordinal);

        internal static bool TryRecordInactiveWear(ItemDrop.ItemData carrier, ItemDrop.ItemData inactive,
            string token, out string updated)
        {
            updated = null;
            if (!MatchesPairToken(carrier, token) || inactive == null || !inactive.m_dropPrefab
                || !EntanglementItemCodec.TryUpdateWear(token, carrier.m_dropPrefab.name,
                    inactive.m_dropPrefab.name, inactive.m_durability, out var payload)) return false;
            var data = new Dictionary<string, string>(ReadData(carrier), StringComparer.Ordinal);
            data[EntanglementItemCodec.Key] = payload;
            CustomData.SetValue(carrier, data);
            updated = payload;
            return true;
        }

        internal static bool TryPrepareSwap(ItemDrop.ItemData carrier, Func<string, ItemDrop.ItemData> resolvePrefab,
            Func<string, bool> isVanilla, out ItemDrop.ItemData replacement)
        {
            replacement = null;
            if (!Eligible(carrier, isVanilla) || !TryReadPair(carrier, out var pair)
                || !TryCapture(carrier, true, out var active)
                || !EntanglementItemCodec.TryReverse(pair, active, out var next)
                || !EntanglementItemCodec.TryEncode(next, out var payload)) return false;
            var clone = Materialize(pair.Inactive, resolvePrefab, isVanilla);
            if (clone == null) return false;
            clone.m_gridPos = carrier.m_gridPos;
            ReadData(clone).Add(EntanglementItemCodec.Key, payload);
            replacement = clone;
            return true;
        }

        internal static bool TryPrepareSplit(ItemDrop.ItemData carrier, Func<string, ItemDrop.ItemData> resolvePrefab,
            Func<string, bool> isVanilla, out ItemDrop.ItemData active, out ItemDrop.ItemData inactive)
        {
            active = inactive = null;
            if (!Eligible(carrier, isVanilla) || !TryReadPair(carrier, out var pair)
                || !TryCapture(carrier, true, out var captured)) return false;
            var second = Materialize(pair.Inactive, resolvePrefab, isVanilla);
            if (second == null) return false;
            var first = CloneDetached(carrier, captured.CustomData);
            if (first == null) return false;
            active = first;
            inactive = second;
            return true;
        }
    }
}
