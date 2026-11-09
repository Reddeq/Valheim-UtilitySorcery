using System;
using System.Collections.Generic;
using HarmonyLib;
using ReddeqsUtilitySorcery.Progression;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal static class DreamRewardService
    {
        private static readonly AccessTools.FieldRef<Player, float> SinceDeath = AccessTools.FieldRefAccess<Player, float>("m_timeSinceDeath");
        internal static bool Credit(PlayerSorceryData data, string runId, long fragments)
        {
            if (!Guid.TryParseExact(runId, "N", out _) || fragments < 0) throw new ArgumentException("Invalid dream payout.");
            if (data.dreamRewardReceipts == null) data.dreamRewardReceipts = new List<string>();
            if (data.dreamRewardReceipts.Contains(runId)) return true;
            data.fragments = checked(data.fragments + fragments);
            data.dreamRewardReceipts.Add(runId); return true;
        }
        internal static bool Settle(Player player, DreamRun run, SorceryPersistence persistence)
        {
            if (run.state == DreamRunState.RewardPending)
                return persistence.Update(player, data => Credit(data, run.id, run.rewardFragments));
            if (run.state != DreamRunState.DeathPending) return false;
            var receipts = player.m_customData.TryGetValue(DreamPersistence.DeathsKey, out var saved)
                ? DreamCodec.Decode<List<string>>(saved) : new List<string>();
            if (receipts == null) throw new InvalidOperationException("Damaged death receipts preserved.");
            if (receipts.Contains(run.id)) return true;
            // Exactly the native OnDeath skill branch; never call OnDeath itself.
            if (ZoneSystem.instance.GetGlobalKey(GlobalKeys.DeathSkillsReset)) player.GetSkills().Clear();
            else if (SinceDeath(player) > player.m_hardDeathCooldown) player.GetSkills().OnDeath();
            SinceDeath(player) = 0;
            receipts.Add(run.id); player.m_customData[DreamPersistence.DeathsKey] = DreamCodec.Encode(receipts);
            return true;
        }
    }
}
