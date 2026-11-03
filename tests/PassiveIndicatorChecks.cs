using System;
using System.IO;
using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Equipment;

internal static class PassiveIndicatorChecks
{
    internal static void Run(Action<bool, string> check)
    {
        const int active = (int)PassiveEffectState.Ready;
        const int suspended = (int)PassiveEffectState.Unavailable;
        // Exercise a complete lifecycle against a non-default gameplay deadline,
        // including suspension spanning its expiry and reconnect during cooldown.
        check(PassiveShiftIndicatorState.Resolve(0, 92, 90) == PassiveEffectState.Disabled,
            "unlearned or disabled passive stays hidden even with a saved cooldown");
        check(PassiveShiftIndicatorState.Resolve(active, 0, 90) == PassiveEffectState.Ready,
            "enabled passive with sufficient reserve is ready");
        check(PassiveShiftIndicatorState.Resolve(active, 92, 90) == PassiveEffectState.Cooldown,
            "observer or reconnect reads the actual non-default gameplay deadline");
        check(PassiveShiftIndicatorState.Resolve(suspended, 92, 91) == PassiveEffectState.Unavailable,
            "insufficient maximum Concentration takes visual priority over cooldown");
        check(PassiveShiftIndicatorState.Resolve(active, 92, 91.5) == PassiveEffectState.Cooldown,
            "restoring reserve before expiry returns to cooldown");
        check(PassiveShiftIndicatorState.Resolve(suspended, 92, 93) == PassiveEffectState.Unavailable,
            "cooldown expiry cannot make a suspended passive ready");
        check(PassiveShiftIndicatorState.Resolve(active, 92, 93) == PassiveEffectState.Ready,
            "restoring reserve after expiry automatically makes the passive ready");
        check(PassiveShiftIndicatorState.Resolve(active, 92, 92) == PassiveEffectState.Ready,
            "readiness begins exactly at the gameplay deadline");
        check(PassiveShiftIndicatorState.Resolve(0, 92, 91) == PassiveEffectState.Disabled,
            "deactivation removes the orb during cooldown");
        check(PassiveShiftIndicatorState.Resolve(99, 92, 90) == PassiveEffectState.Disabled,
            "unknown replicated availability fails closed");

        var path = Path.Combine(Path.GetTempPath(), "UtilitySorceryIndicators-" + Guid.NewGuid().ToString("N") + ".cfg");
        try
        {
            File.WriteAllText(path, "");
            var file = new ConfigFile(path, false) { SaveOnConfigSet = false };
            var config = new PassiveIndicatorConfig(file);
            var parsed = ConfigReloadValidation.Parse("[PassiveIndicators]\nEnabled = false\nOrbitPeriod = 7\nEnableTrail = false",
                file, _ => true);
            check(parsed.Count == 3 && !(bool)parsed[config.Enabled.Definition]
                && (float)parsed[config.OrbitPeriod.Definition] == 7f,
                "existing config reload accepts local indicator settings");
            check(ConfigReloadValidation.Timing(config.Enabled.Definition) == ConfigApplyTiming.Immediate,
                "indicator visuals apply immediately without changing gameplay");
            foreach (var invalid in new[] { "0", "NaN", "Infinity" })
            {
                var rejected = false;
                try { ConfigReloadValidation.Parse("[PassiveIndicators]\nOrbitPeriod = " + invalid, file, _ => true); }
                catch (InvalidDataException) { rejected = true; }
                check(rejected, "invalid orbit period rejected: " + invalid);
            }
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
}
