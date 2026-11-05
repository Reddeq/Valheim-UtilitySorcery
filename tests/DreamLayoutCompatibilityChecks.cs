using System;
using System.IO;
using System.Runtime.Serialization.Json;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamLayoutCompatibilityChecks
{
    internal static void Run(Action<bool,string> check)
    {
        foreach(var name in new[]{"DreamFloor-v1","DreamFloor-v2","DreamFloor-v3-ForestCrypt","DreamFloor-v3-SunkenCrypt","DreamFloor-v4-ForestCrypt","DreamFloor-v4-SunkenCrypt","DreamFloor-v5-ForestCrypt","DreamFloor-v5-SunkenCrypt","DreamFloor-v6-ForestCrypt","DreamFloor-v6-SunkenCrypt","DreamFloor-v7-ForestCrypt","DreamFloor-v7-SunkenCrypt"})
        {
            using var stream=typeof(DreamLayoutCompatibilityChecks).Assembly.GetManifestResourceStream(name+".json");
            var layout=(DreamFloorLayout)new DataContractJsonSerializer(typeof(DreamFloorLayout)).ReadObject(stream);
            DreamFloorPlanner.Validate(layout);
            check(DreamRoomCatalog.LegacyProjection(layout.catalog)==(layout.catalog==1),"Saved generator "+layout.generator+" retains its saved projection version");var encoded=DreamCodec.Encode(layout);
            var run=new DreamRun {id=Guid.NewGuid().ToString("N"),world=123,player=456,slot=0,seed=layout.seed,floor=layout.floor,
                region=DreamFloorPlanner.P(32,5000,32),layout=layout,state=DreamRunState.Active,confirmed=true,checkpoint=8,
                character=new DreamCharacterState {inventory="AQID",health=25,maxHealth=25,stamina=50,maxStamina=50}};
            run.destination=DreamFloorPlanner.Add(run.region,layout.spawn);
            run.character.position=DreamFloorPlanner.Add(run.region,layout.wake);
            var journal=new DreamRunJournal {world=run.world};journal.runs.Add(run);
            journal.assignments.Add(new DreamAssignment {player=run.player,slot=0,position=run.region});
            var restored=DreamCodec.Copy(journal);DreamWorldStore.Validate(restored);
            check(DreamCodec.Encode(restored.runs[0].layout)==encoded,"Saved generator "+layout.generator+" journal reload preserves exact layout: "+name);
            check(restored.runs[0].character.position.x==run.character.position.x && restored.runs[0].character.inventory=="AQID",
                "Saved generator "+layout.generator+" reload preserves checkpoint position and temporary inventory");
            DreamRunRules.RecoverAfterRestart(restored.runs[0]);
            check(restored.runs[0].state==DreamRunState.Suspended && restored.runs[0].peer==0 && DreamCodec.Encode(restored.runs[0].layout)==encoded,
                "Actual restart recovery suspends generator "+layout.generator+" without rebuilding it");
            var archive=new DreamArchive {player=run.player};archive.runs.Add(run);
            archive.runs.Add(new DreamRun {id=Guid.NewGuid().ToString("N"),world=999,player=run.player});
            var worlds=DreamCodec.Copy(archive);
            check(worlds.runs.Find(r=>r.world==123).layout.generator==layout.generator && worlds.runs.Exists(r=>r.world==999),
                "Per-world archive retains a suspended layout independently of another world");
            var previous=DreamCodec.Copy(run);DreamRunRules.Advance(run,DreamCodec.Copy(run.character),run.checkpoint+1);
            run.previousFloor=previous;
            check(run.layout.generator==DreamFloorPlanner.AuthoredGeneratorVersion && run.character.inventory=="AQID" && run.id==previous.id,
                "Generator "+layout.generator+" advances only its next floor using the current generator");
            var interrupted=DreamCodec.Copy(run);DreamRunRules.RecoverAfterRestart(interrupted);
            check(DreamCodec.Encode(interrupted.layout)==encoded && interrupted.character.position.x==previous.character.position.x
                && interrupted.character.inventory==previous.character.inventory,"Unacknowledged transition restores exact generator "+layout.generator+" checkpoint");
        }
    }
}
