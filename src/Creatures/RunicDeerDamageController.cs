using System;
using System.Collections.Generic;
using HarmonyLib;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Creatures
{
    internal static class RunicDeerIds
    {
        internal const string AttackBeginRpc = "US_RunicDeer_AttackBegin";
        internal const string BlinkRpc = "US_RunicDeer_Blink";
        internal const string DebugSpawnKey = "us.runic_deer.debug_spawn";
        internal const string CommandRpc = "US_RunicDeer_DebugCommand";
        internal const string CommandReplyRpc = "US_RunicDeer_DebugReply";
    }
    [DisallowMultipleComponent]
    internal sealed class RunicDeerDamageController : MonoBehaviour
    {
        internal static readonly HashSet<RunicDeerDamageController> Instances = new HashSet<RunicDeerDamageController>();
        private sealed class AttackRecord { internal float Until; internal string Weapon; internal bool Hidden; }
        private readonly Dictionary<ZDOID, AttackRecord> attacks = new Dictionary<ZDOID, AttackRecord>();
        private ZNetView view;
        private BaseAI ai;
        private Character deer;
        private RunicDeerBlink blink;
        private long owner;
        internal int PermittedDamageDepth;
        private void Awake()
        {
            view = GetComponent<ZNetView>(); ai = GetComponent<BaseAI>(); deer = GetComponent<Character>();
            if (view && view.IsValid()) view.Register<ZDOID>(RunicDeerIds.AttackBeginRpc, ReceiveAttack);
        }
        private void OnEnable() => Instances.Add(this);
        private void OnDisable() { Instances.Remove(this); attacks.Clear(); }
        private void OnDestroy() { if (view) view.Unregister(RunicDeerIds.AttackBeginRpc); }
        private void RefreshOwner()
        {
            var current = view.GetZDO().GetOwner();
            if (current != owner) { attacks.Clear(); owner = current; }
        }
        internal void BeginAttack(Player player)
        {
            if (!view || !view.IsValid() || !player || Vector3.Distance(player.transform.position, transform.position) > 12) return;
            if (view.IsOwner()) Record(player);
            else view.InvokeRPC(RunicDeerIds.AttackBeginRpc, player.GetZDOID());
        }
        private void ReceiveAttack(long sender, ZDOID id)
        {
            if (!view || !view.IsValid() || !view.IsOwner() || !ZNetScene.instance) return;
            var obj = ZNetScene.instance.FindInstance(id);
            var player = obj ? obj.GetComponent<Player>() : null;
            var playerView = player ? player.GetComponent<ZNetView>() : null;
            if (!playerView || !playerView.IsValid() || playerView.GetZDO().GetOwner() != sender) return;
            Record(player); // No client-supplied stealth flag: only the deer owner evaluates its own AI.
        }
        private void Record(Player player)
        {
            if (!ai || deer.IsDead() || player.IsDead() || Vector3.Distance(player.transform.position, transform.position) > 12) return;
            var weapon = EquippedWeapon(player);
            if (!MeleeWeapon(weapon)) return;
            RefreshOwner();
            var id = player.GetZDOID();
            if (attacks.TryGetValue(id, out var previous) && previous.Until - 2.8f > Time.time) return;
            attacks[id] = new AttackRecord { Until = Time.time + 3, Weapon = weapon.m_shared.m_name,
                Hidden = !ai.IsAlerted() && !ai.CanSenseTarget(player) };
        }
        internal bool Allow(long sender, HitData hit)
        {
            if (!view || !view.IsValid() || !view.IsOwner()) return false;
            RefreshOwner();
            var attacker = hit.GetAttacker(); var player = attacker as Player;
            var weapon = player ? EquippedWeapon(player) : null;
            var playerView = player ? player.GetComponent<ZNetView>() : null;
            var melee = player && !hit.m_ranged && hit.m_hitType == HitData.HitType.PlayerHit && MeleeWeapon(weapon)
                && hit.m_skill == weapon.m_shared.m_skillType
                && Vector3.Distance(player.transform.position, transform.position) <= Mathf.Min(8f,
                    Mathf.Max(weapon.m_shared.m_attack.m_attackRange, weapon.m_shared.m_secondaryAttack.m_attackRange) + deer.GetRadius() + 1.5f);
            var hidden = false;
            if (melee && playerView && playerView.IsValid() && playerView.GetZDO().GetOwner() == sender
                && attacks.TryGetValue(player.GetZDOID(), out var record))
            {
                attacks.Remove(player.GetZDOID()); // One accepted native hit per observed attack start.
                hidden = record.Hidden && Time.time <= record.Until && weapon.m_shared.m_name == record.Weapon
                    && player.InAttack() && weapon.m_shared.m_backstabBonus > 1f
                    && Mathf.Approximately(hit.m_backstabBonus, weapon.m_shared.m_backstabBonus);
            }
            if (hidden) return true;
            if (!blink) blink = GetComponent<RunicDeerBlink>();
            if (blink) blink.TryEvade(attacker ? attacker.transform.position : hit.m_point - hit.m_dir * 2, melee);
            return false; // Immunity is independent from cooldowns and destination availability.
        }
        internal static bool MeleeWeapon(ItemDrop.ItemData item)
        {
            if (item?.m_shared == null) return false;
            switch (item.m_shared.m_skillType)
            {
                case global::Skills.SkillType.Swords: case global::Skills.SkillType.Knives: case global::Skills.SkillType.Clubs:
                case global::Skills.SkillType.Polearms: case global::Skills.SkillType.Spears: case global::Skills.SkillType.Axes:
                case global::Skills.SkillType.Pickaxes: case global::Skills.SkillType.Unarmed: return true;
                default: return false;
            }
        }
        private static ItemDrop.ItemData EquippedWeapon(Player player)
        {
            // Remote Player inventories are not loaded on other peers. Validate their replicated
            // equipment hashes against the real local ObjectDB, never against an RPC weapon name.
            var playerView = player.GetComponent<ZNetView>();
            if (!playerView || !playerView.IsValid()) return null;
            if (playerView.IsOwner()) return player.GetCurrentWeapon();
            var zdo = playerView.GetZDO();
            var right = zdo.GetInt(ZDOVars.s_rightItem, 0);
            var left = zdo.GetInt(ZDOVars.s_leftItem, 0);
            if (right == 0 && left == 0) return player.GetCurrentWeapon();
            if (!ObjectDB.instance) return null;
            var prefab = right != 0 ? ObjectDB.instance.GetItemPrefab(right) : ObjectDB.instance.GetItemPrefab(left);
            return prefab ? prefab.GetComponent<ItemDrop>()?.m_itemData : null;
        }
        // There is no pre-damage/attack-start event. Gate only instances carrying our component,
        // before native SEMan, alert changes, force and status effects. Normal deer take the native path.
        [HarmonyPatch(typeof(Character), "RPC_Damage")]
        private static class Damage
        {
            private static bool Prefix(Character __instance, long sender, HitData hit, out RunicDeerDamageController __state)
            {
                __state = __instance.GetComponent<RunicDeerDamageController>();
                if (!__state) return true;
                if (!__state.Allow(sender, hit)) { __state = null; return false; }
                __state.PermittedDamageDepth++; return true;
            }
            private static Exception Finalizer(Exception __exception, RunicDeerDamageController __state)
            { if (__state) __state.PermittedDamageDepth--; return __exception; }
        }
        // Native DoT ticks can call ApplyDamage without RPC_Damage; they must not bypass the gate.
        [HarmonyPatch(typeof(Character), nameof(Character.ApplyDamage))]
        private static class DirectDamage
        {
            private static bool Prefix(Character __instance, HitData hit)
            {
                var controller = __instance.GetComponent<RunicDeerDamageController>();
                if (!controller || controller.PermittedDamageDepth > 0) return true;
                var view = controller.view;
                if (view && view.IsValid() && view.IsOwner()) controller.GetComponent<RunicDeerBlink>()?.TryEvade(hit.m_point, false);
                return false;
            }
        }
        // Capture the deer owner's detection BEFORE the swing's animation/hit changes alert state.
        // Remote starts send identity only and are re-evaluated by the current deer owner.
        [HarmonyPatch(typeof(Attack), nameof(Attack.Start))]
        private static class AttackStart
        {
            private static void Prefix(Attack __instance, Humanoid character, ItemDrop.ItemData weapon)
            {
                if (!(character is Player player) || !Core.PlayerAuthority.IsLocalOwner(player) || !MeleeWeapon(weapon)
                    || (__instance.m_attackType != Attack.AttackType.Horizontal && __instance.m_attackType != Attack.AttackType.Vertical
                        && __instance.m_attackType != Attack.AttackType.Area)) return;
                foreach (var deer in Instances) if (deer) deer.BeginAttack(player);
            }
        }
    }
}

