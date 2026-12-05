using System;
using System.Reflection;
using BepInEx.Bootstrap;
using BepInEx.Logging;
using HarmonyLib;

namespace ReddeqsUtilitySorcery.Input
{
    // Keep optional input transpilers out of the assembly-wide patch pass.
    // Patch individual methods so a failed hook cannot abort sorcery startup.
    internal static class InputHooks
    {
        internal const string ZenModLibGuid = "ZenDragon.Zen.ModLib";
        private static ManualLogSource log;
        internal static bool GamepadEnabled { get; private set; }

        internal static bool IsOptionalPatchType(Type type) =>
            type == typeof(GamepadAbilityInput) || type == typeof(AbilityInteractionInput);

        internal static bool ShouldPatchGamepadTarget(MethodBase target, bool zenPresent) =>
            !(zenPresent && target.DeclaringType == typeof(Player) && target.Name == "HandleRadialInput");

        internal static void Install(Harmony harmony, ManualLogSource logger, bool enableGamepadGestures)
        {
            log = logger;
            GamepadEnabled = enableGamepadGestures;
            TryInstall(harmony, typeof(Player), "Update", typeof(AbilityInteractionInput));
            if (!GamepadEnabled) return;

            // BepInEx soft dependency lets Zen install first when present.
            // Never rewrite its radial input method: both mods own the JoySit read.
            var zenPresent = Chainloader.PluginInfos.ContainsKey(ZenModLibGuid);
            foreach (var target in GamepadAbilityInput.TargetMethods())
            {
                if (!ShouldPatchGamepadTarget(target, zenPresent))
                {
                    Warn("Utility Sorcery: radial JoySit filter skipped for Zen.ModLib compatibility; Zen owns this input.");
                    continue;
                }
                if (!TryInstall(harmony, target.DeclaringType, target.Name, typeof(GamepadAbilityInput)))
                    GamepadEnabled = false;
            }
            if (!GamepadEnabled)
                Warn("Utility Sorcery: gamepad gestures disabled because a native input filter failed; keyboard controls remain available.");
        }

        private static bool TryInstall(Harmony harmony, Type targetType, string name, Type hook)
        {
            MethodBase target = null;
            MethodInfo transpiler = null;
            try
            {
                target = AccessTools.Method(targetType, name, Type.EmptyTypes);
                transpiler = AccessTools.Method(hook, "Transpiler");
                if (target == null || transpiler == null)
                {
                    Warn("Utility Sorcery: optional input hook not found: " + hook.Name);
                    return false;
                }
                harmony.Patch(target, transpiler: new HarmonyMethod(transpiler) { priority = Priority.Last });
                return true;
            }
            catch (Exception error)
            {
                if (target != null && transpiler != null)
                {
                    try { harmony.Unpatch(target, transpiler); }
                    catch (Exception cleanup) { Warn("Utility Sorcery: input hook rollback failed: " + cleanup); }
                }
                Warn("Utility Sorcery: optional input hook failed for " + targetType.Name + "." + name + ": " + error);
                return false;
            }
        }

        internal static void Warn(string message) => log?.LogWarning(message);

        internal static void Reset()
        {
            GamepadEnabled = false;
            log = null;
        }
    }
}
