using System;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Equipment;
using ReddeqsUtilitySorcery.Effects;
using ReddeqsUtilitySorcery.Progression;
using ReddeqsUtilitySorcery.Skills;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Blink
{
    internal sealed class DefensiveShiftService : IDisposable
    {
        internal static DefensiveShiftService Current { get; private set; }
        internal readonly DefensiveShiftConfig Config;
        internal readonly ModConfig Balance;
        internal readonly SkillService Skills;
        internal readonly SorceryEquipmentService Equipment;
        internal readonly SorceryPersistence Progression;
        internal readonly BlinkEffectsSystem Effects;
        internal readonly ManualLogSource Log;
        internal DefensiveShiftService(DefensiveShiftConfig config, ModConfig balance, SkillService skills,
            SorceryEquipmentService equipment, SorceryPersistence progression, BlinkEffectsSystem effects, ManualLogSource log)
        {
            Config = config; Balance = balance; Skills = skills; Equipment = equipment;
            Progression = progression; Effects = effects; Log = log; Current = this;
            progression.Changed += Recalculate;
            config.PassiveDefensiveShiftEnabled.SettingChanged += ConfigChanged;
            config.PassiveDefensiveShiftEitrReserveMinSkill.SettingChanged += ConfigChanged;
            config.PassiveDefensiveShiftEitrReserveMaxSkill.SettingChanged += ConfigChanged;
        }
        private void ConfigChanged(object sender, EventArgs args) => Recalculate(Player.m_localPlayer);
        internal void Recalculate(Player player) => Equipment.Recalculate(player);
        internal bool ModifierEnabled(Player player, string id) => Progression.ModifierEnabled(player, ModConstants.BlinkId, id)
            && Progression.AbilityAssigned(player, ModConstants.BlinkId);
        internal bool Eligible(Player player) => PlayerAuthority.IsLocalOwner(player) && PlayerAuthority.IsWorldReady
            && !player.IsDead() && !player.IsTeleporting() && !player.InCutscene() && !player.IsAttached()
            && Equipment.HasSorceryFocus(player) && Progression.CanWrite(player);
        internal DefensiveShiftController Controller(Player player)
        {
            if (!PlayerAuthority.IsLocalOwner(player)) return null;
            var controller = player.GetComponent<DefensiveShiftController>();
            if (!controller) { controller = player.gameObject.AddComponent<DefensiveShiftController>(); controller.Initialize(player, this); }
            return controller;
        }
        internal void ApplyReserve(Player player, ref float eitr)
        {
            if (!PlayerAuthority.IsLocalOwner(player)) return;
            var reserve = DefensiveShiftRules.Interpolate(Skills.GetLevel(player), Config.PassiveDefensiveShiftEitrReserveMinSkill.Value,
                Config.PassiveDefensiveShiftEitrReserveMaxSkill.Value);
            var selected = Config.PassiveDefensiveShiftEnabled.Value && ModifierEnabled(player, DefensiveShiftIds.Passive)
                && !player.IsDead() && Equipment.HasSorceryFocus(player);
            var controller = Controller(player);
            controller.ReserveAvailable = selected && eitr >= reserve;
            controller.PublishReserveState(selected);
            eitr = DefensiveShiftRules.AvailableMaximum(eitr, reserve, selected);
        }
        public void Dispose()
        {
            if (Current == this) Current = null;
            Progression.Changed -= Recalculate;
            Config.PassiveDefensiveShiftEnabled.SettingChanged -= ConfigChanged;
            Config.PassiveDefensiveShiftEitrReserveMinSkill.SettingChanged -= ConfigChanged;
            Config.PassiveDefensiveShiftEitrReserveMaxSkill.SettingChanged -= ConfigChanged;
            foreach (var controller in UnityEngine.Object.FindObjectsByType<DefensiveShiftController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            { controller.Shutdown(); UnityEngine.Object.Destroy(controller); }
            // Removing the service removes only the computed reservation, without a refill.
            Equipment.Recalculate(Player.m_localPlayer);
        }
    }
}
