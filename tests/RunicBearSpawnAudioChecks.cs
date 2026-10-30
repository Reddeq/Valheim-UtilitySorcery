using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Configuration;
using HarmonyLib;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Audio;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Creatures;
using UnityEngine;

internal static class RunicBearSpawnAudioChecks
{
    internal static void Run(Action<bool, string> check)
    {
        check(!RunicBearSpawning.Roll(0, 0) && RunicBearSpawning.Roll(100, 100), "bear spawn: 0/100 percent remain exact at RNG endpoints");
        check(Enumerable.Range(0, 10000).Count(i => RunicBearSpawning.Roll(25, i / 100f)) == 2500,
            "bear spawn: 25 percent replaces precisely one quarter of the sampled probability domain");
        check(!RunicBearSpawning.Roll(float.NaN, 0) && !RunicBearSpawning.Roll(float.PositiveInfinity, 0), "bear spawn: invalid chance never replaces a creature");
        check(RunicBearSpawning.NativeRow("Bjorn DAY", Heightmap.Biome.BlackForest)
            && RunicBearSpawning.NativeRow("Bjorn NIGHT", Heightmap.Biome.BlackForest)
            && !RunicBearSpawning.NativeRow("Mod Bjorn", Heightmap.Biome.BlackForest)
            && !RunicBearSpawning.NativeRow("Bjorn DAY", Heightmap.Biome.Meadows), "bear spawn: only native day/night Black Forest rows qualify");
        check(RunicBearSpawning.RunicPrefab(SorceryPrefabIds.Creatures.RunicBear.GetStableHashCode())
            && RunicBearSpawning.RunicPrefab(SorceryPrefabIds.Creatures.RunicBearSleeping.GetStableHashCode())
            && !RunicBearSpawning.RunicPrefab("Bjorn".GetStableHashCode()), "bear spawn: extra count includes both saved Runic Bear IDs without double counting ordinary Bjorn");
        NativeIntegration(check);
        SoundState(check);
        AudioAndConfig(check);
    }
    private static void NativeIntegration(Action<bool, string> check)
    {
        using var native = ModuleDefinition.ReadModule(typeof(SpawnSystem).Assembly.Location);
        var type = native.Types.Single(t => t.Name == "SpawnSystem");
        var method = type.Methods.Single(m => m.Name == "Spawn");
        var original = ReadInstructions(method);
        var patched = RunicBearNaturalSpawn.Transpiler(original).ToList();
        check(patched.Count == original.Count + 5 && patched.Count(i => i.operand is MethodInfo m
            && m.Name == nameof(RunicBearSpawning.SelectPrefab)) == 1,
            "bear spawn: actual installed Spawn IL accepts one stack-only prefab selector");
        original = ReadInstructions(type.Methods.Single(m => m.Name == "UpdateSpawnList"));
        var originalCount = original.Count;
        patched = RunicBearNaturalLimits.Transpiler(original).ToList();
        check(patched.Count == originalCount + 8 && patched.Count(i => i.operand is MethodInfo m
            && m.DeclaringType == typeof(RunicBearSpawning)) == 2,
            "bear spawn: actual installed UpdateSpawnList routes both population and distance checks");
        foreach (var broken in new[] { 0, 1 })
        {
            var rejected = false;
            try
            {
                if (broken == 0) RunicBearNaturalSpawn.Transpiler(Array.Empty<CodeInstruction>()).ToList();
                else RunicBearNaturalLimits.Transpiler(Array.Empty<CodeInstruction>()).ToList();
            }
            catch (InvalidOperationException) { rejected = true; }
            check(rejected, "bear spawn: changed native IL fails explicitly instead of silently bypassing limits: " + broken);
        }
        check(method.Body.Instructions.Any(i => i.Operand is MethodReference m && m.Name == "SetLevel")
            && method.Body.Instructions.Any(i => i.Operand is MethodReference m && m.Name == "SetEventCreature"),
            "bear spawn: native post-instantiation level and event setup are present and untouched");
        using var mod = ModuleDefinition.ReadModule(typeof(ModConstants).Assembly.Location);
        check(!mod.Types.Any(t => t.Name == "RunicBearCaveSpawn"), "bear spawn: no CreatureSpawner cave replacement patch remains");
        var create = mod.Types.Single(t => t.Name == "RunicBearContent").Methods.Single(m => m.Name == "Create");
        check(create.Body.Instructions.Any(i => i.Operand is FieldReference f && f.Name == "m_name"), "bear spawn: localized creature name assignment survives cloning");
    }
    // Read the installed IL without running Harmony's Mono-specific detour bootstrap
    // in the .NET test runner. Resolve actual member tokens; keep other operands intact.
    private static System.Collections.Generic.List<CodeInstruction> ReadInstructions(MethodDefinition method)
    {
        var codes = typeof(OpCodes).GetFields(BindingFlags.Static | BindingFlags.Public)
            .Where(f => f.FieldType == typeof(System.Reflection.Emit.OpCode))
            .Select(f => (System.Reflection.Emit.OpCode)f.GetValue(null)).ToDictionary(o => o.Value);
        return method.Body.Instructions.Select(i =>
        {
            object operand = i.Operand;
            if (operand is MethodReference m) operand = typeof(SpawnSystem).Module.ResolveMethod(m.MetadataToken.ToInt32());
            else if (operand is FieldReference f) operand = typeof(SpawnSystem).Module.ResolveField(f.MetadataToken.ToInt32());
            return new CodeInstruction(codes[i.OpCode.Value], operand);
        }).ToList();
    }
    private static void SoundState(Action<bool, string> check)
    {
        var s = new RunicBearRingSoundState();
        check(s.Observe(1, 1, 0, 100) && !s.Launch(1, 0, 100), "bear audio: telegraph starts without an impulse");
        check(s.Observe(1, 1, 0, 106) && !s.Launch(1, 0, 106), "bear audio: native slam wait retains preparation without early launch");
        check(s.Observe(1, 2, 108, 107) && !s.Launch(2, 108, 107), "bear audio: scheduled launch waits for its actual timestamp");
        check(s.Launch(2, 108, 108) && !s.Launch(2, 108, 108.1), "bear audio: one impulse per volley across repeated frames");
        s.Observe(1, 2, 108, 108.2);
        check(!s.Launch(2, 108, 108.2), "bear audio: repeated RPC/ZDO revision never replays impulse");
        s.Close();
        check(!s.Observe(1, 1, 0, 109) && !s.Observe(0, 1, 0, 109), "bear audio: closed or older cast cannot restart a hum after cancellation/owner change");
        check(s.Observe(2, 1, 0, 110), "bear audio: next cast works after cancellation");
        check(!s.Observe(2, 0, 0, 111) && !s.Observe(2, 2, 111, 111), "bear audio: phase zero cannot be revived by a delayed launch");
        s = new RunicBearRingSoundState();
        check(s.Observe(9, 2, 100, 102) && !s.Launch(2, 100, 102), "bear audio: late observer reconstructs flight without replaying historical impulse");
        s = new RunicBearRingSoundState();
        check(s.Observe(9, 2, 100, 100.2) && s.Launch(2, 100, 100.2), "bear audio: a newly observed launch tolerates normal network delay");
    }
    private static void AudioAndConfig(Action<bool, string> check)
    {
        var assembly = typeof(ModConstants).Assembly;
        foreach (var resource in new[] { SorceryAssets.Audio.TelekinesisLoop, SorceryAssets.Audio.Impulse, SorceryAssets.Audio.RunicDeerAmbient })
        {
            using var input = assembly.GetManifestResourceStream(resource);
            check(input != null, "bear audio: shipped resource present: " + resource);
            using var memory = new MemoryStream(); input.CopyTo(memory);
            var pcm = WavPcm16.Decode(memory.ToArray());
            check(pcm.Samples.Length > 0, "bear audio: real embedded WAV decodes: " + resource);
            if (resource != SorceryAssets.Audio.RunicDeerAmbient) continue;
            var lowered = RunicBearAmbient.LowerDeer(pcm);
            check(Math.Abs(lowered.Length / (double)pcm.Samples.Length - 1 / (double)RunicBearAmbient.DeerPlaybackRate) < 0.0001,
                "bear audio: actual deer recording becomes one third longer at 75 percent speed");
            check(lowered.All(v => float.IsFinite(v) && Math.Abs(v) <= 1), "bear audio: resampling keeps real PCM finite and unclipped");
        }
        var sine = Enumerable.Range(0, 4000).Select(i => (float)Math.Sin(2 * Math.PI * 100 * i / 8000)).ToArray();
        var slow = RunicBearAmbient.LowerDeer(new Pcm16AudioData(sine, 1, 8000));
        var crossings = Enumerable.Range(1, 3999).Count(i => slow[i - 1] <= 0 && slow[i] > 0);
        check(crossings == 38, "bear audio: 100 Hz reference becomes approximately 75 Hz without source pitch dependence");
        var fallback = RunicBearAmbient.CreateSamples();
        check(fallback.All(v => float.IsFinite(v) && Math.Abs(v) < 0.5) && Math.Abs(fallback[0] - fallback[^1]) < 0.02,
            "bear audio: emergency procedural fallback stays quiet, finite and seamless");
        var file = new ConfigFile(Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".cfg"), false) { SaveOnConfigSet = false };
        var config = new RunicBearConfig(file);
        check(config.SpawnChance.Value == 25 && config.AmbientSoundEnabled.Value && config.AmbientSoundDistance.Value == 30
            && config.AmbientSoundVolume.Value == 0.35f && config.RingSoundVolume.Value == 0.4f, "bear config: requested defaults are registered");
        foreach (var entry in new ConfigEntryBase[] { config.AmbientSoundEnabled, config.AmbientSoundDistance, config.AmbientSoundVolume, config.RingSoundVolume })
            check(entry.Definition.Section == SorceryConfigSections.RunicBearVisual && entry.Description.Tags.Length == 0
                && ConfigReloadValidation.Timing(entry.Definition) == ConfigApplyTiming.Immediate, "bear config: local audio applies immediately: " + entry.Definition.Key);
        var parsed = ConfigReloadValidation.Parse("[RunicBearVisual]\nAmbientSoundDistance = 18\nAmbientSoundVolume = 0.2\nRingSoundVolume = 0.1", file, _ => true);
        check(parsed.Count == 3 && (float)parsed[config.AmbientSoundVolume.Definition] == 0.2f, "bear config: actual hot reload preflight accepts audio settings");
    }
}
