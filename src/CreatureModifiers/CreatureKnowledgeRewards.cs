using System;
using BepInEx.Logging;
using HarmonyLib;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.CreatureModifiers
{
    // Attach one persistent reward to the individual ZDO, not its prefab or
    // individual modifier. Removing/reapplying a modifier cannot reroll it.
    internal static class CreatureKnowledgeRewards
    {
        private static Harmony harmony;
        private static CreatureKnowledgeNetwork network;
        private static ManualLogSource log;
        private static float nextWarning;
        internal static bool Ready => network && network.isActiveAndEnabled;

        internal static void Install(CreatureKnowledgeNetwork service, ManualLogSource logger)
        {
            log = logger;
            try
            {
                var death = AccessTools.Method(typeof(Character), "OnDeath", Type.EmptyTypes);
                var hit = AccessTools.Field(typeof(Character), "m_lastHit");
                var damage = AccessTools.Method(typeof(Character), nameof(Character.ApplyDamage),
                    new[] { typeof(HitData), typeof(bool), typeof(bool), typeof(HitData.DamageModifier) });
                if (death == null || hit?.FieldType != typeof(HitData) || damage == null)
                    throw new InvalidOperationException("Native creature damage or death hook unavailable.");
                harmony = new Harmony(ModConstants.PluginGuid + ".creatureknowledge");
                harmony.Patch(death, prefix: new HarmonyMethod(AccessTools.Method(typeof(CreatureKnowledgeRewards), nameof(OnDeath))));
                harmony.Patch(damage,
                    prefix: new HarmonyMethod(AccessTools.Method(typeof(CreatureKnowledgeRewards), nameof(BeforeDamage))),
                    postfix: new HarmonyMethod(AccessTools.Method(typeof(CreatureKnowledgeRewards), nameof(AfterDamage))));
                network = service;
            }
            catch (Exception error)
            {
                Uninstall(); logger.LogWarning("Creature knowledge rewards unavailable; ordinary combat remains active: " + error);
            }
        }

        internal static void EnsureReward(Character creature, ZNetView view, int? frozenReward = null)
        {
            if (!creature || !view || !view.IsValid() || !view.IsOwner()) return;
            var zdo = view.GetZDO();
            if (zdo.GetInt(SorceryZdoKeys.CreatureModifiers.Knowledge, -1) >= 0) return;
            // The anomaly planner can pass the award for its selected spawn
            // position. Debug and migrated prototype creatures resolve their
            // current native world biome once, never again on movement/death.
            int baseAmount;
            if (frozenReward.HasValue) baseAmount = frozenReward.Value;
            else
            {
                var point = zdo.GetPosition();
                var generator = WorldGenerator.instance;
                int biome = generator != null && CreatureModifierRules.Finite(point)
                    ? (int)generator.GetBiome(point) : 0;
                baseAmount = CreatureKnowledgeRules.BiomeReward(biome);
            }
            int amount = CreatureKnowledgeRules.EligibleReward(baseAmount, creature.GetBaseAI() is AnimalAI,
                creature.IsBoss(), creature.IsTamed());
            if (amount > 0) zdo.Set(SorceryZdoKeys.CreatureModifiers.KnowledgeReceipt, Guid.NewGuid().ToString("N"));
            zdo.Set(SorceryZdoKeys.CreatureModifiers.Knowledge, amount);
            // Ensure the server receives the frozen reward before normal death traffic.
            if (ZNet.instance && !ZNet.instance.IsServer())
            {
                var server = ZNet.instance.GetServerPeer();
                if (server != null) ZDOMan.instance?.ForceSendZDO(server.m_uid, zdo.m_uid);
            }
        }

        private static bool Eligible(Character creature, out ZNetView view)
        {
            view = creature && !(creature is Player) ? creature.GetComponent<ZNetView>() : null;
            return view && view.IsValid() && view.IsOwner() && !creature.IsBoss() && !creature.IsTamed()
                && CreatureModifierRules.IsModified(view.GetZDO().GetInt(SorceryZdoKeys.CreatureModifiers.Flags, 0));
        }

        // Record only real damage applied by a native owner, not blocked hits,
        // zero damage or client prediction. Persist a short attribution window
        // for poison, fire and falls after the player's actual attack.
        private static void BeforeDamage(Character __instance, out float __state)
        {
            __state = -1;
            if (network == null) return;
            try { if (Eligible(__instance, out _)) __state = __instance.GetHealth(); }
            catch (Exception error) { Warn(error); }
        }
        private static void AfterDamage(Character __instance, HitData __0, float __state)
        {
            if (__state <= 0 || !__instance || network == null || !ZNet.instance) return;
            try
            {
                if (__instance.GetHealth() >= __state || !Eligible(__instance, out var view)) return;
                var zdo = view.GetZDO();
                var attacker = __0?.GetAttacker();
                if (attacker is Player player && player)
                {
                    zdo.Set(SorceryZdoKeys.CreatureModifiers.LastPlayerHit, player.GetZDOID());
                    zdo.Set(SorceryZdoKeys.CreatureModifiers.LastPlayerHitTime, ZNet.instance.GetTime().Ticks);
                }
                else if (attacker)
                {
                    // A creature finishing the kill must not grant a previous player credit.
                    zdo.Set(SorceryZdoKeys.CreatureModifiers.LastPlayerHit, ZDOID.None);
                    zdo.Set(SorceryZdoKeys.CreatureModifiers.LastPlayerHitTime, 0L);
                }
            }
            catch (Exception error) { Warn(error); }
        }

        private static void OnDeath(Character __instance, HitData ___m_lastHit)
        {
            if (network == null || !ZNet.instance) return;
            try
            {
                if (!Eligible(__instance, out var view) || __instance.GetHealth() > 0) return;
                var zdo = view.GetZDO();
                if (zdo.GetBool(SorceryZdoKeys.CreatureModifiers.KnowledgeClaimed, false)) return;
                EnsureReward(__instance, view);
                int amount = zdo.GetInt(SorceryZdoKeys.CreatureModifiers.Knowledge, 0);
                string receipt = zdo.GetString(SorceryZdoKeys.CreatureModifiers.KnowledgeReceipt, "");
                if (!CreatureKnowledgeRules.ValidGrant(amount, receipt)) return;
                var attacker = ___m_lastHit?.GetAttacker();
                ZDOID playerId = ZDOID.None;
                if (attacker is Player player && player) playerId = player.GetZDOID();
                else if (!attacker && CreatureKnowledgeRules.RecentHit(
                    zdo.GetLong(SorceryZdoKeys.CreatureModifiers.LastPlayerHitTime, 0), ZNet.instance.GetTime().Ticks))
                    playerId = zdo.GetZDOID(SorceryZdoKeys.CreatureModifiers.LastPlayerHit);
                // A native mob's killing blow hands the reward to the closest
                // awakened player, resolved by the server from world positions.
                // Keep unattributed environmental deaths unchanged.
                bool mobKill = attacker && !(attacker is Player);
                if (playerId == ZDOID.None && !mobKill) return;
                // Set before invoking RPC: native death and ownership transitions
                // cannot send a second claim for the same individual creature.
                zdo.Set(SorceryZdoKeys.CreatureModifiers.KnowledgeClaimed, true);
                network.Claim(view, playerId, receipt, amount);
            }
            catch (Exception error) { Warn(error); }
        }

        private static void Warn(Exception error)
        {
            if (Time.realtimeSinceStartup < nextWarning) return;
            nextWarning = Time.realtimeSinceStartup + 30;
            log?.LogWarning("Creature knowledge reward interrupted: " + error);
        }

        internal static void Uninstall()
        {
            network = null;
            try { harmony?.UnpatchSelf(); }
            catch (Exception error) { log?.LogWarning("Creature knowledge hook cleanup failed: " + error); }
            harmony = null;
        }
    }
}
