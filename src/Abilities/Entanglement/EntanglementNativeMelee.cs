using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Logging;
using HarmonyLib;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Entanglement
{
    // One detached native melee execution, attributed to the actual local
    // player. Start/Update/OnAttackTrigger are deliberately NOT called:
    // they manipulate the player's animator, stamina, action and equipment.
    // The independent visual timeline must deliver the native hit event.
    internal sealed class EntanglementNativeMelee : IDisposable
    {
        private static readonly BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static readonly FieldInfo CharacterField = typeof(Attack).GetField("m_character", Flags);
        private static readonly FieldInfo WeaponField = typeof(Attack).GetField("m_weapon", Flags);
        private static readonly FieldInfo ChainField = typeof(Attack).GetField("m_currentAttackCainLevel", Flags);
        private static readonly MethodInfo Melee = typeof(Attack).GetMethod("DoMeleeAttack", Flags, null, Type.EmptyTypes, null);
        private static readonly MethodInfo Direction = typeof(Attack).GetMethod("GetMeleeAttackDir", Flags, null,
            new[] { typeof(Transform).MakeByRefType(), typeof(Vector3).MakeByRefType() }, null);
        private static readonly MethodInfo Origin = typeof(Attack).GetMethod("GetAttackOrigin", Flags, null, Type.EmptyTypes, null);
        private static readonly MethodInfo TransformGetter = typeof(Component).GetProperty(nameof(Component.transform)).GetGetMethod();
        private static readonly MethodInfo Redirect = typeof(EntanglementNativeMelee).GetMethod(nameof(OwnerTransform), Flags | BindingFlags.Static);
        private Harmony harmony;
        private readonly ManualLogSource log;
        private static Attack executing;
        private static Transform geometry;
        private static Transform origin;
        internal static EntanglementNativeMelee Current { get; private set; }
        internal bool Ready => harmony != null;
        internal static bool IsPhantom(Attack attack) => attack != null && ReferenceEquals(attack, executing);
        internal static bool NativeContractAvailable => CharacterField?.FieldType == typeof(Humanoid)
            && WeaponField?.FieldType == typeof(ItemDrop.ItemData) && ChainField?.FieldType == typeof(int)
            && Melee?.ReturnType == typeof(void) && Direction?.ReturnType == typeof(void)
            && Origin?.ReturnType == typeof(Transform) && Redirect != null && TransformGetter != null;

        internal EntanglementNativeMelee(ManualLogSource log)
        {
            this.log = log;
            if (Current != null || !NativeContractAvailable) return;
            var instance = new Harmony(ModConstants.PluginGuid + ".entanglement.melee");
            try
            {
                instance.Patch(Melee, transpiler: new HarmonyMethod(typeof(EntanglementNativeMelee), nameof(RedirectTransforms)));
                instance.Patch(Direction, prefix: new HarmonyMethod(typeof(EntanglementNativeMelee), nameof(OverrideDirection)));
                instance.Patch(Origin, prefix: new HarmonyMethod(typeof(EntanglementNativeMelee), nameof(OverrideOrigin)));
                harmony = instance;
                Current = this;
            }
            catch (Exception error)
            {
                try { instance.UnpatchSelf(); }
                catch (Exception cleanup) { log.LogError("[Entanglement] Melee hook rollback: " + cleanup); }
                log.LogError("[Entanglement] Combat disabled: incompatible native melee methods. " + error);
            }
        }

        // Verified IL: four calls on Attack.m_character (inverse direction,
        // lateral offset, attack rays and spawn direction). Other transforms
        // belong to targets/objects and MUST remain native.
        internal static IEnumerable<CodeInstruction> RedirectTransforms(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var matches = new List<int>();
            for (var i = 1; i < code.Count; i++)
                if (code[i - 1].opcode == OpCodes.Ldfld && Equals(code[i - 1].operand, CharacterField)
                    && code[i].Calls(TransformGetter)) matches.Add(i);
            if (matches.Count != 4)
                throw new InvalidOperationException("Expected four native attacker transforms, found " + matches.Count);
            for (var i = 0; i < code.Count; i++)
            {
                var instruction = code[i];
                if (!matches.Contains(i)) { yield return instruction; continue; }
                // Preserve branch labels and exception boundaries.
                instruction.opcode = OpCodes.Ldarg_0;
                instruction.operand = null;
                yield return instruction;
                yield return new CodeInstruction(OpCodes.Call, Redirect);
            }
        }

        private static Transform OwnerTransform(Component component, Attack attack) =>
            ReferenceEquals(attack, executing) && geometry ? geometry : component.transform;

        private static bool OverrideDirection(Attack __instance, ref Transform __0, ref Vector3 __1)
        {
            if (!ReferenceEquals(__instance, executing)) return true;
            __0 = origin;
            __1 = geometry.forward;
            return false;
        }

        private static bool OverrideOrigin(Attack __instance, ref Transform __result)
        {
            if (!ReferenceEquals(__instance, executing)) return true;
            __result = origin;
            return false;
        }

        internal static bool MeleeType(Attack attack) => attack != null
            && (attack.m_attackType == Attack.AttackType.Horizontal || attack.m_attackType == Attack.AttackType.Vertical);

        internal static bool Supported(Attack attack) => UnsupportedReason(attack) == null;
        internal static string UnsupportedReason(Attack attack)
        {
            if (attack == null) return "missing attack";
            if (!MeleeType(attack)) return "attack type " + attack.m_attackType;
            // Ordinary swords may have the native crop-harvest flag enabled.
            // DoMeleeAttack itself handles that flag using the scoped origin.
            // Self damage is applied by OnAttackTrigger only when strictly
            // positive (native IL ble against zero); -1 is not a self-hit.
            if (attack.m_consumeItem) return "m_consumeItem";
            if (attack.m_loopingAttack) return "m_loopingAttack";
            if (attack.m_attach) return "m_attach";
            if (attack.m_requiresReload) return "m_requiresReload";
            if (attack.m_bowDraw) return "m_bowDraw";
            if (attack.m_toggleFlying) return "m_toggleFlying";
            if (attack.m_snowShovel) return "m_snowShovel";
            if (attack.m_pickaxeSpecial) return "m_pickaxeSpecial";
            if (attack.m_attackKillsSelf) return "m_attackKillsSelf";
            if (attack.m_selfDamage > 0) return "m_selfDamage=" + attack.m_selfDamage;
            if (attack.m_spawnOnHit) return "m_spawnOnHit=" + attack.m_spawnOnHit.name;
            if (attack.m_spawnOnTrigger) return "m_spawnOnTrigger=" + attack.m_spawnOnTrigger.name;
            if (attack.m_attackProjectile) return "m_attackProjectile=" + attack.m_attackProjectile.name;
            if (attack.m_attackHealth > 0f || attack.m_attackHealthPercentage > 0f
                || attack.m_attackEitr > 0f || attack.m_attackUseAdrenaline > 0f)
                return "non-stamina resource cost: health=" + attack.m_attackHealth + "; healthPct=" + attack.m_attackHealthPercentage
                    + "; eitr=" + attack.m_attackEitr + "; adrenaline=" + attack.m_attackUseAdrenaline;
            return null;
        }

        // A receipt belongs to one native attack clone. Claim BEFORE entering
        // native code: an exception after a hit is never grounds to retry.
        internal sealed class Strike
        {
            internal bool Claimed { get; private set; }
            internal bool TryClaim()
            {
                if (Claimed) return false;
                Claimed = true;
                return true;
            }
        }

        internal bool Execute(Strike strike, Player player, ItemDrop.ItemData inactive,
            Transform actorGeometry, Transform attackOrigin)
        {
            if (!Ready || executing != null || strike == null || strike.Claimed
                || !PlayerAuthority.IsLocalOwner(player) || !PlayerAuthority.IsWorldReady
                || !AbilityInputState.CanInteract(player) || player.InDodge()
                || !actorGeometry || !attackOrigin || inactive == null || inactive.m_shared == null
                || (inactive.m_shared.m_useDurability && inactive.m_durability <= 0f)) return false;
            var template = inactive.m_shared.m_attack;
            if (!Supported(template)) return false;
            var attack = template.Clone();
            if (attack == null || ReferenceEquals(attack, template)) return false;
            CharacterField.SetValue(attack, player);
            WeaponField.SetValue(attack, inactive);
            ChainField.SetValue(attack, 0);
            if (!strike.TryClaim()) return false;
            executing = attack;
            geometry = actorGeometry;
            origin = attackOrigin;
            try
            {
                // Native collision sweeps, multi-hit filtering, PvP, skill
                // factors, damage modifiers, stagger, pushback and wear.
                // The caller must persist inactive wear even after failure.
                Melee.Invoke(attack, null);
                return true;
            }
            catch (Exception error)
            {
                log.LogError("[Entanglement] Native melee execution failed after claim; no retry. " + error);
                return false;
            }
            finally
            {
                executing = null; geometry = null; origin = null;
            }
        }

        public void Dispose()
        {
            if (Current != this) return;
            try { harmony?.UnpatchSelf(); }
            catch (Exception error) { log.LogError("[Entanglement] Native melee cleanup failed: " + error); }
            finally { harmony = null; Current = null; }
        }
    }
}
