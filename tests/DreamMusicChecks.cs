using System;
using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamMusicChecks
{
    internal static void Run(Action<bool, string> check)
    {
        check(DreamEncounterMusic.Asset(DreamEncounterKind.Campfire) == DreamEncounterMusic.CampfireFile,
            "Campfire selects the supplied harp recording");
        check(DreamEncounterMusic.Asset(DreamEncounterKind.Merchant) == DreamEncounterMusic.HaldorClipId
            && DreamEncounterMusic.Asset(DreamEncounterKind.Craftsman) == DreamEncounterMusic.HaldorClipId,
            "Both NPC encounter kinds retain vanilla Haldor music");
        check(DreamEncounterMusic.Assets.SequenceEqual(new[] { DreamEncounterMusic.HaldorClipId }),
            "Only native clip IDs enter SoftReference loading; the harp uses local audio loading");
        var playback = new DreamMusicPlayback();
        check(!playback.Update(false, false, false), "Ordinary world never acquires dream music ownership");
        check(playback.Update(true, false, false) && !playback.Playing, "Entry suppresses biome music while OGG loads");
        check(playback.Update(true, true, true) && playback.Playing, "Loaded track plays even when the native source was silent");
        foreach (var transition in new[] { "Dungeon to Dungeon", "Dungeon to Arena", "Arena to Dungeon", "Arena to Arena" })
            check(playback.Update(true, true, false) && playback.Playing, transition + " retains music ownership");
        check(playback.Update(false, true, false) && !playback.Playing, "Wake/death retains exclusive ownership until fade completes");
        check(!playback.Update(false, true, true), "After fade the normal selector regains ownership");
        check(playback.Update(true, false, true) && !playback.Playing, "Missing/corrupt audio remains silent instead of selecting biome music");
        check(playback.Update(true, false, true), "Failed audio remains suppressed throughout the dream");
        playback.Clear();
        check(!playback.Owned && !playback.Playing, "Disconnect, disable and world reset release ownership immediately");
        check(playback.Update(true, true, true) && playback.Playing, "A resumed dream can acquire a fresh native source");

        Func<bool, bool, bool, bool, bool> advance = playback.AdvanceIntro;
        check(!advance(true, false, false, false), "Loading cannot finish an intro which has not played");
        check(!advance(true, true, true, false), "The intro plays before the loop");
        check(!advance(true, true, false, true), "An explicit stop is not natural intro completion");
        check(!advance(true, false, true, false), "Safe-room playback preserves intro progress");
        check(!advance(true, true, true, false), "Leaving a safe room resumes the intro instead of repeating it");
        check(advance(true, true, false, false) && playback.IntroCompleted, "Natural intro end switches to the main loop exactly once");
        check(!advance(true, true, false, false) && !advance(true, false, true, false) && playback.IntroCompleted,
            "Floor transitions and safe rooms do not restart a completed intro");
        check(!advance(false, true, false, false) && !playback.IntroCompleted, "Leaving the dream resets the intro");
        check(!advance(true, true, true, false) && advance(true, true, false, false),
            "Entering through the bed again replays the intro even for the same saved dream");
        playback.Clear();
        check(!advance(true, true, false, false) && !playback.IntroCompleted, "Session reset forgets the previous intro playback");

        using var mod = AssemblyDefinition.ReadAssembly(typeof(DreamMusicPlayback).Assembly.Location);
        IEnumerable<TypeDefinition> Nested(TypeDefinition t) => new[] { t }.Concat(t.NestedTypes.SelectMany(Nested));
        var types = mod.MainModule.Types.SelectMany(Nested).ToArray();
        var controller = types.Single(t => t.Name == "DreamMusicController");
        check(controller.Fields.Any(f => f.Name == "IntroFile" && (string)f.Constant == "Audio/the_northern_path_intro.ogg")
            && controller.Fields.Any(f => f.Name == "TrackFile" && (string)f.Constant == "Audio/the_northern_path_seamless_loop.ogg"),
            "Main music loads the separate one-shot intro and seamless loop files");
        var instructions = Nested(controller).SelectMany(t => t.Methods).Where(m => m.HasBody).SelectMany(m => m.Body.Instructions).ToArray();
        var calls = instructions.Select(i => i.Operand).OfType<MethodReference>().ToArray();
        check(!controller.Methods.Single(m => m.Name == "Select").Body.Instructions.Select(i => i.Operand).OfType<MethodReference>()
            .Any(m => m.Name == "get_RunId" && m.DeclaringType.Name == "DreamRunManager"),
            "Intro playback does not depend on the saved dream ID");
        check(calls.Any(m => m.Name == "AdvanceIntro") && calls.Any(m => m.Name == "get_IntroCompleted")
            && calls.Any(m => m.Name == "set_loop") && calls.Any(m => m.Name == "Play" && m.DeclaringType.Name == "AudioSource"),
            "Native source plays the intro once, then hands off to the loop without another fade");
        check(!calls.Any(m => m.Name == "AddComponent" || m.Name == "Create" && m.DeclaringType.Name == "AudioClip" || m.Name == "SetData"),
            "Dream music creates no AudioSource or full PCM buffer; native MusicMan owns playback");
        check(!instructions.Where(i => i.OpCode.Code == Mono.Cecil.Cil.Code.Stsfld).Select(i => i.Operand).OfType<FieldReference>()
            .Any(f => f.Name == "m_masterMusicVolume" || f.Name == "ContinousMusic"), "Dream music preserves master volume, trance ducking and continuous-music settings");
        check(!calls.Any(m => m.DeclaringType.Name == "PlayerPrefs" || m.Name == "SetSFXVolume"), "Dream music writes no saved settings or SFX volume");
        check(calls.Any(m => m.Name == "set_streamAudio") && calls.Any(m => m.Name == "Dispose") && calls.Any(m => m.Name == "Destroy"),
            "Local music uses Unity streaming and explicitly releases request and clip resources");
        check(controller.NestedTypes.Any(t => t.Name == "KeepLooping") && controller.NestedTypes.Any(t => t.Name == "BlockOtherTracks"),
            "Native stops and competing music starts have dream ownership guards");
        var dispose = controller.Methods.Single(m => m.Name == "DisposeRequest");
        check(dispose.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().Count(m => m.Name == "Dispose") == 3,
            "World teardown disposes intro, loop and harp audio requests");
        var release = controller.Methods.Single(m => m.Name == "ReleaseClip");
        check(release.Body.Instructions.Select(i => i.Operand).OfType<FieldReference>().Any(f => f.Name == "introClip")
            && controller.Methods.Single(m => m.Name == "IsOurClip").Body.Instructions.Select(i => i.Operand).OfType<FieldReference>().Any(f => f.Name == "introClip"),
            "Intro clip participates in native source detachment and resource cleanup");
        check(release.Body.Instructions.Select(i => i.Operand).OfType<FieldReference>().Any(f => f.Name == "campfireClip")
            && controller.Methods.Single(m => m.Name == "IsOurClip").Body.Instructions.Select(i => i.Operand).OfType<FieldReference>().Any(f => f.Name == "campfireClip"),
            "Harp clip participates in native source detachment and resource cleanup");
        check(!controller.Methods.Single(m => m.Name == "FailCampfire").Body.Instructions.Select(i => i.Operand).OfType<FieldReference>()
            .Any(f => f.Name == "failed"), "Harp failure cannot mark the dungeon track as failed");
        var manager = types.Single(t => t.Name == "DreamRunManager");
        var receive = manager.Methods.Single(m => m.Name == "Receive").Body.Instructions;
        int entryReset = receive.ToList().FindIndex(i => i.Operand is MethodReference m && m.Name == "ResetCurrent" && m.DeclaringType.Name == controller.Name);
        check(entryReset >= 3 && (string)receive[entryReset - 3].Operand == "enter"
            && receive[entryReset - 1].Operand is Mono.Cecil.Cil.Instruction skip && skip.Offset > receive[entryReset].Offset,
            "Accepted bed entry restarts music from the intro; floor transitions skip that restart");
        check(!manager.Methods.Single(m => m.Name == "Action").Body.Instructions.Select(i => i.Operand).OfType<MethodReference>()
            .Any(m => m.DeclaringType.Name == controller.Name),
            "Candle interaction never stops, pauses or restarts the dream music controller");
        check(!calls.Any(m => m.DeclaringType.Name == "DreamCandleFade" || m.DeclaringType.Name == "DreamTeleportService" && m.Name == "get_CandleFade")
            && !instructions.Select(i => i.Operand).OfType<FieldReference>().Any(f => f.Name == "CandleFade"),
            "Candle blackout cannot suppress music playback or clear its native queue");
        check(manager.Methods.Single(m => m.Name == "ResetWorld").Body.Instructions.Select(i => i.Operand).OfType<MethodReference>()
            .Any(m => m.Name == "ResetCurrent" && m.DeclaringType.Name == controller.Name), "World teardown resets dream music before releasing the run");
        var applies = manager.Methods.Single(m => m.Name == "get_MusicApplies");
        check(!applies.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().Any(m => m.Name == "Inside"),
            "Music does not depend on floor bounds during teleport transitions");
    }
}
