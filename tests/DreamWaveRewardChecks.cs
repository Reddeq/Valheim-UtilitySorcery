using System;
using System.IO;
using System.Linq;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamWaveRewardChecks
{
    internal static void Run(Action<bool,string> check)
    {
        foreach(int floor in new[]{5,10})
        {
            var layout=DreamProgression.Generate(123,floor);
            var run=new DreamRun { id=Guid.NewGuid().ToString("N"), seed=123,floor=floor,revision=1,layout=layout,content=DreamLootPlanner.Generate(layout) };
            if(floor==5)
            {
                var species=run.content.enemies.Select(e=>e.prefab).ToHashSet();
                check(species.SetEquals(new[]{"Greyling","Neck","Boar","Skeleton_Meadows_noarcher","Skeleton_Meadows"}),
                    "Floor 5 includes all five species available by that floor, without later skeletons or greydwarfs");
                check(Enumerable.Range(1,3).Select(w=>run.content.enemies.Count(e=>e.wave==w)).SequenceEqual(new[]{3,4,5}),
                    "Floor 5 retains three waves of 3, 4 and 5 enemies");
            }
            while(!run.content.challenge.completed)
            {
                check(run.content.challenge.Start(run,layout.spawn),"Wave starts for floor "+floor);
                var wave=run.content.enemies.Where(e=>e.wave==run.content.challenge.activeWave).ToArray();
                foreach(var enemy in wave)
                {
                    var point=DreamFloorPlanner.P(2,.2f,2);
                    check(DreamEnemyLedger.Retire(run,floor,1,enemy.id,point),"Enemy retirement accepted once");
                    if(!run.content.challenge.completed && floor==5)
                        check(!DreamFragments.Drops(run.content).Any(d=>d.id==DreamFragments.WaveRewardId),"No completion reward before all waves are cleared");
                    int count=DreamFragments.Drops(run.content).Count();
                    check(!DreamEnemyLedger.Retire(run,floor,1,enemy.id,point) && DreamFragments.Drops(run.content).Count()==count,
                        "Repeated death cannot duplicate a completion reward");
                    DreamFloorContent.Validate(run.content,run.layout);
                }
                run=DreamCodec.Copy(run);
            }
            var reward=DreamFragments.Drops(run.content).Single(d=>floor==5?d.id==DreamFragments.WaveRewardId:d.id=="drop-boss-1");
            check(reward.amount==(floor==5?10:20) && reward.position.Equals(DreamFloorPlanner.P(2,.2f,2)),
                "Victory reward has the requested amount and authoritative death position on floor "+floor);
            reward.taken=true;
            run=DreamCodec.Copy(run);DreamFloorContent.Validate(run.content,run.layout);
            check(DreamFragments.Drops(run.content).Single(d=>d.id==reward.id).taken,"Collected reward remains collected after reload");
        }
        foreach(int floor in new[]{15,25,35,45})
        {
            var content=DreamLootPlanner.Generate(DreamProgression.Generate(123,floor));
            int growth=(floor-1)/10;
            check(Enumerable.Range(1,3).Select(w=>content.enemies.Count(e=>e.wave==w)).SequenceEqual(new[]{Math.Min(12,3+growth),Math.Min(12,4+growth),Math.Min(12,5+growth)})
                && content.challenge.waveFragments==null && content.enemies.All(e=>e.prefab=="Greyling"||e.prefab=="Neck"),
                "Later wave compositions, growth and pending reward remain unchanged at floor "+floor);
        }
        var oldLayout=DreamProgression.Generate(99,5);
        var historical=new DreamRun {seed=99,floor=5,revision=1,layout=oldLayout,content=DreamLootPlanner.Generate(oldLayout)};
        historical.content.challenge.waveFragments=null;
        historical=DreamCodec.Copy(historical);
        while(!historical.content.challenge.completed)
        {
            historical.content.challenge.Start(historical,oldLayout.spawn);
            foreach(var enemy in historical.content.enemies.Where(e=>e.wave==historical.content.challenge.activeWave))
                DreamEnemyLedger.Retire(historical,5,1,enemy.id);
        }
        check(!DreamFragments.Drops(historical.content).Any(d=>d.id==DreamFragments.WaveRewardId),"Old saved challenges without a reward do not receive retroactive grants");
        var forged=DreamCodec.Copy(historical.content);
        forged.fragmentDrops??=new System.Collections.Generic.List<DreamFind>();
        forged.fragmentDrops.Add(new DreamFind {id=DreamFragments.WaveRewardId,prefab=DreamFragments.Prefab,amount=10,position=oldLayout.spawn});
        try {DreamFloorContent.Validate(forged,oldLayout);throw new Exception("Unconfigured completion reward accepted");}
        catch(InvalidDataException){check(true,"Saved reward must match its completed challenge and configured amount");}
        var bossLayout=DreamProgression.Generate(99,10);
        var oldBoss=new DreamRun {seed=99,floor=10,revision=1,layout=bossLayout,content=DreamLootPlanner.Generate(bossLayout)};
        oldBoss.content.challenge.bossFragments=10;oldBoss=DreamCodec.Copy(oldBoss);
        oldBoss.content.challenge.Start(oldBoss,bossLayout.spawn);
        DreamEnemyLedger.Retire(oldBoss,10,1,"boss-1");
        check(oldBoss.content.fragmentDrops.Single().amount==10,"Previously saved boss rewards keep their persisted amount");
    }
}
