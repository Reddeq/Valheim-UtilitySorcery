using ReddeqsUtilitySorcery.Localization;
using System;
using System.Reflection;
using BepInEx.Bootstrap;
using BepInEx.Logging;
using HarmonyLib;
using Jotunn.Managers;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Equipment
{
    // No AzuEPI assembly reference: its UI reads the existing Focus equipment state.
    internal sealed class AzuEpiBridge : IDisposable
    {
        internal static AzuEpiBridge Current { get; private set; }
        internal static bool PluginPresent => Chainloader.PluginInfos.ContainsKey(ModConstants.AzuEpiGuid);
        private readonly ManualLogSource logger;
        private readonly Func<Player, ItemDrop.ItemData> getItem;
        private readonly Func<ItemDrop.ItemData, bool> isValid;
        private bool registered, failed, absenceLogged, detectionLogged;
        private MethodInfo getModel;
        private FieldInfo nameField, getField, validField;

        internal AzuEpiBridge(SorceryEquipmentService equipment, ManualLogSource logger)
        {
            this.logger = logger;
            getItem = equipment.GetSorceryFocus;
            isValid = item => equipment.TryGetStats(item, out _);
            Current = this;
            ItemManager.OnItemsRegistered += Refresh;
            ItemManager.OnItemsRegisteredFejd += Refresh;
        }

        internal void Refresh()
        {
            if (failed) return;
            if (!Chainloader.PluginInfos.TryGetValue(ModConstants.AzuEpiGuid, out var plugin))
            {
                if (!absenceLogged) logger.LogInfo("AzuEPI not detected — standalone mode.");
                absenceLogged = true;
                return;
            }
            if (!plugin.Instance) return;
            if (!detectionLogged) logger.LogInfo("AzuEPI detected: " + plugin.Metadata.Version);
            detectionLogged = true;
            try
            {
                var api = plugin.Instance.GetType().Assembly.GetType("AzuEPI.API", true);
                var flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
                if (getModel == null)
                {
                    var model = api.Assembly.GetType("AzuEPI.Core.Slots.Model+Slot", true);
                    var equipModel = api.Assembly.GetType("AzuEPI.Core.Slots.Model+EquipmentSlot", true);
                    getModel = api.GetMethod("TryGetModelSlotByName", flags, null,
                        new[] { typeof(string), model.MakeByRefType(), typeof(bool) }, null);
                    nameField = model.GetField("Name");
                    getField = equipModel.GetField("Get");
                    validField = equipModel.GetField("Valid");
                    if (getModel == null || nameField?.FieldType != typeof(string)
                        || getField?.FieldType != typeof(Func<Player, ItemDrop.ItemData>)
                        || validField?.FieldType != typeof(Func<ItemDrop.ItemData, bool>))
                        throw new MissingMemberException("AzuEPI slot model API changed.");
                }
                var slot = FindSlot();
                if (!registered)
                {
                    // AddSlot merges callbacks on a name collision. Refuse foreign
                    // registrations instead of permitting unrelated items in our slot.
                    if (slot != null) throw new InvalidOperationException("SorcerersMark slot already registered by another source.");
                    var loaded = api.GetMethod("IsLoaded", flags, null, Type.EmptyTypes, null);
                    var add = api.GetMethod("AddSlot", flags, null, new[] { typeof(string),
                        typeof(Func<Player, ItemDrop.ItemData>), typeof(Func<ItemDrop.ItemData, bool>), typeof(int) }, null);
                    if (loaded?.ReturnType != typeof(bool) || add?.ReturnType != typeof(bool))
                        throw new MissingMethodException("AzuEPI AddSlot/IsLoaded signature changed.");
                    if (!(bool)loaded.Invoke(null, null)) return;
                    if (!(bool)add.Invoke(null, new object[] { ModConstants.AzuEpiMarkSlot, getItem, isValid, -1 }))
                        throw new InvalidOperationException("AzuEPI rejected SorcerersMark; check removed-slot configuration.");
                    slot = FindSlot();
                    if (slot == null) throw new InvalidOperationException("Registered slot is unavailable.");
                    registered = true;
                    logger.LogInfo("SorcerersMark slot registered.");
                }
                if (slot != null)
                {
                    if (!Equals(getField.GetValue(slot), getItem) || !Equals(validField.GetValue(slot), isValid))
                        throw new InvalidOperationException("SorcerersMark callbacks replaced/composed by another registration.");
                    // Preserve OriginalName as the stable ID. AzuEPI exposes no public
                    // API for a separate label; only this verified model field is set.
                    if (global::Localization.instance != null)
                        nameField.SetValue(slot, global::Localization.instance.Localize(SorceryLocalizationKeys.Items.SorcerersMarkName));
                }
            }
            catch (Exception exception)
            {
                failed = true;
                var reason = exception is TargetInvocationException invocation ? invocation.InnerException : exception;
                logger.LogWarning("AzuEPI slot registration/refresh failed; existing Focus equipment remains available: " + reason);
            }
        }

        private object FindSlot()
        {
            var args = new object[] { ModConstants.AzuEpiMarkSlot, null, false };
            return (bool)getModel.Invoke(null, args) ? args[1] : null;
        }

        public void Dispose()
        {
            ItemManager.OnItemsRegistered -= Refresh;
            ItemManager.OnItemsRegisteredFejd -= Refresh;
            if (Current == this) Current = null;
            // Removing a live slot would shift inventory cells. AzuEPI owns the slot
            // until process shutdown, and the character retains the actual item.
        }

        // InventoryGui has no public lifecycle event. No input/frame loop is patched.
        [HarmonyPatch(typeof(InventoryGui), "Awake")]
        private static class InventoryCreated
        {
            private static void Postfix() => Current?.Refresh();
        }
        [HarmonyPatch(typeof(InventoryGui), nameof(InventoryGui.Show))]
        private static class InventoryShown
        {
            private static void Prefix() => Current?.Refresh();
        }
    }
}
