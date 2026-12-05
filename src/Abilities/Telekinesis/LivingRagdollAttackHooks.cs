using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using HarmonyLib;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // Disabling MonsterAI only prevents decisions. Humanoid/Attack and
    // animation events can still advance an already-started burst attack.
    // These explicitly installed hooks affect only owner-side knockdowns
    // and their cancelled Attack instances. No global stagger behavior changes.
    internal static class LivingRagdollAttackHooks
    {
        private static Harmony harmony;
        private static FieldInfo currentAttack, previousAttack, secondaryAttack, abortAttack;
        private static MethodInfo stopAttack;
        private static ManualLogSource log;
        private static readonly Dictionary<Humanoid, LivingRagdollService> locked =
            new Dictionary<Humanoid, LivingRagdollService>();
        private sealed class Cancelled { }
        private static readonly ConditionalWeakTable<Attack, Cancelled> cancelled =
            new ConditionalWeakTable<Attack, Cancelled>();
        internal static bool Available => harmony != null;

        private static MethodInfo Required(Type type, string name, Type[] args = null)
        {
            var method=AccessTools.Method(type,name,args);
            if (method==null) throw new MissingMethodException(type.FullName,name);
            return method;
        }

        internal static void Install(ManualLogSource logger)
        {
            if (harmony!=null) return;
            log=logger;
            var instance=new Harmony(Core.ModConstants.PluginGuid+".livingragdoll.attack");
            try
            {
                currentAttack=AccessTools.Field(typeof(Humanoid),"m_currentAttack");
                previousAttack=AccessTools.Field(typeof(Humanoid),"m_previousAttack");
                secondaryAttack=AccessTools.Field(typeof(Humanoid),"m_currentAttackIsSecondary");
                abortAttack=AccessTools.Field(typeof(Attack),"m_abortAttack");
                var character=AccessTools.Field(typeof(Attack),"m_character");
                if (currentAttack?.FieldType!=typeof(Attack) || abortAttack?.FieldType!=typeof(bool)
                    || character?.FieldType!=typeof(Humanoid))
                    throw new InvalidOperationException("native attack fields incompatible");
                stopAttack=Required(typeof(Attack),"Stop",Type.EmptyTypes);
                var start=Required(typeof(Humanoid),"StartAttack");
                var attackStart=Required(typeof(Attack),"Start");
                var update=Required(typeof(Attack),"Update",new[]{typeof(float)});
                var trigger=Required(typeof(Attack),"OnAttackTrigger");
                var burst=Required(typeof(Attack),"FireProjectileBurst");
                instance.Patch(start,prefix:new HarmonyMethod(typeof(LivingRagdollAttackHooks),nameof(AllowHumanoid)) { priority=Priority.First });
                instance.Patch(attackStart,prefix:new HarmonyMethod(typeof(LivingRagdollAttackHooks),nameof(AllowAttackStart)) { priority=Priority.First });
                foreach (var method in new[]{update,trigger,burst})
                    instance.Patch(method,prefix:new HarmonyMethod(typeof(LivingRagdollAttackHooks),nameof(AllowAttack)) { priority=Priority.First });
                // Optional extra event entry points; the three required Attack
                // hooks already cover the ongoing update, trigger and burst.
                foreach (var name in new[]{"ProjectileAttackTriggered","DoMeleeAttack","DoAreaAttack","DoNonAttack","OnTrailStart"})
                {
                    var method=AccessTools.Method(typeof(Attack),name);
                    if (method!=null)
                        instance.Patch(method,prefix:new HarmonyMethod(typeof(LivingRagdollAttackHooks),nameof(AllowAttack)) { priority=Priority.First });
                }
                harmony=instance;
                log?.LogInfo("[LivingRagdoll] native attack interruption hooks installed");
            }
            catch (Exception error)
            {
                try { instance.UnpatchSelf(); } catch (Exception cleanup) { log?.LogWarning("[LivingRagdoll] attack hook rollback: "+cleanup); }
                log?.LogWarning("[LivingRagdoll] attack hooks incompatible; humanoid knockdown falls back to normal force: "+error);
            }
        }

        private static bool IsLocked(Humanoid humanoid)
        {
            if (!humanoid || humanoid is Player || !locked.TryGetValue(humanoid,out var service)) return false;
            return service && service.SuppressesAttacks;
        }

        // Harmony field injection avoids reflection on the hot per-attack path.
        private static bool AllowHumanoid(Humanoid __instance) => !IsLocked(__instance);
        private static bool AllowAttackStart(Attack __instance, Humanoid character)
        {
            if (IsLocked(character)) return false;
            // A legitimately reused native Attack object may start again
            // after recovery. Clear only its own old cancellation marker.
            cancelled.Remove(__instance);
            return true;
        }
        private static bool AllowAttack(Attack __instance, Humanoid ___m_character) =>
            !IsLocked(___m_character) && !cancelled.TryGetValue(__instance,out _);

        internal static bool Lock(Humanoid humanoid, LivingRagdollService service, ManualLogSource logger)
        {
            if (!Available || !humanoid || humanoid is Player || !service || !service.SuppressesAttacks)
                return false;
            locked[humanoid]=service;
            try
            {
                var attack=currentAttack.GetValue(humanoid) as Attack;
                if (attack==null) return true;
                // Mark before Stop: even callbacks triggered during cleanup
                // must not emit another hit or projectile. Keep the marker
                // weakly keyed so delayed events cannot revive the old attack.
                cancelled.GetValue(attack,_=>new Cancelled());
                abortAttack.SetValue(attack,true);
                try { stopAttack.Invoke(attack,null); }
                finally
                {
                    if (ReferenceEquals(currentAttack.GetValue(humanoid),attack))
                        currentAttack.SetValue(humanoid,null);
                    if (previousAttack?.FieldType==typeof(Attack))
                        previousAttack.SetValue(humanoid,null);
                    if (secondaryAttack?.FieldType==typeof(bool))
                        secondaryAttack.SetValue(humanoid,false);
                }
                logger?.LogInfo("[LivingRagdoll] interrupted active attack: "+humanoid.gameObject.name);
                return true;
            }
            catch (Exception error)
            {
                logger?.LogWarning("[LivingRagdoll] native attack cancellation failed: "+error);
                Unlock(humanoid,service);
                return false;
            }
        }

        internal static void Unlock(Humanoid humanoid, LivingRagdollService service)
        {
            // ReferenceEquals is intentional: Unity's destroyed objects may
            // compare equal to null while still being dictionary keys.
            if (!ReferenceEquals(humanoid,null) && locked.TryGetValue(humanoid,out var current)
                && ReferenceEquals(current,service)) locked.Remove(humanoid);
        }
        internal static void ClearLocks() => locked.Clear();
        internal static void Uninstall(ManualLogSource logger)
        {
            ClearLocks();
            if (harmony==null) return;
            try { harmony.UnpatchSelf(); }
            catch (Exception error) { logger?.LogWarning("[LivingRagdoll] attack hook cleanup: "+error); }
            finally { harmony=null; }
        }
    }
}
