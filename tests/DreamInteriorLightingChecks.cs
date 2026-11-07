using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization.Json;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamInteriorLightingChecks
{
    internal static void Run(Action<bool, string> check)
    {
        foreach (var name in new[] { "DreamFloor-v1", "DreamFloor-v2", "DreamFloor-v3-ForestCrypt", "DreamFloor-v3-SunkenCrypt" })
        {
            using var stream = typeof(DreamInteriorLightingChecks).Assembly.GetManifestResourceStream(name + ".json");
            var layout = (DreamFloorLayout)new DataContractJsonSerializer(typeof(DreamFloorLayout)).ReadObject(stream);
            DreamFloorPlanner.Validate(layout);
            var before = DreamCodec.Encode(layout);
            var environment = DreamInteriorProfile.EnvironmentName(layout);
            check(environment == (name == "DreamFloor-v2" || name.EndsWith("SunkenCrypt") ? "SunkenCrypt" : "Crypt"), name + " selects its native interior environment");
            check(DreamCodec.Encode(layout) == before, name + " lighting lookup preserves every serialized layout field");
        }
        var themes = new HashSet<string>();
        for (int seed = 0; seed < 12; seed++)
        {
            var layout = DreamFloorPlanner.Generate(seed, 1);
            var environment = DreamInteriorProfile.EnvironmentName(layout); themes.Add(environment);
            check(environment == (DreamFloorPlanner.Definition(layout.rooms[0].room).sunken ? "SunkenCrypt" : "Crypt"),
                "Current generator seed " + seed + " selects lighting from the saved room theme");
        }
        check(themes.SetEquals(new[] { "Crypt" }), "Generator 13 selects ForestCrypt lighting; historical fixtures retain both themes");
        check(DreamInteriorProfile.EnvironmentName(new DreamFloorLayout { kind = DreamFloorKind.Arena, dungeon = null }) == null,
            "Arena retains its own atmosphere without reading dungeon rooms");

        using var mod = AssemblyDefinition.ReadAssembly(typeof(DreamInteriorProfile).Assembly.Location);
        IEnumerable<TypeDefinition> Nested(TypeDefinition t) => new[] { t }.Concat(t.NestedTypes.SelectMany(Nested));
        var types = mod.MainModule.Types.SelectMany(Nested).ToArray();
        var atmosphere = types.Single(t => t.Name == "DreamAtmosphereController");
        MethodReference[] Calls(string method) => atmosphere.Methods.Single(m => m.Name == method).Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().ToArray();
        var apply = Calls("ApplyInteriorValues");
        var restore = Calls("RestoreValues").Select(m => m.FullName).ToHashSet();
        check(apply.Where(m => m.Name.StartsWith("set_")).All(m => restore.Contains(m.FullName)),
            "Every interior render-state setter has a matching restoration setter in the shared scope");
        var fields = atmosphere.Methods.Single(m => m.Name == "ApplyInteriorValues").Body.Instructions.Select(i => i.Operand).OfType<FieldReference>().ToArray();
        check(new[] { "m_ambColorNight", "m_fogColorNight", "m_fogDensityNight", "m_lightIntensityNight", "m_sunColorNight", "m_fogColorSunNight" }
            .All(name => fields.Any(f => f.DeclaringType.Name == "EnvSetup" && f.Name == name)),
            "Interior lighting reads ambient, fog, sunlight and shader colors from the real EnvSetup");
        check(!fields.Any(f => f.DeclaringType.Name == "EnvSetup" && f.Name.Contains("Day"))
            && !apply.Any(m => m.Name.Contains("DayFraction") || m.Name.Contains("TimeOfDay")),
            "Interior lighting is independent of the outside day/night blend");
        check(apply.Any(m => m.Name == "set_reflectionIntensity") && apply.Any(m => m.Name == "set_intensity"),
            "Interior profile controls directional light and outdoor sky reflections separately");
        var room = types.Single(t => t.Name == "DreamRoom");
        var dungeonIterator = (TypeReference)room.Methods.Single(m => m.Name == "PrepareDungeon").CustomAttributes
            .Single(a=>a.AttributeType.Name=="IteratorStateMachineAttribute").ConstructorArguments[0].Value;
        check(dungeonIterator.Resolve().Methods.Single(m=>m.Name=="MoveNext").Body.Instructions.Select(i => i.Operand).OfType<MethodReference>()
            .Any(m => m.Name == "Prepare" && m.DeclaringType.Name == atmosphere.Name), "Accepted dungeon floors attach the shared atmosphere controller");
        var shafts = atmosphere.NestedTypes.Single(t => t.Name == "InteriorSunShafts");
        var shaftCalls = shafts.Methods.Single(m => m.Name == "Prefix").Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().ToArray();
        check(shaftCalls.Any(m => m.Name == "Blit") && shaftCalls.Any(m => m.Name == "AtmosphereApplies") && shaftCalls.Any(m => m.Name == "GetMainCamera")
            && !shaftCalls.Any(m => m.Name == "set_enabled"), "Sun-shaft bypass is local and run-scoped and does not churn component materials");
        var manager = types.Single(t => t.Name == "DreamRunManager");
        check(manager.Methods.Single(m => m.Name == "AtmosphereApplies").Body.Instructions.Select(i => i.Operand).OfType<MethodReference>()
            .Any(m => m.Name == "get_MusicApplies"), "Atmosphere shares the local, living, enabled client-run gate with music");
        check(!types.Where(t => t.Name.StartsWith("DreamAtmosphere") || t.Name == "DreamInteriorProfile").SelectMany(t => t.Methods).Where(m => m.HasBody)
            .SelectMany(m => m.Body.Instructions).Select(i => i.Operand).OfType<MethodReference>()
            .Any(m => m.Name == "SetForceEnvironment" || m.Name == "QueueEnvironment" || m.Name == "SetDebugTime"),
            "Interior rendering never changes world weather or time");
    }
}
