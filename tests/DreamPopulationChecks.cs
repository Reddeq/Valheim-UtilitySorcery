using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamPopulationChecks
{
    internal static T Fixture<T>(string name)
    {
        using var stream = typeof(DreamPopulationChecks).Assembly.GetManifestResourceStream(name + ".json");
        return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(stream);
    }
    private static string Json<T>(T data)
    {
        using var stream = new MemoryStream(); new DataContractJsonSerializer(typeof(T)).WriteObject(stream,data);
        return Encoding.UTF8.GetString(stream.ToArray());
    }
    private static DreamRun Run(DreamFloorLayout layout, DreamFloorContent content) => new DreamRun {
        id = "1234567890abcdef1234567890abcdef", world = 123, player = 456, slot = 0, floor = layout.floor, seed = layout.seed,
        region = DreamFloorPlanner.P(32,5000,32), layout = layout, content = content, state = DreamRunState.Active,
        destination = DreamFloorPlanner.Add(DreamFloorPlanner.P(32,5000,32),layout.spawn), confirmed = true,
        character = new DreamCharacterState { inventory = "AQID", health = 25, maxHealth = 25, stamina = 50, maxStamina = 50,
            position = DreamFloorPlanner.Add(DreamFloorPlanner.P(32,5000,32),layout.spawn) }
    };
    internal static void Run(Action<bool,string> check)
    {
        void Reject(Action action, string name)
        { try { action(); } catch (InvalidDataException) { check(true,name); return; } throw new Exception("FAIL: " + name); }
        var markers = DreamSpawnPointCatalog.Current; markers.Validate();
        check(markers.Enabled && markers.version == 2 && markers.roomCatalogVersion == 3 && markers.rooms.Count == 10,
            "Production loads the real ForestCrypt gallery export, schema 2 / rooms 3");
        check(DreamFloorPlanner.Catalog.Where(r => r.theme == Room.Theme.ForestCrypt && r.kind == DreamRoomKind.Room)
            .All(r => markers.rooms.Any(m => m.id == r.id && m.markers.Count > 0)), "All ForestCrypt room templates have authored content markers");
        check(DreamEnemyCatalog.Current.entries.Select(e => e.prefab).ToHashSet().SetEquals(new[]{"Greyling","Neck","Boar","Skeleton_Meadows_noarcher","Skeleton_Meadows","Greydwarf","Skeleton"}),
            "Only the seven approved and verified vanilla species are enabled");
        var reordered = DreamSpawnPointCatalog.Load(markers.Json()); reordered.rooms.Reverse();
        foreach (var room in reordered.rooms) room.markers.Reverse();
        check(reordered.Fingerprint == markers.Fingerprint, "Marker input order cannot change random streams");
        var exits = DreamExitPropCatalog.Load(Json(DreamExitPropCatalog.Current)); exits.entries.Reverse();
        var enemies = DreamEnemyCatalog.Load(Json(DreamEnemyCatalog.Current)); enemies.entries.Reverse();
        int[] floors = {1,2,3,5,10,15,20};
        var rates = new List<double>(); var visuals = new HashSet<string>(); var species = new HashSet<string>();
        var npcKinds = new HashSet<DreamEncounterKind>();
        DreamRun sample = null;
        var timer = Stopwatch.StartNew();
        foreach (int floor in floors)
        {
            int eligible = 0, occupied = 0, total = 0, doubleRooms = 0, loot = 0, npcs = 0, maxRetry = 0;
            for (int seed = 0; seed < 1000; seed++)
            {
                var layout = DreamFloorPlanner.Generate(seed,floor); var content = DreamLootPlanner.Generate(layout);
                maxRetry = Math.Max(maxRetry,layout.attempt);
                DreamFloorPlanner.Validate(layout); DreamFloorContent.Validate(content,layout);
                bool valid = layout.generator == DreamFloorPlanner.AuthoredGeneratorVersion && layout.rooms.All(r => DreamFloorPlanner.Definition(r.room).theme == Room.Theme.ForestCrypt)
                    && content.version == 5 && content.finds.Count(f=>f.guaranteed)==(floor==1?3:2)
                    && content.finds.Select(f => f.position).Distinct().Count() == content.finds.Count
                    && content.finds.All(f => markers.Points(layout,DreamMarkerType.Loot).Any(p => p.room == f.room && p.id == f.marker
                        && p.position.Equals(f.position) && p.yaw == f.yaw) && f.tier <= DreamLootCatalog.Current.Tier(floor).level + (f.nextTier ? 1 : 0))
                    && content.enemies.All(e => DreamEnemyCatalog.Current.entries.Any(entry=>entry.prefab==e.prefab && entry.firstFloor<=floor && (entry.lastFloor==0 || entry.lastFloor>=floor))
                        && !DreamPopulationPlanner.Reserved(layout,e.room,layout.spawnRoom) && !e.dead
                        && markers.Points(layout,DreamMarkerType.Enemy).Any(p => p.room == e.room && p.id == e.marker
                            && p.position.Equals(e.position) && p.yaw == e.yaw))
                    && content.enemies.Count>=DreamPopulationPlanner.StageFloor(floor);
                if (floor == 1) valid &= content.finds.Count(f => f.guaranteed) == 3
                    && content.finds.Any(f => f.guaranteed && f.category == DreamLootCategory.Food && f.tier == 1
                        && DreamLootCatalog.Current.tiers[0].food.Contains(f.prefab))
                    && content.finds.Any(f => f.guaranteed && f.category == DreamLootCategory.Weapon && f.tier == 1
                        && DreamLootCatalog.Current.tiers[0].weapons.Contains(f.prefab));
                if (content.encounter != null)
                {
                    var npc = content.encounter; npcs++; npcKinds.Add(npc.kind);
                    valid &= !content.finds.Any(f => DreamPopulationPlanner.Reserved(layout,f.room,npc.room))
                        && !content.enemies.Any(e => DreamPopulationPlanner.Reserved(layout,e.room,npc.room))
                        && !DreamPopulationPlanner.Reserved(layout,layout.nextRoom,npc.room) && !DreamPopulationPlanner.Reserved(layout,layout.wakeRoom,npc.room)
                        && (npc.kind == DreamEncounterKind.Campfire ? DreamEncounter.CampfirePoints(layout,markers) : markers.Points(layout,npc.kind == DreamEncounterKind.Merchant ? DreamMarkerType.Merchant : DreamMarkerType.Craftsman))
                            .Any(p => p.room == npc.room && p.id == npc.marker && p.position.Equals(npc.position) && p.yaw == npc.yaw);
                }
                valid &= DreamCodec.Encode(layout) == DreamCodec.Encode(DreamFloorPlanner.GenerateAuthored(seed,floor,reordered))
                    && DreamCodec.Encode(content) == DreamCodec.Encode(DreamAuthoredContent.Generate(layout,reordered));
                var replay = DreamCodec.Copy(content); replay.enemies.Clear();
                enemies.Populate(layout,reordered,replay);
                valid &= DreamCodec.Encode(replay.enemies) == DreamCodec.Encode(content.enemies);
                var propReplay = DreamCodec.Copy(layout); exits.Plan(propReplay,reordered);
                valid &= DreamCodec.Encode(propReplay) == DreamCodec.Encode(layout);
                // Load actual saved decisions rather than regenerate them.
                valid &= DreamCodec.Encode(DreamCodec.Copy(layout)) == DreamCodec.Encode(layout)
                    && DreamCodec.Encode(DreamCodec.Copy(content)) == DreamCodec.Encode(content);
                if (!valid) throw new Exception("Population invariant failed floor="+floor+" seed="+seed);
                eligible += DreamPopulationPlanner.EnemyPoints(layout,markers,content.encounter?.room??-1)
                    .Count(p=>!content.finds.Any(f=>f.position.Equals(p.position)));
                occupied += content.enemies.Count; total += content.enemies.Count;
                doubleRooms += content.enemies.GroupBy(e => e.room).Count(g => g.Count() == 2); loot += content.finds.Count;
                foreach (var enemy in content.enemies) species.Add(enemy.prefab);
                visuals.Add(layout.nextProp.id); visuals.Add(layout.wakeProp.id);
                if (sample == null && content.enemies.Count >= 2 && content.finds.Count > 0) sample = Run(layout,content);
            }
            double rate = (double)occupied/eligible; rates.Add(rate);
            check(Math.Abs((double)(occupied-DreamPopulationPlanner.StageFloor(floor)*1000)/(eligible-DreamPopulationPlanner.StageFloor(floor)*1000)-DreamPopulationPlanner.AdditionalChance(floor))<.04,
                "1000 seeds: floor="+floor+" eligible="+eligible+" occupied="+occupied+" rate="+rate.ToString("P2")
                +" enemies="+total+" doubleRooms="+doubleRooms+" finds="+loot+" NPC="+npcs+" maxRetry="+maxRetry);
        }
        timer.Stop();
        System.Console.WriteLine("7000 production layouts and deterministic replays: " + timer.ElapsedMilliseconds + " ms");
        check(rates[4]>rates[0]+.3 && rates[5]<rates[4] && rates[6]>rates[5],
            "Observed enemy marker occupancy resets with the ten-floor stage");
        check(visuals.SetEquals(new[] { "candle", DreamExitPropCatalog.TotemId }) && species.Count == 7 && npcKinds.Count == 3,
            "All approved species, all three encounter kinds and the candle/totem exit pair occur");
        foreach (int seed in new[] {-1,int.MinValue,int.MaxValue})
            DreamFloorContent.Validate(DreamLootPlanner.Generate(DreamFloorPlanner.Generate(seed,1)),DreamFloorPlanner.Generate(seed,1));
        check(true,"Signed seed boundaries preserve first-floor guarantees");

        // Optional NPC must yield the only loot-bearing room to the first-floor guarantee.
        var constrained = DreamSpawnPointCatalog.Load(markers.Json());
        var fixture = DreamFloorPlanner.Generate(77,1);
        var lootRoom = constrained.rooms.First(r => r.markers.Count(m => m.Kind == DreamMarkerType.Loot) >= 2);
        foreach (var room in constrained.rooms)
        {
            if (room.id != lootRoom.id) room.markers.RemoveAll(m => m.Kind == DreamMarkerType.Loot);
            room.markers.RemoveAll(m => m.Kind == DreamMarkerType.Merchant || m.Kind == DreamMarkerType.Craftsman);
        }
        lootRoom.markers.Add(new DreamSpawnMarkerData {id="test_merchant",type="Merchant",position=lootRoom.markers.First(m=>m.Kind==DreamMarkerType.Loot).position,yaw=0});
        fixture.rooms = new List<DreamPlacement> {new DreamPlacement {room=lootRoom.id}};
        fixture.generator=11;fixture.spawnRoom=0;fixture.spawnMarker=null;fixture.spawnYaw=0;
        fixture.nextRoom=fixture.wakeRoom=0;
        check(Enumerable.Range(0,200).All(seed => {fixture.seed=seed; return DreamEncounter.Generate(fixture,constrained)==null;}),
            "NPC selection cancels an optional encounter when it would consume both guaranteed loot slots");
        var changedExits = DreamExitPropCatalog.Load(Json(DreamExitPropCatalog.Current));
        var extra = DreamCodec.Copy(changedExits.entries[0]); extra.id = "extra"; changedExits.entries.Add(extra);
        var beforeContent = DreamCodec.Encode(DreamAuthoredContent.Generate(sample.layout,markers));
        var changedLayout = DreamCodec.Copy(sample.layout); changedExits.Plan(changedLayout,markers);
        check(DreamCodec.Encode(DreamAuthoredContent.Generate(changedLayout,markers)) == beforeContent,
            "Adding an exit model cannot perturb loot, NPC or enemy streams");
        var lootTables = DreamLootCatalog.Current.tiers;
        try
        {
            foreach(var tier in lootTables) tier.items.Reverse();
            check(DreamCodec.Encode(DreamAuthoredContent.Generate(sample.layout,markers)) == beforeContent,
                "Reordering loot item records cannot perturb new population or merchant stock");
        }
        finally { foreach(var tier in lootTables) tier.items.Reverse(); }
        var changedSpecies = DreamEnemyCatalog.Load(Json(DreamEnemyCatalog.Current)); changedSpecies.entries[0].weight=100;
        var withSpecies = DreamCodec.Copy(sample.content); changedSpecies.Populate(sample.layout,markers,withSpecies);
        check(withSpecies.enemies.Select(e=>e.room+":"+e.marker).SequenceEqual(sample.content.enemies.Select(e=>e.room+":"+e.marker))
            && DreamCodec.Encode(withSpecies.finds)==DreamCodec.Encode(sample.content.finds), "Species weights cannot perturb enemy marker selection or loot");

        var victim = sample.content.enemies[0]; var survivor = sample.content.enemies[1];
        foreach (var enemy in new[] {victim,survivor}) sample.objects.Add(new DreamObjectState {
            enemy=enemy.id,prefab=enemy.prefab.GetStableHashCode(),position=DreamFloorPlanner.Add(sample.region,enemy.position),data="AQID"});
        sample.content.finds[0].taken=true;
        sample.content.operations.Add("abcdef1234567890abcdef1234567890"); sample.content.sequence=1; sample.content.lastOperation=sample.content.operations[0];
        check(DreamEnemyLedger.Retire(sample,sample.floor,sample.revision,victim.id) && victim.dead
            && sample.objects.Count==1 && sample.objects[0].enemy==survivor.id
            && !DreamEnemyLedger.Retire(sample,sample.floor,sample.revision,victim.id), "Death commits once and removes the stale native snapshot");
        DreamPersistence.ValidateRun(sample);
        var recovered=DreamCodec.Copy(sample); DreamRunRules.RecoverAfterRestart(recovered); DreamPersistence.ValidateRun(recovered);
        check(recovered.content.enemies[0].dead && !recovered.content.enemies[1].dead && recovered.objects.Single().data=="AQID"
            && recovered.content.finds[0].taken && recovered.content.sequence==1 && recovered.character.inventory=="AQID"
            && DreamCodec.Encode(recovered.layout)==DreamCodec.Encode(sample.layout), "Restart preserves deaths, live native bytes, taken loot, ledger, inventory and exit models");
        var pending=DreamCodec.Copy(sample); DreamRunRules.Advance(pending,DreamCodec.Copy(pending.character),1); pending.previousFloor=DreamCodec.Copy(sample);
        check(DreamEnemyLedger.Retire(pending,sample.floor,sample.revision,survivor.id), "Pending transition can persist death on its retained previous floor");
        DreamRunRules.RecoverAfterRestart(pending); DreamPersistence.ValidateRun(pending);
        check(pending.floor==sample.floor && pending.content.enemies.Where(e=>e.id==victim.id || e.id==survivor.id).All(e=>e.dead)
            && pending.content.enemies.Where(e=>e.id!=victim.id && e.id!=survivor.id).All(e=>!e.dead) && pending.objects.Count==0
            && pending.content.finds[0].taken && pending.content.sequence==1, "Transition rollback cannot resurrect a killed enemy or taken loot");
        Reject(()=> {var bad=DreamCodec.Copy(sample.content);bad.enemies[0].room=sample.layout.spawnRoom;bad.enemies[0].position=sample.layout.spawn;DreamFloorContent.Validate(bad,sample.layout);},"Saved enemies in the start room are rejected");
        Reject(()=> {var bad=DreamCodec.Copy(sample);bad.objects.Add(DreamCodec.Copy(bad.objects[0]));DreamPersistence.ValidateRun(bad);},"Duplicate enemy snapshots are rejected");
        check(!DreamEnemyLedger.Retire(sample,sample.floor,sample.revision+1,survivor.id)
            && !DreamEnemyRuntime.SameInstance(sample.id,1,1,sample.id,1,2)
            && !DreamEnemyRuntime.SameInstance(sample.id,1,1,"other",1,1), "Enemy deaths and combat cannot cross instance revisions or runs");
        foreach (int version in new[] {8,9})
        {
            var old = Fixture<DreamRun>("DreamRun-v"+version); DreamPersistence.ValidateRun(old);
            string layout=DreamCodec.Encode(old.layout), content=DreamCodec.Encode(old.content);
            DreamRunRules.RecoverAfterRestart(old); DreamContentPlacement.Resolve(old); DreamPersistence.ValidateRun(old);
            check(DreamCodec.Encode(old.layout)==layout && DreamCodec.Encode(old.content)==content && old.content.enemies==null
                && old.layout.nextProp==null && (version!=9 || old.content.finds[0].taken), "Real generator "+version+" fixture retains exact exits, content and pickup state");
        }
        CheckNativeContracts(check);
        DreamPersistenceChecks.Run(check); DreamLayoutCompatibilityChecks.Run(check);
    }
    private static void CheckNativeContracts(Action<bool,string> check)
    {
        using var native=AssemblyDefinition.ReadAssembly(typeof(Player).Assembly.Location);
        var drop=native.MainModule.Types.Single(t=>t.Name=="CharacterDrop");
        check(drop.Fields.Any(f=>f.Name=="m_drops" && f.IsPublic)
            && drop.Methods.Any(m=>m.Name=="SetDropsEnabled" && m.Parameters.Count==1 && m.IsPublic)
            && drop.Methods.Any(m=>m.Name=="GenerateDropList" && m.IsPublic), "Drop hooks match the actual installed API");
        var death=native.MainModule.Types.Single(t=>t.Name=="Character").Methods.Single(m=>m.Name=="OnDeath");
        check(death.Body.Instructions.Select(i=>i.Operand).OfType<MethodReference>().Any(m=>m.DeclaringType.Name=="Ragdoll" && m.Name=="Setup"),
            "Native death passes CharacterDrop to ragdoll setup; the scoped empty list covers deferred loot");
        var destroyed=native.MainModule.Types.Single(t=>t.Name=="ZDOMan").Methods.Single(m=>m.Name=="HandleDestroyedZDO");
        var calls=destroyed.Body.Instructions.Select(i=>i.Operand).OfType<MethodReference>().ToArray();
        check(Array.FindIndex(calls,m=>m.Name=="GetZDO") < Array.FindIndex(calls,m=>m.DeclaringType.Name=="ZDOPool" && m.Name=="Release"),
            "Server destruction interception occurs while tagged ZDO data is still available");
        var path=native.MainModule.Types.Single(t=>t.Name=="Pathfinding");
        check(path.Methods.Single(m=>m.Name=="GetTilePos").Body.Instructions.Any(i=>i.Operand is float f && f==2500)
            && path.Methods.Single(m=>m.Name=="BuildTile").Body.Instructions.Any(i=>i.Operand is float f && f==6000),
            "Installed native NavMesh spans -500..5500 and includes the Dreams height of 5000m");
        using var mod=AssemblyDefinition.ReadAssembly(typeof(DreamFloorPlanner).Assembly.Location);
        var authored=mod.MainModule.Types.Single(t=>t.Name=="DreamAuthoredContent");
        check(!authored.Methods.Where(m=>m.HasBody).SelectMany(m=>m.Body.Instructions).Select(i=>i.Operand).OfType<MethodReference>()
            .Any(m=>m.DeclaringType.Name=="Physics" || m.DeclaringType.Name=="DreamRoom"), "New marker population creates no temporary geometry and performs no physics probes");
        var runtime=mod.MainModule.Types.Single(t=>t.Name=="DreamEnemyRuntime");
        check(runtime.NestedTypes.Single(t=>t.Name=="Drops").Methods.Single(m=>m.Name=="Prefix").Body.Instructions
            .Select(i=>i.Operand).OfType<MethodReference>().Any(m=>m.Name=="IsEnemy"), "Drop suppression is scoped to an explicitly tagged Dreams creature");
        var props=mod.MainModule.Types.Single(t=>t.Name=="DreamExitPresentation").Methods.Single(m=>m.Name=="Prop");
        check(props.Body.Instructions.Select(i=>i.Operand).OfType<MethodReference>().Any(m=>m.DeclaringType.Name=="DreamContentVisual" && m.Name=="Project")
            && !props.Body.Instructions.Select(i=>i.Operand).OfType<MethodReference>().Any(m=>m.Name=="Instantiate"), "Exit props copy visual meshes without instantiating furniture or item gameplay");
    }
}
