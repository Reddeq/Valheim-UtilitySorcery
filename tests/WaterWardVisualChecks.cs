using System;
using System.Linq;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Effects;

internal static class WaterWardVisualChecks
{
    internal static void Run(Action<bool, string> check)
    {
        using var asm = AssemblyDefinition.ReadAssembly(typeof(SpectralShiftVfx).Assembly.Location);
        var fx = asm.MainModule.GetType(typeof(SpectralShiftVfx).FullName);
        var wave = fx.Methods.SingleOrDefault(m => m.Name == "PlayWetWave");
        check(wave != null, "Ward: live wave entry");
        if (wave == null) return;
        bool CallsWard(Mono.Cecil.TypeDefinition type, string from, string to) => type.Methods.Any(m =>
            m.Name == from && m.HasBody && m.Body.Instructions.Any(i => i.Operand is Mono.Cecil.MethodReference c && c.Name == to));
        var restart = fx.Methods.Single(m => m.Name == "RestartWetWave");
        var calls = restart.Body.Instructions.Select(i => i.Operand).OfType<Mono.Cecil.MethodReference>().Select(m => m.Name).ToArray();
        check(CallsWard(fx, "PlayWetWave", "RestartWetWave") && calls.Contains("Collect") && calls.Contains("AttachArrival")
            && !calls.Contains("CreateTint") && !calls.Contains("Bake") && !calls.Contains("Play") && !calls.Contains("BakeDepartureEcho"),
            "Ward: reuse live contours and material");
        check(calls.Contains("MatchesWetContour") && calls.Contains("ReleaseArrival")
            && CallsWard(fx, "TickWetWave", "FinishWetWave") && CallsWard(fx, "TickWetWave", "Stop")
            && CallsWard(fx, "TickWetWave", "CanRender") && CallsWard(fx, "TickWetWave", "ClearWardSpray")
            && CallsWard(fx, "LateUpdate", "ReportVisualFailure")
            && CallsWard(fx, "ReleaseResources", "ClearArrival"),
            "Ward: refresh changed gear, bound cache lifetime and isolate visual failure");

        int Due(float phase) => SpectralShiftVfx.MistBurstsDue(phase);
        check(Due(0) == 0 && Due(.19f) == 0 && Due(.20f) == 1 && Due(.44f) == 1
            && Due(.45f) == 2 && Due(.71f) == 2 && Due(.72f) == 3 && Due(1) == 3,
            "Ward: feet, waist, shoulders");
        foreach (var phases in new[] { new[] { 0f, .22f, .22f, .46f, .73f, .95f }, new[] { .12f, .83f } })
        {
            int sent = 0;
            foreach (var phase in phases) sent += Math.Max(0, Due(phase) - sent);
            check(sent == 3, "Ward: repeated frames and skipped thresholds do not multiply spray");
        }

        var systemType = asm.MainModule.GetType(typeof(SorceryEffectSystem).FullName);
        check(CallsWard(systemType, "WardSpray", "Create") && CallsWard(systemType, "WardSpray", "EmitWardSpray")
            && CallsWard(systemType, "Shutdown", "Release"), "Ward: reuse client particle pool and release on shutdown");

        var wardType = asm.MainModule.GetType(typeof(ReddeqsUtilitySorcery.Abilities.Telekinesis.WaterWard).FullName);
        check(CallsWard(wardType, "CanRender", "ShowWaterWardVisual")
            && !CallsWard(wardType, "Apply", "ShowWaterWardVisual")
            && !CallsWard(wardType, "Allow", "ShowWaterWardVisual")
            && !CallsWard(wardType, "DryExisting", "ShowWaterWardVisual"),
            "Ward: saved visual choice never changes reserve or Wet protection");
        check(CallsWard(fx, "SetOpacity", "MistBurstsDue") && CallsWard(fx, "SetOpacity", "WardSpray")
            && !CallsWard(wardType, "Allow", "WardSpray"), "Ward: phase-driven spray, not per Wet call");
    }
}
