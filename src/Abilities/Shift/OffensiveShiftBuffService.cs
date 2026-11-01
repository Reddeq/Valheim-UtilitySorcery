using System;
using BepInEx.Logging;
using Jotunn.Entities;
using Jotunn.Managers;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Localization;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Shift
{
    internal sealed class OffensiveShiftBuffService : IDisposable
    {
        private readonly OffensiveShiftConfig config;
        internal OffensiveShiftConfig Config => config;
        internal static OffensiveShiftBuffService Current { get; private set; }
        private readonly Func<Sprite> icon;
        private readonly ManualLogSource log;
        private bool registered;
        internal static readonly int EffectHash = SorceryPrefabIds.Effects.OffensiveShift.GetStableHashCode();
        internal OffensiveShiftBuffService(OffensiveShiftConfig config, Func<Sprite> icon, ManualLogSource log)
        {
            this.config = config; this.icon = icon; this.log = log; Current = this;
            PrefabManager.OnVanillaPrefabsAvailable += Register;
        }
        private void Register()
        {
            if (registered) return;
            try
            {
                var effect = ScriptableObject.CreateInstance<OffensiveShiftBuff>();
                effect.name = SorceryPrefabIds.Effects.OffensiveShift;
                effect.m_name = SorceryLocalizationKeys.Modifiers.OffensiveShiftName;
                effect.m_icon = icon?.Invoke();
                effect.m_ttl = config.BuffDuration.Value;
                if (!ItemManager.Instance.AddStatusEffect(new CustomStatusEffect(effect, false)))
                    throw new InvalidOperationException("Offensive Shift buff registration rejected.");
                registered = true;
            }
            catch (Exception error) { log.LogError("Offensive Shift buff registration failed: " + error); }
        }
        internal void Grant(Player player, float skill)
        {
            if (!registered || !config.Enabled.Value || !PlayerAuthority.IsLocalOwner(player) || player.IsDead()) return;
            var manager = player.GetSEMan();
            // The hash overload returns null when refreshing an existing effect (verified IL).
            // Retrieve the existing clone explicitly; repeated shifts refresh rather than stack.
            var buff = manager.GetStatusEffect(EffectHash) as OffensiveShiftBuff;
            if (!buff) buff = manager.AddStatusEffect(EffectHash) as OffensiveShiftBuff;
            if (!buff) { log.LogWarning("Successful Offensive Shift could not apply its damage buff."); return; }
            buff.BonusPercent = config.Bonus(skill);
            buff.m_ttl = config.BuffDuration.Value;
            buff.ResetTime();
        }
        public void Dispose()
        {
            PrefabManager.OnVanillaPrefabsAvailable -= Register;
            if (Current == this) Current = null;
            var player = Player.m_localPlayer;
            if (PlayerAuthority.IsLocalOwner(player)) player.GetSEMan().RemoveStatusEffect(EffectHash);
        }
    }
}
