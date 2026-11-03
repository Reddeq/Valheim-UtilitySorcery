using HarmonyLib;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Abilities.Shift
{
    internal static class DefensiveShiftHooks
    {
        // Dodge merely queues input. UpdateDodge is the only native point that
        // evaluates ground/attack/encumbrance/stagger eligibility and starts a roll;
        // no public pre-dodge event exists. Native input and direction stay untouched.
        [HarmonyPatch(typeof(Player), "UpdateDodge")]
        private static class Dodge
        {
            private static bool Prefix(Player __instance, float dt) =>
                DefensiveShiftService.Current?.Controller(__instance)?.UpdateDodge(dt) != true;
        }
        // Remote peers use the native dodgeinv bit. A bounded companion deadline
        // prevents a disconnected owner leaving that bit true indefinitely. Vanilla
        // rolls have no companion deadline and retain their full native behaviour.
        [HarmonyPatch(typeof(Player), nameof(Player.IsDodgeInvincible))]
        private static class RemoteImmunity
        {
            private static void Postfix(Player __instance, ref bool __result)
            {
                if (!__result) return;
                var view = __instance.GetComponent<ZNetView>();
                if (!view || !view.IsValid() || view.IsOwner()) return;
                var until = view.GetZDO().GetLong(SorceryZdoKeys.DefensiveShift.ImmunityUntil, 0);
                if (until > 0 && DefensiveShiftController.Now >= until / (double)System.TimeSpan.TicksPerSecond) __result = false;
            }
        }
        // RPC_Damage owns the complete hit pipeline. ApplyDamage would be too late:
        // pushback and m_statusEffectHash are already applied and poison/fire damage
        // removed into separate status accumulators. Cancel before any native effects.
        // Owner checks use actual character state; no client "evaded" RPC is accepted.
        [HarmonyPatch(typeof(Character), "RPC_Damage")]
        private static class IncomingHit
        {
            private static bool Prefix(Character __instance, HitData hit)
            {
                if (!( __instance is Player player) || hit == null || !PlayerAuthority.IsLocalOwner(player)
                    || !DefensiveShiftDamagePolicy.Direct(hit)) return true;
                return DefensiveShiftService.Current?.Controller(player)?.TryPrevent(hit) != true;
            }
        }
        [HarmonyPatch(typeof(Player), nameof(Player.OnSpawned))]
        private static class Spawn
        {
            private static void Postfix(Player __instance)
            {
                var service = DefensiveShiftService.Current;
                service?.Controller(__instance)?.Reload();
                service?.Recalculate(__instance);
            }
        }
        // Raising the custom skill changes the reserve immediately, without polling
        // skill/progression/physics every frame. Other skills keep their native path.
        [HarmonyPatch(typeof(global::Skills), nameof(global::Skills.RaiseSkill))]
        private static class SkillChanged
        {
            private static void Postfix(global::Skills __instance, global::Skills.SkillType skillType)
            {
                var service = DefensiveShiftService.Current;
                var player = Player.m_localPlayer;
                if (service != null && player && player.GetSkills() == __instance
                    && (service.Skills.IsSkillForAbility(skillType, AbilityIds.Shift) || service.Skills.IsSkillForAbility(skillType, AbilityIds.Telekinesis)))
                    service.Recalculate(player);
            }
        }
    }
}
