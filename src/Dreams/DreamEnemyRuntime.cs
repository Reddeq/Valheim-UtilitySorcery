using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal static class DreamEnemyRuntime
    {
        internal static bool IsEnemy(ZDO data) => data != null && data.GetBool(SorceryZdoKeys.Dream.NoDrops, false)
            && Guid.TryParseExact(data.GetString(DreamFloorManager.RunTag, ""), "N", out _)
            && data.GetInt(DreamFloorManager.FloorTag,0)>0 && data.GetInt(DreamFloorManager.RevisionTag,0)>0;
        private static ZDO Data(Component source)
        { var view = source ? source.GetComponent<ZNetView>() : null; return view && view.IsValid() ? view.GetZDO() : null; }
        internal static void DisableDrops(GameObject source)
        {
            foreach (var drop in source.GetComponentsInChildren<CharacterDrop>(true))
            {
                // Replace the instance list; never mutate the shared prefab's data.
                drop.m_drops = new List<CharacterDrop.Drop>(); drop.SetDropsEnabled(false);
            }
        }
        internal static bool SameInstance(string run, int floor, int revision, string other, int otherFloor, int otherRevision)
            => run == other && floor == otherFloor && revision == otherRevision;
        internal static bool EnemyPairAllowed(bool sameInstance, bool arena) => sameInstance && !arena;
        internal static bool IsArenaEnemy(ZDO data) => IsEnemy(data) && data.GetBool(SorceryZdoKeys.Dream.Arena, false);
        internal static bool CombatEnabled(ZDO data) => data != null && DreamCombatState.Enabled(data.GetString(DreamFloorManager.RunTag,""),
            data.GetInt(DreamFloorManager.FloorTag,0),data.GetInt(DreamFloorManager.RevisionTag,0));
        internal static bool CanFight(ZDO data) => CombatEnabled(data) && DreamRoom.EnemyGeometryReady(data)
            && !(DreamRunManager.Current?.HoldsCombat(data) ?? false);
        internal static bool Allows(Character a, Character b)
            => Allows(Data(a),Data(b),a,b);
        internal static bool AllowsDamage(Character target, HitData hit)
        {
            if (hit == null) return true;
            var attacker = hit.GetAttacker();
            // Dedicated servers can receive a routed hit before the attacker's
            // local instance exists. Its native ZDO still carries the run identity.
            return Allows(Data(target),Data(attacker) ?? ZDOMan.instance?.GetZDO(hit.m_attacker),target,attacker);
        }
        private static bool Allows(ZDO left, ZDO right, Character a, Character b)
        {
            bool leftEnemy=IsEnemy(left), rightEnemy=IsEnemy(right);
            if (!leftEnemy && !rightEnemy) return true;
            if (leftEnemy && !CanFight(left) || rightEnemy && !CanFight(right)) return false;
            if (leftEnemy && rightEnemy) return EnemyPairAllowed(SameInstance(
                left.GetString(DreamFloorManager.RunTag,""), left.GetInt(DreamFloorManager.FloorTag,0), left.GetInt(DreamFloorManager.RevisionTag,0),
                right.GetString(DreamFloorManager.RunTag,""), right.GetInt(DreamFloorManager.FloorTag,0), right.GetInt(DreamFloorManager.RevisionTag,0)),
                IsArenaEnemy(left) || IsArenaEnemy(right));
            if (!leftEnemy) { var swap = left; left = right; right = swap; b = a; }
            if (!b && right == null) return true;
            if (b is Player player)
            {
                if (player.GetPlayerID() != left.GetLong(SorceryZdoKeys.Dream.EnemyPlayer,0)) return false;
                var origin = left.GetVec3(DreamFloorManager.OriginTag,Vector3.zero);
                var bounds = new DreamVolume { min = left.GetVec3(SorceryZdoKeys.Dream.BoundsMin,Vector3.zero),
                    max = left.GetVec3(SorceryZdoKeys.Dream.BoundsMax,Vector3.zero) };
                return bounds.Contains((DreamPoint)(player.transform.position-origin),1);
            }
            return right != null && SameInstance(left.GetString(DreamFloorManager.RunTag,""),left.GetInt(DreamFloorManager.FloorTag,0),
                left.GetInt(DreamFloorManager.RevisionTag,0),right.GetString(DreamFloorManager.RunTag,""),
                right.GetInt(DreamFloorManager.FloorTag,0),right.GetInt(DreamFloorManager.RevisionTag,0));
        }
        [HarmonyPatch(typeof(Character), "Awake")]
        private static class Initialize
        {
            private static void Postfix(Character __instance)
            {
                if (!IsEnemy(Data(__instance))) return;
                // A dream boss uses native combat without setting ordinary-world
                // progression keys or starting its world event after defeat.
                __instance.m_defeatSetGlobalKey = ""; __instance.m_bossEvent = ""; __instance.m_dreamCinematic = "";
                DisableDrops(__instance.gameObject);
                if (!__instance.GetComponent<DreamEnemyGuard>()) __instance.gameObject.AddComponent<DreamEnemyGuard>();
            }
        }
        [HarmonyPatch(typeof(CharacterDrop), nameof(CharacterDrop.GenerateDropList))]
        private static class Drops
        {
            private static bool Prefix(CharacterDrop __instance, ref List<KeyValuePair<GameObject,int>> __result)
            {
                if (!IsEnemy(Data(__instance))) return true;
                __result = new List<KeyValuePair<GameObject,int>>(); return false;
            }
        }
        [HarmonyPatch(typeof(Character), "OnDeath")]
        private static class Death
        {
            private static bool Prefix(Character __instance, out DreamSpawnScope.Stamp __state)
            {
                __state = DreamSpawnScope.Current;
                var data = Data(__instance);
                if (!IsEnemy(data)) return true;
                DisableDrops(__instance.gameObject);
                if (data.GetString(SorceryZdoKeys.Dream.Enemy, "").Length > 0)
                {
                    var death = __instance.GetComponent<DreamEnemyDeath>() ?? __instance.gameObject.AddComponent<DreamEnemyDeath>();
                    if (!death.Permit()) return false;
                }
                DreamSpawnScope.Begin(DreamSpawnScope.Source(__instance));
                return true;
            }
            private static Exception Finalizer(DreamSpawnScope.Stamp __state, Exception __exception)
            { DreamSpawnScope.End(__state); return __exception; }
        }
        // Native destruction is delivered to the server while the ZDO still exists.
        // Commit a tombstone before its removal, including deletions on an AI owner peer.
        [HarmonyPatch(typeof(ZDOMan), "HandleDestroyedZDO")]
        private static class Removed
        {
            private static void Prefix(ZDOMan __instance, ZDOID __0)
            {
                if (ZNet.instance && ZNet.instance.IsServer()) DreamRunManager.Current?.EnemyRemoved(__instance.GetZDO(__0));
            }
        }
        [HarmonyPatch(typeof(BaseAI), nameof(BaseAI.IsEnemy), new[] { typeof(Character), typeof(Character) })]
        private static class Targets
        {
            private static bool Prefix(Character __0, Character __1, ref bool __result)
            { if (Allows(__0,__1)) return true; __result = false; return false; }
        }
        [HarmonyPatch(typeof(MonsterAI), "UpdateTarget")]
        private static class ArenaTarget
        {
            private static readonly AccessTools.FieldRef<MonsterAI, Character> Target = AccessTools.FieldRefAccess<MonsterAI, Character>("m_targetCreature");
            private static readonly AccessTools.FieldRef<MonsterAI, Vector3> Position = AccessTools.FieldRefAccess<MonsterAI, Vector3>("m_lastKnownTargetPos");
            private static readonly AccessTools.FieldRef<MonsterAI, float> SinceSensed = AccessTools.FieldRefAccess<MonsterAI, float>("m_timeSinceSensedTargetCreature");
            private static readonly AccessTools.FieldRef<MonsterAI, bool> AtPosition = AccessTools.FieldRefAccess<MonsterAI, bool>("m_beenAtLastPos");
            private static readonly AccessTools.FieldRef<MonsterAI, StaticTarget> Static = AccessTools.FieldRefAccess<MonsterAI, StaticTarget>("m_targetStatic");
            private static void Postfix(MonsterAI __instance, ref bool canHearTarget)
            {
                var guard = __instance.GetComponent<DreamEnemyGuard>();
                var player = guard ? guard.ArenaPlayer : null;
                if (!player) return;
                __instance.m_enableHuntPlayer = true; __instance.m_attackPlayerObjects = false;
                if (!__instance.HuntPlayer()) __instance.SetHuntPlayer(true);
                if (!__instance.IsAlerted()) __instance.Alert();
                Target(__instance) = player; Position(__instance) = player.transform.position;
                SinceSensed(__instance) = 0; AtPosition(__instance) = false; Static(__instance) = null;
                // Awareness supplies the current position; native sight and attack
                // checks still decide whether an attack can hit through an obstacle.
                canHearTarget = true;
            }
        }
        [HarmonyPatch(typeof(Character), "RPC_Damage")]
        private static class Damage
        {
            private static bool Prefix(Character __instance, HitData hit) => !DreamRunManager.ProtectsFromDamage(__instance)
                && AllowsDamage(__instance,hit);
        }
        [HarmonyPatch]
        private static class WaitForGeometry
        {
            private static IEnumerable<MethodBase> TargetMethods()
            {
                yield return AccessTools.DeclaredMethod(typeof(Character), nameof(Character.CustomFixedUpdate));
                // Humanoid updates Attack before calling Character. Animation events
                // can also reach an attack trigger outside that fixed-update path.
                yield return AccessTools.DeclaredMethod(typeof(Humanoid), nameof(Humanoid.CustomFixedUpdate));
                yield return AccessTools.DeclaredMethod(typeof(Humanoid), nameof(Humanoid.OnAttackTrigger));
                // Animators keep ticking while the body is held. Do not accumulate
                // root motion that would be applied as a jump after release.
                yield return AccessTools.DeclaredMethod(typeof(Character), "AddRootMotion");
            }
            private static bool Prefix(Character __instance)
            { var guard = __instance.GetComponent<DreamEnemyGuard>(); return !guard || guard.Prepared; }
        }
        [HarmonyPatch]
        private static class WaitForAI
        {
            private static IEnumerable<MethodBase> TargetMethods()
            {
                yield return AccessTools.DeclaredMethod(typeof(MonsterAI), nameof(MonsterAI.UpdateAI));
                yield return AccessTools.DeclaredMethod(typeof(Humanoid), nameof(Humanoid.StartAttack));
            }
            private static bool Prefix(Component __instance, ref bool __result)
            {
                var guard = __instance.GetComponent<DreamEnemyGuard>();
                if (!guard || guard.Prepared) return true;
                __result = false; return false;
            }
        }
    }
    // Keep the native dying creature/ZDO until the server has observed zero health
    // and durably committed its tombstone. Retries are nonblocking and idempotent.
    internal sealed class DreamEnemyDeath : MonoBehaviour
    {
        private static readonly MethodInfo NativeDeath = AccessTools.DeclaredMethod(typeof(Character), "OnDeath");
        private ZNetView view;
        private Character character;
        private bool pending, accepted, finished;
        private float retry;
        private void Awake() { view = GetComponent<ZNetView>(); character = GetComponent<Character>(); }
        internal bool Permit()
        {
            if (finished || !view || !view.IsValid() || !view.IsOwner() || !character || character.GetHealth() > 0) return false;
            if (accepted) { finished = true; return true; }
            pending = true; Send(); return false;
        }
        private void Send()
        {
            if (Time.realtimeSinceStartup < retry || ZRoutedRpc.instance == null) return;
            retry = Time.realtimeSinceStartup + .5f;
            long server = ZNet.instance.IsServer() ? ZNet.GetUID() : ZNet.instance.GetServerPeer()?.m_uid ?? 0;
            if (server == 0) return;
            ZDOMan.instance.ForceSendZDO(server, view.GetZDO().m_uid);
            ZRoutedRpc.instance.InvokeRoutedRPC(server, SorceryRpcIds.DreamRun.EnemyDeath, view.GetZDO().m_uid);
        }
        private void Update()
        {
            if (!pending || finished || !view || !view.IsValid() || !view.IsOwner()) return;
            if (accepted) NativeDeath.Invoke(character, null);
            else Send();
        }
        internal static void Acknowledge(long sender, ZDOID id)
        {
            if (!ZNet.instance || !ZNetScene.instance) return;
            long server = ZNet.instance.IsServer() ? ZNet.GetUID() : ZNet.instance.GetServerPeer()?.m_uid ?? 0;
            if (sender != server) return;
            var instance = ZNetScene.instance.FindInstance(id);
            var death = instance ? instance.GetComponent<DreamEnemyDeath>() : null;
            if (death && death.pending && death.view.IsValid() && death.view.IsOwner() && death.character.GetHealth() <= 0)
                death.accepted = true;
        }
    }
    internal sealed class DreamEnemyGuard : MonoBehaviour
    {
        private ZNetView view;
        private Rigidbody body;
        private bool held, originalKinematic;
        private Player arenaPlayer;
        private float nextPlayerSearch;
        private void Awake()
        {
            view = GetComponent<ZNetView>(); body = GetComponent<Rigidbody>();
            DreamEnemyRuntime.DisableDrops(gameObject);
            Hold(!Prepared);
        }
        internal bool Prepared => view && view.IsValid() && DreamEnemyRuntime.CanFight(view.GetZDO());
        internal Player ArenaPlayer
        {
            get
            {
                if (!Prepared || !view.IsOwner() || !DreamEnemyRuntime.IsArenaEnemy(view.GetZDO())) return null;
                if (view.GetZDO().GetString(SorceryZdoKeys.Dream.Enemy, "").Length == 0) return null;
                long id = view.GetZDO().GetLong(SorceryZdoKeys.Dream.EnemyPlayer, 0);
                if ((!arenaPlayer || arenaPlayer.GetPlayerID() != id) && Time.realtimeSinceStartup >= nextPlayerSearch)
                { nextPlayerSearch = Time.realtimeSinceStartup + .5f; arenaPlayer = Player.GetPlayer(id); }
                return arenaPlayer && !arenaPlayer.IsDead() && arenaPlayer.GetHealth() > 0
                    && DreamEnemyRuntime.Allows(GetComponent<Character>(), arenaPlayer) ? arenaPlayer : null;
            }
        }
        private void FixedUpdate() => Hold(!Prepared);
        private void Hold(bool value)
        {
            if (!body || held == value) return;
            if (value) { originalKinematic = body.isKinematic; body.isKinematic = true; }
            else body.isKinematic = originalKinematic;
            held = value;
        }
    }
}
