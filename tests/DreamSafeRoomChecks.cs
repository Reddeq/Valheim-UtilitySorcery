using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamSafeRoomChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var markers = DreamSpawnPointCatalog.Current;
        DreamFloorLayout sample = null;
        DreamFloorContent sampleContent = null;
        int retries = 0, capMarkers = 0;
        for (int index = 0; index < 1000; index++)
        {
            int seed = unchecked(index * -1640531527);
            var layout = DreamFloorPlanner.Generate(seed, 1);
            var content = DreamLootPlanner.Generate(layout);
            DreamFloorPlanner.Validate(layout); DreamFloorContent.Validate(content, layout);
            var fire = content.encounter;
            bool valid = layout.generator == DreamFloorPlanner.AuthoredGeneratorVersion && content.version == 5 && fire?.kind == DreamEncounterKind.Campfire
                && fire.offers.Count == 0
                && markers.Points(layout, DreamMarkerType.Merchant).Concat(markers.Points(layout, DreamMarkerType.Craftsman))
                    .Any(p => p.room == fire.room && p.id == fire.marker && p.position.Equals(fire.position) && p.yaw == fire.yaw)
                && !DreamPopulationPlanner.Reserved(layout, fire.room, layout.spawnRoom)
                && !DreamPopulationPlanner.Reserved(layout, fire.room, layout.nextRoom)
                && !DreamPopulationPlanner.Reserved(layout, fire.room, layout.wakeRoom)
                && content.finds.All(f => !DreamPopulationPlanner.Reserved(layout, f.room, fire.room))
                && content.enemies.All(e => !DreamPopulationPlanner.Reserved(layout, e.room, fire.room))
                && content.enemies.Count >= 1
                && content.finds.Count(f => f.guaranteed) == 3
                && content.finds.Any(f => f.guaranteed && f.category == DreamLootCategory.Food && f.tier == 1)
                && content.finds.Any(f => f.guaranteed && f.category == DreamLootCategory.Weapon && f.tier == 1);
            if (!valid) throw new Exception("First-floor safe-room invariant failed seed=" + seed);
            var loaded = DreamCodec.Copy(content);
            DreamFloorContent.Validate(loaded, DreamCodec.Copy(layout));
            if (DreamCodec.Encode(loaded) != DreamCodec.Encode(content)
                || DreamCodec.Encode(DreamLootPlanner.Generate(layout)) != DreamCodec.Encode(content))
                throw new Exception("Campfire decision changed on replay seed=" + seed);
            if (layout.attempt > 0) retries++;
            if (fire.room >= layout.rooms.Count) capMarkers++;
            if (sample == null) { sample = layout; sampleContent = content; }
        }
        check(true, "1000 signed first-floor seeds: exactly one saved campfire on NPC markers, exclusive room/caps, food/weapon/enemy guarantees and deterministic round trips; retries=" + retries + " cap markers=" + capMarkers);
        foreach (int seed in new[] { int.MinValue, int.MaxValue, -1 })
        { var layout = DreamFloorPlanner.Generate(seed, 1); DreamFloorContent.Validate(DreamLootPlanner.Generate(layout), layout); }
        check(true, "First-floor guarantees hold at signed seed boundaries");

        var later = Enumerable.Range(0, 64).Select(seed => DreamFloorPlanner.Generate(seed, 2))
            .First(layout => DreamEncounter.CampfirePoints(layout, markers).Count > 0);
        later.generator = 14; later.encounterPlan = 0;
        int fires = 0, merchants = 0, craftsmen = 0;
        for (int seed = 0; seed < 1000; seed++)
        {
            later.seed = seed;
            var old = DreamCodec.Copy(later); old.generator = 13;
            var before = DreamEncounter.Generate(old, markers);
            var after = DreamEncounter.Generate(later, markers);
            if (before != null && (after == null || DreamCodec.Encode(before) != DreamCodec.Encode(after)))
                throw new Exception("Historical NPC roll or stock changed seed=" + seed);
            if (before == null && after != null && after.kind != DreamEncounterKind.Campfire)
                throw new Exception("New roll replaced an old no-NPC result with a trader.");
            if (after?.kind == DreamEncounterKind.Campfire) fires++;
            if (after?.kind == DreamEncounterKind.Merchant) merchants++;
            if (after?.kind == DreamEncounterKind.Craftsman) craftsmen++;
        }
        check(fires >= 150 && fires <= 250 && merchants > 0 && craftsmen > 0 && DreamLootCatalog.Current.campfireChance == .2,
            "1000 later-floor rolls retain exact Merchant/Craftsman results and stock, add the 20% balance roll; fires=" + fires + " merchants=" + merchants + " craftsmen=" + craftsmen);
        var missing = DreamSpawnPointCatalog.Load(markers.Json());
        foreach (var room in missing.rooms) room.markers.RemoveAll(m => m.Allows(DreamMarkerType.Merchant) || m.Allows(DreamMarkerType.Craftsman));
        check(!DreamPopulationPlanner.Plan(DreamCodec.Copy(sample), missing), "No valid NPC room rejects the configuration instead of dropping the required fire");
        var optional = DreamCodec.Copy(sample); optional.floor = 2;
        optional.seed = Enumerable.Range(0, 1000).First(seed => {
            optional.seed = seed; return DreamEncounter.Kind(optional, missing) == DreamEncounterKind.Campfire; });
        check(!DreamPopulationPlanner.Plan(optional, missing), "A rolled later-floor campfire also rejects a configuration without NPC rooms");
        try { DreamEncounter.Generate(sample); throw new Exception("Campfire accepted missing authored markers."); }
        catch (InvalidOperationException) { check(true, "Campfire never falls back to a random unmarked room or position"); }
        check((int)DreamEncounterKind.Merchant == 0 && (int)DreamEncounterKind.Craftsman == 1 && (int)DreamEncounterKind.Campfire == 2,
            "Persisted encounter IDs retain historical Merchant/Craftsman values");
        var bad = DreamCodec.Copy(sampleContent); bad.encounter = null;
        Reject(() => DreamFloorContent.Validate(bad, sample), check, "Saved generator 14 first floor rejects a missing campfire");
        bad = DreamCodec.Copy(sampleContent); bad.encounter.offers.Add(new DreamOffer());
        Reject(() => DreamFloorContent.Validate(bad, sample), check, "Campfire cannot carry merchant offers");
        var oldLayout = DreamCodec.Copy(sample); oldLayout.generator = 13;
        var oldContent = DreamAuthoredContent.Generate(oldLayout, markers);
        string oldBytes = DreamCodec.Encode(oldContent);
        DreamFloorContent.Validate(DreamCodec.Copy(oldContent), DreamCodec.Copy(oldLayout));
        check(oldContent.version == 3 && oldContent.encounter?.kind != DreamEncounterKind.Campfire
            && DreamCodec.Encode(DreamCodec.Copy(oldContent)) == oldBytes, "Generator 13/content 3 remains loadable without adding a fire or changing old decisions");
        foreach (int version in new[] { 8, 9, 10, 11, 12 })
        {
            var run = DreamPopulationChecks.Fixture<DreamRun>("DreamRun-v" + version);
            string bytes = DreamCodec.Encode(run.content);
            DreamPersistence.ValidateRun(run); DreamRunRules.RecoverAfterRestart(run); DreamContentPlacement.Resolve(run);
            check(bytes == DreamCodec.Encode(run.content), "Historical generator " + version + " keeps exact persisted encounters after restart");
        }
        var safe = sampleContent.encounter;
        foreach (int section in Enumerable.Range(0, DreamPopulationPlanner.SectionCount(sample))
            .Where(i => DreamPopulationPlanner.Reserved(sample, i, safe.room)))
        {
            var placed = DreamPopulationPlanner.Placement(sample, section);
            var bounds = DreamSpawnPointCatalog.AuthoringBounds(DreamFloorPlanner.Definition(placed.room));
            var center = DreamFloorPlanner.P((bounds.min.x + bounds.max.x) / 2, (bounds.min.y + bounds.max.y) / 2, (bounds.min.z + bounds.max.z) / 2);
            var point = DreamFloorPlanner.Add(placed.position, DreamFloorPlanner.Rotate(center, placed.turn));
            check(DreamSafeRoom.Contains(sample, safe.room, point), "Rotated encounter section " + section + " belongs to the safe room reservation");
        }
        // Explicitly exercise an attached cap and all four room turns, including
        // the case where the encounter marker belongs to the cap itself.
        var cap = sample.caps[0];
        foreach (int turn in Enumerable.Range(0, 4))
        {
            var placed = new DreamPlacement { room = sample.rooms[cap.room].room, turn = turn,
                position = DreamFloorPlanner.P(73, 6, -91) };
            var geometry = new DreamFloorLayout { generator = 14, catalog = sample.catalog,
                rooms = new List<DreamPlacement> { placed },
                caps = new List<DreamCap> { new DreamCap { room = 0, port = cap.port, template = cap.template } } };
            var extension = DreamPopulationPlanner.Placement(geometry, 1);
            var box = DreamSpawnPointCatalog.AuthoringBounds(DreamFloorPlanner.Definition(extension.room));
            var center = DreamFloorPlanner.P((box.min.x + box.max.x) / 2, (box.min.y + box.max.y) / 2, (box.min.z + box.max.z) / 2);
            var world = DreamFloorPlanner.Add(extension.position, DreamFloorPlanner.Rotate(center, extension.turn));
            check(DreamSafeRoom.Contains(geometry, 0, world) && DreamSafeRoom.Contains(geometry, 1, world),
                "Room/cap encounter membership includes translated attached cap at turn " + turn);
        }
        check(!DreamSafeRoom.Contains(sample, safe.room, DreamFloorPlanner.Add(sample.bounds.max, DreamFloorPlanner.P(100, 100, 100)))
            && !DreamSafeRoom.Contains(sample, -1, safe.position), "Room membership rejects points outside saved geometry and invalid section IDs");
        CheckMusic(check);
        CheckNativeIntegration(check);
    }
    private static void Reject(Action action, Action<bool, string> check, string label)
    { try { action(); } catch (InvalidDataException) { check(true, label); return; } throw new Exception("FAIL: " + label); }
    private static void CheckMusic(Action<bool, string> check)
    {
        var state = new DreamSafeRoomMusicState();
        check(state.Update("run", 1, DreamEncounterKind.Campfire, 0) == null
            && state.Update("run", 1, DreamEncounterKind.Campfire, .4f) == DreamEncounterKind.Campfire, "Safe music starts after the entry dwell");
        check(state.Update("run", 1, null, .5f) == DreamEncounterKind.Campfire
            && state.Update("run", 1, DreamEncounterKind.Campfire, .6f) == DreamEncounterKind.Campfire, "Brief threshold jitter retains safe music");
        check(state.Update("run", 1, null, 1) == DreamEncounterKind.Campfire
            && state.Update("run", 1, null, 1.4f) == null, "Sustained exit restores the dungeon selection");
        check(state.Update("run", 1, DreamEncounterKind.Campfire, 2) == null
            && state.Update("run", 1, DreamEncounterKind.Campfire, 2.4f) == DreamEncounterKind.Campfire, "Reentering the same room selects safe music again");
        check(state.Update("run", 2, null, 2.5f) == null, "Floor revision change discards the previous room immediately");
        state.Update("run", 2, DreamEncounterKind.Merchant, 3); state.Update("run", 2, DreamEncounterKind.Merchant, 3.4f);
        check(state.Update(null, 0, null, 3.5f) == null && state.Kind == null, "Wake, death, disconnect and cancelled teleport clear room selection");
        foreach (var kind in new[] { DreamEncounterKind.Merchant, DreamEncounterKind.Craftsman })
            check(DreamEncounterMusic.Asset(kind) == DreamEncounterMusic.HaldorClipId, kind + " maps to the installed vanilla Haldor asset");
        check(DreamEncounterMusic.Asset(DreamEncounterKind.Campfire) == DreamEncounterMusic.CampfireFile,
            "Campfire maps to the local harp recording");
        check(DreamMusicPlayback.Select(true, false, true, false) == DreamMusicSelection.CancelPending,
            "Returning to the current track cancels an obsolete queued transition");
        check(DreamMusicPlayback.Select(true, false, false, true) == DreamMusicSelection.CancelPending,
            "Reentry during the exit fade cancels the pending native stop");
        check(DreamMusicPlayback.Select(false, false, true, false) == DreamMusicSelection.Queue
            && DreamMusicPlayback.Select(false, true, true, false) == DreamMusicSelection.Keep,
            "A third target replaces a pending transition; an already queued target is retained");
        DreamMusicChecks.Run(check);
    }
    private static void CheckNativeIntegration(Action<bool, string> check)
    {
        using var native = AssemblyDefinition.ReadAssembly(typeof(Player).Assembly.Location);
        var player = native.MainModule.Types.Single(t => t.Name == "Player");
        var env = player.Methods.Single(m => m.Name == "UpdateEnvStatusEffects");
        var calls = env.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().ToArray();
        check(calls.Any(m => m.Name == "IsSitting") && calls.Any(m => m.Name == "IsSensed")
            && calls.Any(m => m.Name == "AddStatusEffect"), "Installed Player still owns sitting, sensing and ordinary environment status selection");
        var cozy = native.MainModule.Types.Single(t => t.Name == "SE_Cozy").Methods.Single(m => m.Name == "UpdateStatusEffect");
        check(cozy.Body.Instructions.Any(i => i.Operand is FieldReference f && f.Name == "m_delay")
            && cozy.Body.Instructions.Any(i => i.Operand is MethodReference m && m.Name == "AddStatusEffect"), "Installed Resting retains its native delay before applying Rested");
        using var mod = AssemblyDefinition.ReadAssembly(typeof(DreamFloorLayout).Assembly.Location);
        IEnumerable<TypeDefinition> Nested(TypeDefinition t) => new[] { t }.Concat(t.NestedTypes.SelectMany(Nested));
        var types = mod.MainModule.Types.SelectMany(Nested).ToArray();
        var rest = types.Where(t => t.Name == "DreamCampfireRest").SelectMany(Nested).SelectMany(t => t.Methods)
            .Where(m => m.HasBody).SelectMany(m => m.Body.Instructions).Select(i => i.Operand).OfType<MethodReference>().ToArray();
        check(rest.Any(m => m.Name == "OnNearFire") && !rest.Any(m => m.Name == "AddStatusEffect" || m.Name == "RemoveStatusEffect"),
            "Dream rest supplies native heat and never grants/removes Resting or Rested directly");
        var fire = types.Single(t => t.Name == "DreamCampfire");
        var added = fire.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions).Select(i => i.Operand)
            .OfType<GenericInstanceMethod>().Where(m => m.Name == "AddComponent").SelectMany(m => m.GenericArguments).Select(t => t.Name).ToArray();
        check(added.Contains("Piece") && added.Contains("ZSFX") && added.Contains("LightFlicker")
            && !added.Any(n => new[] { "ZNetView", "Fireplace", "EffectArea", "Aoe", "CookingStation", "ItemDrop", "WearNTear" }.Contains(n)),
            "Campfire retains vanilla comfort, crackling and flicker without network/building/damage/cooking logic");
        var music = types.Single(t => t.Name == "DreamMusicController");
        var musicCalls = music.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions).Select(i => i.Operand).OfType<MethodReference>().ToArray();
        check(musicCalls.Any(m => m.Name == "LoadAsync") && musicCalls.Any(m => m.Name == "Release"), "Haldor SoftReference is loaded asynchronously and released with playback");
    }
}
