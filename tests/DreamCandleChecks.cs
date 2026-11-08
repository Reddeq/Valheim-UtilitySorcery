using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Audio;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamCandleChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var markers = DreamSpawnPointCatalog.Current;
        foreach (int seed in new[] { 1, 195, 314159, -586851749, int.MinValue, int.MaxValue })
        {
            var layout = DreamFloorPlanner.GenerateAuthored(seed, 2, markers);
            check(layout.exitPropVersion == DreamExitPropCatalog.CandlePresentationVersion
                && DreamExitPropCatalog.IsCandle(layout.nextProp) && DreamExitPropCatalog.IsTotem(layout.wakeProp),
                "New floor persists the candle/totem pair: " + seed);
            var saved = DreamCodec.Encode(layout); DreamFloorPlanner.Validate(layout);
            check(DreamCodec.Encode(DreamCodec.Copy(layout)) == saved,
                "Candle layout roundtrip preserves every marker position/yaw and exit choice: " + seed);
            var invalid = DreamCodec.Copy(layout); invalid.nextProp = DreamCodec.Copy(layout.wakeProp);
            try { DreamExitPropCatalog.ValidateSaved(invalid); throw new Exception("Invalid candle accepted"); }
            catch (InvalidDataException) { check(true, "Presentation revision 3 requires a candle for descent"); }
        }
        var legacy = DreamFloorPlanner.GenerateAuthored(195, 1, markers);
        legacy.exitPropVersion = DreamExitPropCatalog.TotemPresentationVersion;
        legacy.nextProp = DreamCodec.Copy(DreamExitPropCatalog.Current.entries[0]);
        var before = DreamCodec.Encode(legacy); legacy = DreamCodec.Copy(legacy);
        DreamFloorPlanner.Validate(legacy);
        check(before == DreamCodec.Encode(legacy) && !DreamExitPropCatalog.IsCandle(legacy.nextProp),
            "Pre-candle revision 2 retains its exact saved descent prop without migration");
        var arena = DreamArenaPlanner.Generate(195, 2);
        DreamFloorPlanner.Validate(arena);
        check(DreamExitPropCatalog.IsCandle(arena.nextProp) && DreamExitPropCatalog.IsTotem(arena.wakeProp),
            "New arenas also persist the candle/totem pair without changing terrain generation");
        arena.exitPropVersion = 0; arena.nextProp = arena.wakeProp = null;
        var oldArena = DreamCodec.Encode(arena); arena = DreamCodec.Copy(arena); DreamFloorPlanner.Validate(arena);
        check(oldArena == DreamCodec.Encode(arena) && DreamFloorPlanner.SeedCheck(arena).EndsWith("True"),
            "Historical arena retains its native descent rune and exact reproducible geometry");
        var fade = new DreamCandleFade();
        check(!fade.Active && fade.Alpha(100) == 0 && !fade.ReadyToSend(100), "Idle presentation cannot black out the screen or send a request");
        check(fade.Begin(10) && !fade.Begin(11), "Repeated interaction cannot restart candle presentation");
        check(fade.Alpha(9) == 0 && Math.Abs(fade.Alpha(10.075f) - .5f) < .001f
            && fade.Alpha(10.2f) == 1, "Native canvas reaches full black within 150 ms without alpha overshoot");
        check(!fade.ReadyToSend(10.1f) && !fade.ReadyToSend(10.2f) && fade.ReadyToSend(10.22f),
            "Local-host generation waits for a fully black rendered frame, not the SFX tail");
        fade.Clear();
        check(!fade.Active && fade.Alpha(100) == 0 && !fade.ReadyToSend(100) && fade.Begin(100),
            "Denial, rollback and teardown can release the fade and start a later transition");
        using (var resource = typeof(DreamCandleFade).Assembly.GetManifestResourceStream("UtilitySorcery.Dreams.CandleBlow"))
        using (var bytes = new MemoryStream())
        {
            check(resource != null, "Candle blow is embedded in the shipped mod");
            resource.CopyTo(bytes); var pcm = WavPcm16.Decode(bytes.ToArray());
            double duration = (double)pcm.Samples.Length / pcm.SampleRate / pcm.Channels;
            check(pcm.Channels == 1 && pcm.SampleRate == 44100 && Math.Abs(duration - .54) < .001,
                "SFX is standard 44.1 kHz mono PCM, trimmed from 3.482 s to 0.54 s");
            check(Math.Abs(pcm.Samples[0]) < .0001 && Math.Abs(pcm.Samples.Last()) < .001
                && pcm.Samples.Max(s => Math.Abs(s)) < 1,
                "SFX has softened boundaries and no full-scale clipping");
        }
        using var assembly = AssemblyDefinition.ReadAssembly(typeof(DreamCandleFade).Assembly.Location);
        System.Collections.Generic.IEnumerable<TypeDefinition> All(TypeDefinition type) => new[] { type }.Concat(type.NestedTypes.SelectMany(All));
        var types = assembly.MainModule.Types.SelectMany(All).ToArray();
        MethodReference[] Calls(MethodDefinition method) => method.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().ToArray();
        var manager = types.Single(t => t.Name == "DreamRunManager");
        var action = manager.Methods.Single(m => m.Name == "Action");
        var calls = Calls(action);
        check(Array.FindIndex(calls, c => c.Name == "Checkpoint") < Array.FindIndex(calls, c => c.Name == "SetLit")
            && Array.FindIndex(calls, c => c.Name == "SetLit") < Array.FindIndex(calls, c => c.Name == "Request")
            && calls.Any(c => c.Name == "PlayCandleBlow") && !calls.Any(c => c.DeclaringType.Name == "DreamMusicController"),
            "Checkpoint succeeds before the unified sound/light/fade event and the deferred request");
        foreach (string path in new[] { "ResetWorld", "BeginReturn", "SuspendAndReturn", "Receive" })
            check(Calls(manager.Methods.Single(m => m.Name == path)).Any(c => c.Name == "RestoreDescent"),
                "Existing recovery/completion path restores the candle presentation: " + path);
        var candle = types.Single(t => t.Name == "DreamCandle");
        check(!candle.Methods.Where(m => m.HasBody).SelectMany(Calls).Any(c => c.DeclaringType.Name == "ZNetView"
            || c.DeclaringType.Name == "Fireplace" || c.DeclaringType.Name == "WearNTear" || c.DeclaringType.Name == "ItemDrop"),
            "Projected candle has no network, fuel, item or destruction lifecycle");
        check(Calls(manager.Methods.Single(m => m.Name == "PlayCandleBlow")).Any(c => c.Name == "PlayOneShot"),
            "Blow sound is one-shot on the run manager, independent of room teardown");
        check(types.Single(t => t.Name == "CandleBlackScreen").Methods.Any(m => m.Name == "Postfix"),
            "Fast fade extends the verified native Hud.UpdateBlackScreen canvas");
    }
}
