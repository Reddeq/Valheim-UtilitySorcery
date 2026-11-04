using System;
using System.Linq;
using System.Collections.Generic;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamAmbientChecks
{
    internal static void Run(Action<bool, string> check)
    {
        check(DreamAmbientProfile.EnvironmentName(null) == null, "Inactive dream releases ambient ownership");
        foreach (var fixture in new[] { "DreamFloor-v1", "DreamFloor-v2", "DreamFloor-v3-ForestCrypt", "DreamFloor-v3-SunkenCrypt" })
        {
            using var stream = typeof(DreamAmbientChecks).Assembly.GetManifestResourceStream(fixture + ".json");
            var layout = (DreamFloorLayout)new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(DreamFloorLayout)).ReadObject(stream);
            var before = DreamCodec.Encode(layout);
            var expected = fixture == "DreamFloor-v2" || fixture.EndsWith("SunkenCrypt") ? "SunkenCrypt" : "Crypt";
            check(DreamAmbientProfile.EnvironmentName(layout) == expected && DreamAmbientProfile.EventList(expected) == expected,
                fixture + " selects matching native loop and events");
            check(DreamCodec.Encode(layout) == before, fixture + " ambient lookup preserves saved layout");
        }
        var arena = new DreamFloorLayout { kind = DreamFloorKind.Arena, arena = new DreamArenaLayout() };
        check(DreamAmbientProfile.EnvironmentName(arena) == "Misty" && DreamAmbientProfile.EventList("Misty") == "",
            "Misty Meadow selects a fixed quiet native loop without outside bird pools");
        arena.arena.preset = "unknown";
        check(DreamAmbientProfile.EnvironmentName(arena) == "" && DreamAmbientProfile.EventList("unknown") == "",
            "Unknown preset uses neutral silence without biome fallback");
        using var mod = AssemblyDefinition.ReadAssembly(typeof(DreamAmbientProfile).Assembly.Location);
        IEnumerable<TypeDefinition> Nested(TypeDefinition t) => new[] { t }.Concat(t.NestedTypes.SelectMany(Nested));
        var controller = mod.MainModule.Types.Single(t => t.Name == "DreamAmbientController");
        var all = Nested(controller).SelectMany(t => t.Methods).Where(m => m.HasBody).SelectMany(m => m.Body.Instructions).ToArray();
        var calls = all.Select(i => i.Operand).OfType<MethodReference>().ToArray();
        check(!calls.Any(m => m.Name == "AddComponent" || m.Name == "Instantiate"), "Ambient creates no duplicate cycles or custom event scheduler sources");
        check(!calls.Any(m => m.Name == "SetFloat" || m.Name == "SetSFXVolume" || m.DeclaringType.Name == "MusicMan" || m.DeclaringType.Name == "PlayerPrefs"),
            "Ambient never writes SfxVol, user settings or MusicMan");
        check(calls.Any(m => m.Name == "QueueAmbientLoop") && calls.Any(m => m.Name == "GetCurrentEnvironment"),
            "Native loop queue and current ordinary environment are used for playback and restoration");
        var select = controller.NestedTypes.Single(t => t.Name == "SelectEvents").Methods.Single(m => m.Name == "Prefix");
        var selected = select.Body.Instructions.Select(i => i.Operand).OfType<FieldReference>().Select(f => f.Name).ToArray();
        check(selected.Contains("m_randomAmbientClips") && !selected.Any(n => n.EndsWith("Day") || n.EndsWith("Night")),
            "Dream random events cannot select outside day/night pools");
        check(!calls.Any(m => m.Name == "GetBiomeAmbients"), "Unknown/missing lists cannot fall back to exterior biome events");
        var capture = controller.NestedTypes.Single(t => t.Name == "CaptureEvents");
        check(capture.Methods.Any(m => m.Name == "Finalizer") && capture.Methods.Any(m => m.Name == "TargetMethods"),
            "Native ambient event capture has bounded call scope and exception-safe release");
        var release = controller.Methods.Single(m => m.Name == "Release");
        var released = release.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().Select(m => m.Name).ToArray();
        check(released.Contains("StopEvents") && released.Contains("RestoreWeather") && released.Contains("Stop") && released.Contains("QueueAmbientLoop"),
            "Exit removes dream event tails, restores weather sources and replaces the dream loop");
        check(controller.Methods.Single(m => m.Name == "OnDisable").Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().Any(m => m.Name == "Release"),
            "Controller disable releases ambient ownership");
        check(new[] { "SuppressWind", "SuppressOcean", "SuppressLava", "SuppressWeatherThunder", "SelectLoop", "KeepLoop" }.All(n => controller.NestedTypes.Any(t => t.Name == n)),
            "All independently audited exterior AudioMan subsystems have narrow dream guards");
        var sync = controller.Methods.Single(m => m.Name == "Sync");
        check(!sync.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().Any(m => m.Name == "Stop" && m.DeclaringType.Name == "AudioSource"),
            "Profile changes leave loop replacement and fades to the single native source");
    }
}
