using System;
using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamArenaIntegrationChecks
{
    internal static void Run(Action<bool, string> check)
    {
        using var assembly = AssemblyDefinition.ReadAssembly(typeof(DreamArenaPlanner).Assembly.Location);
        IEnumerable<TypeDefinition> Nested(TypeDefinition type) => new[] { type }.Concat(type.NestedTypes.SelectMany(Nested));
        var types = assembly.MainModule.Types.SelectMany(Nested).ToArray();
        var arena = assembly.MainModule.Types.Where(t => t.Namespace == "ReddeqsUtilitySorcery.Dreams" && (t.Name.StartsWith("DreamArena") || t.Name == "DreamAtmosphereController")).SelectMany(Nested).ToArray();
        MethodReference[] Calls(IEnumerable<TypeDefinition> source) => source.SelectMany(t => t.Methods).Where(m => m.HasBody)
            .SelectMany(m => m.Body.Instructions).Select(i => i.Operand).OfType<MethodReference>().ToArray();
        var calls = Calls(arena);
        check(!calls.Any(m => m.DeclaringType.FullName == "UnityEngine.Random"), "Arena generation, terrain and grass never use Unity global Random");
        check(!calls.Any(m => m.DeclaringType.Name == "ZDOMan" && m.Name == "CreateNewZDO"), "Arena visuals do not create per-decoration ZDOs");
        check(!calls.Any(m => m.DeclaringType.Name == "Heightmap" || m.Name == "SetForceEnvironment" || m.Name == "QueueEnvironment" || m.Name == "SetDebugWind"),
            "Arena does not mutate native Heightmap, biome or EnvMan weather selection");
        var catalog = types.Single(t => t.Name == "DreamArenaCatalog");
        check(Calls(new[] { catalog }).Any(m => m.DeclaringType.Name == "DreamGeometry" && m.Name == "Project")
            && !catalog.Methods.Single(m => m.Name == "Prepare").Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().Any(m => m.Name == "Instantiate"),
            "Arena source assets pass through structural projection without native-prefab Instantiate");
        check(Calls(new[] { catalog }).Any(m => m.Name == "VerifyFootprint"), "Native decorative colliders are checked against the planner's protected footprint");
        var atmosphere = types.Single(t => t.Name == "DreamAtmosphereController");
        var atmosphereCalls = Calls(new[] { atmosphere });
        // This Unity version exposes callback fields, rather than C# events.
        var callbackFields = atmosphere.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
            .Select(i => i.Operand).OfType<FieldReference>().Select(f => f.Name).ToArray();
        check(callbackFields.Contains("onPreCull") && callbackFields.Contains("onPostRender")
            && atmosphereCalls.Any(m => m.Name == "Combine") && atmosphereCalls.Any(m => m.Name == "Remove"),
            "Atmosphere has paired camera entry/exit hooks and releases both subscriptions");
        check(!atmosphereCalls.Any(m => m.Name == "set_skybox" || m.DeclaringType.Name == "ZRoutedRpc" || m.DeclaringType.Name == "ZDO"),
            "Camera atmosphere changes no world skybox asset or network state");
        var restore = atmosphere.Methods.Single(m => m.Name == "RestoreValues");
        var restored = restore.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().Select(m => m.Name).ToArray();
        check(new[] { "set_fog", "set_fogMode", "set_fogColor", "set_fogDensity", "set_ambientMode", "set_ambientLight", "set_reflectionIntensity",
            "set_clearFlags", "set_backgroundColor", "set_color", "set_intensity", "set_rotation", "set_forceRenderingOff", "SetGlobalFloat", "SetGlobalColor", "SetGlobalVector" }.All(restored.Contains),
            "Atmosphere restores every category of render state it changes, including camera, light, weather and shader globals");
        check(!atmosphereCalls.Any(m => m.Name == "set_farClipPlane" || m.Name == "set_projectionMatrix" || m.Name == "ResetProjectionMatrix"),
            "Arena atmosphere leaves camera clip planes and TAA projection matrices untouched");
        check(typeof(DreamArenaPlanner).Assembly.GetManifestResourceNames().Contains("UtilitySorcery.Dreams.Ground"),
            "Opaque ground shader is packaged in the shipped mod");
        var manager = types.Single(t => t.Name == "DreamRunManager");
        check(new[] { "ResetWorld", "BeginReturn" }.All(name => manager.Methods.Single(m => m.Name == name).Body.Instructions
            .Select(i => i.Operand).OfType<MethodReference>().Any(m => m.DeclaringType.Name == "DreamAtmosphereController" && m.Name == "RestoreCurrent")),
            "World teardown and ordinary return release any interrupted render context");
        var local = atmosphere.Methods.Single(m => m.Name == "BeforeCamera").Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().Select(m => m.Name).ToArray();
        check(local.Contains("AtmosphereApplies") && local.Contains("GetMainCamera") && local.Contains("ReleaseStaleRender"),
            "Atmosphere requires the accepted local run/revision and main camera and releases an abandoned context first");
        var server = types.Single(t => t.Name == "DreamRunServer");
        var serverCalls = Calls(Nested(server));
        check(serverCalls.Any(m => m.Name == "Admin") && serverCalls.Any(m => m.Name == "Transaction") && serverCalls.Any(m => m.DeclaringType.Name == "DreamRunRules" && m.Name == "Advance"),
            "Debug floor assignment remains in the authenticated server transaction and normal advancement path");
        check(!types.Any(t => t.Name == "DreamArenaServer" || t.Name == "DreamArenaRunManager" || t.Name == "DreamArenaPersistence"),
            "Arenas introduce no parallel run, server or persistence lifecycle");
        var room = types.Single(t => t.Name == "DreamRoom");
        check(new[] { "OnDisable", "OnDestroy" }.All(name => room.Methods.Single(m => m.Name == name).Body.Instructions
            .Select(i => i.Operand).OfType<MethodReference>().Any(m => m.Name == "CancelPreparation")), "Both root disable and destruction explicitly cancel dungeon or arena preparation");
        var cancelCalls = room.Methods.Single(m => m.Name == "CancelPreparation").Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().Select(m => m.Name).ToArray();
        check(cancelCalls.Contains("StopCoroutine") && cancelCalls.Contains("Dispose"), "Cancellation stops the Unity coroutine and explicitly disposes its iterator");
        var cleanup = Calls(Nested(room));
        check(cleanup.Any(m => m.Name == "ReleaseResources") && cleanup.Any(m => m.Name == "Destroy") && cleanup.Any(m => m.Name == "HasNewerLoaded"),
            "Failed/stale preparation releases temporary geometry and cannot reenable an older floor over a newer one");
        var geometry = types.Single(t => t.Name == "DreamArenaGeometry");
        check(Calls(new[] { geometry }).Any(m => m.Name == "set_sharedMesh") && Calls(new[] { geometry }).Any(m => m.Name == "Destroy")
            && !Calls(new[] { geometry }).Any(m => m.DeclaringType.Name == "DreamArenaCatalog" && m.Name == "Dispose"),
            "Instance cleanup detaches and destroys its Mesh without disposing shared catalog resources");
        var weatherFields = atmosphere.Methods.Single(m => m.Name == "CacheWeather").Body.Instructions.Select(i => i.Operand).OfType<FieldReference>().Select(f => f.Name).ToArray();
        check(!weatherFields.Contains("renderWeather") && !weatherFields.Contains("hidden"), "Weather cache refresh cannot discard active renderer restoration snapshots");
    }
}
